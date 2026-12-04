using System.Net;
using System.Text.Json.Nodes;
using Application.Manager.Api.Gameplay;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Styles;

/// <summary>
/// The game styles read from GitHub (docs/GAME_STYLES.md) against a GitHub in memory: the folder listed by the contents API, each file fetched from its
/// download_url, the list and the files cached, the last good list kept and said stale when GitHub fails, invalid and too large files listed with their errors.
/// </summary>
public sealed class GitHubGameStylesSourceTests
{
    private readonly FakeGitHub _github = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));

    private GitHubGameStylesSource Source(Action<GameStylesOptions>? configure = null)
    {
        var options = new GameStylesOptions { Owner = "owner", Repo = "repo", Branch = "main", Path = "game-styles", CacheSeconds = 300, TimeoutSeconds = 5 };
        configure?.Invoke(options);
        return new GitHubGameStylesSource(options, () => new HttpClient(_github, disposeHandler: false), _time);
    }

    private void Put(string name, string text, string sha = "a1") => _github.Files[name] = (sha, text);

    [Fact]
    public void TheListAddress_IsTheContentsApiOfTheFolder_OnTheBranch()
    {
        Assert.Equal(FakeGitHub.ListUrl, new GameStylesOptions { Owner = "owner", Repo = "repo", Branch = "main", Path = "game-styles" }.ListUri().AbsoluteUri);
        Assert.Equal("https://api.github.com/repos/dev-vinicius-andrade/snake-game/contents/game-styles?ref=main", new GameStylesOptions().ListUri().AbsoluteUri);
    }

    [Fact]
    public async Task ListsTheJsonFiles_ByName_FetchesEach_AndChecksThem()
    {
        Put("wild.json", GameStyleTestFiles.Style("wild", new Dictionary<string, object> { ["snakeRules.shotCostMass"] = 3 }));
        Put("classic.json", GameStyleTestFiles.Style("classic"));
        Put("README.md", "# styles");

        var snapshot = await Source().GetAsync(CancellationToken.None);

        Assert.False(snapshot.Stale);
        Assert.Null(snapshot.Note);
        Assert.Equal(_time.GetUtcNow(), snapshot.FetchedAt);
        Assert.Equal(["classic", "wild"], snapshot.Styles.Select(style => style.Id));
        Assert.All(snapshot.Styles, style => Assert.True(style.Valid, string.Join(" ", style.Errors.Select(error => error.Message))));
        Assert.Equal(0, _github.Count(FakeGitHub.RawUrl("README.md")));
        Assert.Equal("a1", snapshot.Styles[0].Sha);
        Assert.All(_github.Requests, request => Assert.Contains("snake-game-manager", request.Headers.UserAgent.ToString()));
        Assert.All(_github.Requests, request => Assert.Null(request.Headers.Authorization));
    }

    [Fact]
    public async Task TheListAndTheFiles_AreCached_AndAFileIsFetchedAgainOnlyWhenItsShaChanges()
    {
        Put("classic.json", GameStyleTestFiles.Style("classic"));
        Put("wild.json", GameStyleTestFiles.Style("wild"));
        var source = Source();

        await source.GetAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(299));
        await source.GetAsync(CancellationToken.None);
        Assert.Equal(1, _github.Count(FakeGitHub.ListUrl));

        Put("wild.json", GameStyleTestFiles.Style("wild", new Dictionary<string, object> { ["snakeRules.shotCostMass"] = 4 }), sha: "b2");
        _time.Advance(TimeSpan.FromSeconds(2));
        var again = await source.GetAsync(CancellationToken.None);

        Assert.Equal(2, _github.Count(FakeGitHub.ListUrl));
        Assert.Equal(1, _github.Count(FakeGitHub.RawUrl("classic.json")));
        Assert.Equal(2, _github.Count(FakeGitHub.RawUrl("wild.json")));
        Assert.Equal("4", again.Find("wild")!.Style!.Settings["snakeRules.shotCostMass"].GetRawText());
    }

    [Fact]
    public async Task Refresh_DropsTheCache_AndReadsTheFolderNow()
    {
        Put("classic.json", GameStyleTestFiles.Style("classic"));
        var source = Source();
        await source.GetAsync(CancellationToken.None);
        Put("new-one.json", GameStyleTestFiles.Style("new-one"), sha: "c3");

        var refreshed = await source.RefreshAsync(CancellationToken.None);

        Assert.Equal(2, _github.Count(FakeGitHub.ListUrl));
        Assert.Equal(["classic", "new-one"], refreshed.Styles.Select(style => style.Id));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task AFailure_KeepsTheLastGoodList_SaysItIsStale_AndDoesNotAskGitHubAgainForAWhile(HttpStatusCode status)
    {
        Put("classic.json", GameStyleTestFiles.Style("classic"));
        var source = Source();
        var good = await source.GetAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(301));
        _github.Failing = status;

        var stale = await source.GetAsync(CancellationToken.None);
        var asked = _github.Requests.Count;
        _time.Advance(TimeSpan.FromSeconds(30));
        var stillStale = await source.GetAsync(CancellationToken.None);

        Assert.True(stale.Stale);
        Assert.Equal(["classic"], stale.Styles.Select(style => style.Id));
        Assert.Equal(good.FetchedAt, stale.FetchedAt);
        Assert.Contains("read last", stale.Note);
        Assert.True(stillStale.Stale);
        Assert.Equal(asked, _github.Requests.Count);

        _github.Failing = null;
        _time.Advance(TimeSpan.FromSeconds(31));
        var back = await source.GetAsync(CancellationToken.None);
        Assert.False(back.Stale);
        Assert.Null(back.Note);
    }

    [Fact]
    public async Task AFailureBeforeAnyGoodRead_IsAnEmptyStaleList_NeverAnException()
    {
        _github.Failing = HttpStatusCode.BadGateway;

        var snapshot = await Source().GetAsync(CancellationToken.None);

        Assert.True(snapshot.Stale);
        Assert.Empty(snapshot.Styles);
        Assert.Null(snapshot.FetchedAt);
        Assert.Contains("No styles were read yet", snapshot.Note);
    }

    [Fact]
    public async Task ASlowGitHub_IsGivenUpAfterTheTimeout_AndTheListIsStale()
    {
        _github.Delay = TimeSpan.FromSeconds(30);
        var source = Source(options => options.TimeoutSeconds = 1);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var snapshot = await source.GetAsync(CancellationToken.None);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"took {clock.Elapsed}");
        Assert.True(snapshot.Stale);
        Assert.Contains("did not answer within 1 s", snapshot.Note);
    }

    [Fact]
    public async Task TheCallerCancelling_IsNotAFailure_TheNextCallReadsGitHub()
    {
        Put("classic.json", GameStyleTestFiles.Style("classic"));
        _github.Delay = TimeSpan.FromSeconds(30);
        var source = Source();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.GetAsync(cancel.Token));
        _github.Delay = null;
        var snapshot = await source.GetAsync(CancellationToken.None);

        Assert.False(snapshot.Stale);
        Assert.Single(snapshot.Styles);
    }

    [Fact]
    public async Task AnInvalidFile_IsListedWithItsErrors()
    {
        Put("broken.json", "{ not json");
        Put("wrong-id.json", GameStyleTestFiles.Style("other"));
        Put("bad-value.json", GameStyleTestFiles.Style("bad-value", new Dictionary<string, object> { ["snakeRules.shotCostMass"] = -5 }));

        var snapshot = await Source().GetAsync(CancellationToken.None);

        Assert.All(snapshot.Styles, style => Assert.False(style.Valid));
        Assert.Contains("not JSON", snapshot.Find("broken")!.Errors.Single().Message);
        Assert.Equal("id", snapshot.Find("wrong-id")!.Errors.Single().Key);
        Assert.Equal("snakeRules.shotCostMass", snapshot.Find("bad-value")!.Errors.Single().Key);
    }

    [Fact]
    public async Task AFileLargerThanTheLimit_IsListedAsTooLarge_AndNotFetched()
    {
        _github.ExtraListed.Add(new JsonObject
        {
            ["name"] = "huge.json", ["sha"] = "h1", ["size"] = GameStyleFiles.MaxBytes + 1, ["type"] = "file", ["download_url"] = FakeGitHub.RawUrl("huge.json"),
        });

        var snapshot = await Source().GetAsync(CancellationToken.None);

        var huge = snapshot.Find("huge")!;
        Assert.False(huge.Valid);
        Assert.Contains("larger than 512 KB", huge.Errors.Single().Message);
        Assert.Equal(0, _github.Count(FakeGitHub.RawUrl("huge.json")));
    }

    [Fact]
    public async Task AFileThatIsLargerThanItsListedSize_IsCutAtTheLimit_AndListedAsTooLarge()
    {
        // Listed as small, served large.
        Put("liar.json", GameStyleTestFiles.Style("liar") + new string(' ', GameStyleFiles.MaxBytes));
        _github.ListedSizes["liar.json"] = 100;
        var source = Source();

        var snapshot = await source.GetAsync(CancellationToken.None);

        Assert.Contains("larger than 512 KB", snapshot.Find("liar")!.Errors.Single().Message);
    }

    [Fact]
    public async Task ADownloadAddressOffRawGitHub_IsNeverFollowed()
    {
        _github.ExtraListed.Add(new JsonObject
        {
            ["name"] = "elsewhere.json", ["sha"] = "e1", ["size"] = 10, ["type"] = "file", ["download_url"] = "https://example.com/elsewhere.json",
        });

        var snapshot = await Source().GetAsync(CancellationToken.None);

        Assert.False(snapshot.Find("elsewhere")!.Valid);
        Assert.DoesNotContain(_github.Requests, request => request.RequestUri!.Host == "example.com");
    }

    [Fact]
    public async Task OnlyTheFirstFilesUpToTheLimit_AreRead_AndANoteSaysSo()
    {
        for (var index = 0; index < GameStyleFiles.MaxFiles + 2; index++)
            _github.ExtraListed.Add(new JsonObject
            {
                ["name"] = $"s{index:D3}.json", ["sha"] = "x", ["size"] = GameStyleFiles.MaxBytes + 1, ["type"] = "file", ["download_url"] = FakeGitHub.RawUrl($"s{index:D3}.json"),
            });

        var snapshot = await Source().GetAsync(CancellationToken.None);

        Assert.Equal(GameStyleFiles.MaxFiles, snapshot.Styles.Count);
        Assert.Contains($"only the first {GameStyleFiles.MaxFiles}", snapshot.Note);
    }

    [Fact]
    public async Task AFolderAndOtherEntries_AreNotStyles()
    {
        _github.ExtraListed.Add(new JsonObject { ["name"] = "drafts", ["sha"] = "d", ["size"] = 0, ["type"] = "dir" });
        Put("classic.json", GameStyleTestFiles.Style("classic"));

        var snapshot = await Source().GetAsync(CancellationToken.None);

        Assert.Equal(["classic"], snapshot.Styles.Select(style => style.Id));
    }

    [Fact]
    public async Task AToken_WhenConfigured_IsSentToGitHub()
    {
        Put("classic.json", GameStyleTestFiles.Style("classic"));

        await Source(options => options.Token = "test-token-not-real").GetAsync(CancellationToken.None);

        Assert.All(_github.Requests, request => Assert.Equal("Bearer test-token-not-real", request.Headers.Authorization?.ToString()));
    }
}
