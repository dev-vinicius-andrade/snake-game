using System.Reflection;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Tests.Persistence;
using Library.Commons.Api.Attributes.Filters;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>What both stores must answer for the highest values of a maximum.</summary>
public abstract class StatsStoreTopTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    protected abstract IStatsStore Store();

    private static Guid Account(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    private static void Report(IStatsStore store, Guid account, long bestScore, Dictionary<string, long>? counters = null, string maximum = StatKeys.BestScore)
        => store.Apply(account, Guid.NewGuid(), counters, new Dictionary<string, long> { [maximum] = bestScore }, Now, []);

    [Fact]
    public void Top_NoReports_IsEmpty() => Assert.Empty(Store().Top(StatKeys.BestScore, 10));

    [Fact]
    public void Top_IsTheHighestFirst_OnePerAccountWithItsBest()
    {
        var store = Store();
        Report(store, Account(1), 50);
        Report(store, Account(2), 300);
        Report(store, Account(1), 120);
        Report(store, Account(1), 80);

        Assert.Equal(new[] { new TopStat(Account(2), 300), new TopStat(Account(1), 120) }, Store().Top(StatKeys.BestScore, 10));
    }

    [Fact]
    public void Top_GivesAtMostTheCountAskedFor()
    {
        var store = Store();
        for (var number = 1; number <= 5; number++)
            Report(store, Account(number), number * 10);

        Assert.Equal(new long[] { 50, 40, 30 }, store.Top(StatKeys.BestScore, 3).Select(top => top.Value));
        Assert.Empty(store.Top(StatKeys.BestScore, 0));
        Assert.Empty(store.Top(StatKeys.BestScore, -1));
    }

    [Fact]
    public void Top_TheSameValue_ComesInTheOrderOfTheAccountId()
    {
        var store = Store();
        Report(store, Account(3), 70);
        Report(store, Account(1), 70);
        Report(store, Account(2), 70);

        Assert.Equal(new[] { Account(1), Account(2), Account(3) }, store.Top(StatKeys.BestScore, 10).Select(top => top.AccountId));
    }

    [Fact]
    public void Top_LeavesOutAZeroAndOtherStats()
    {
        var store = Store();
        Report(store, Account(1), 0);
        Report(store, Account(2), 900, maximum: StatKeys.LongestSnake);
        Report(store, Account(3), 40, new Dictionary<string, long> { [StatKeys.Kills] = 5000 });

        Assert.Equal(new[] { new TopStat(Account(3), 40) }, store.Top(StatKeys.BestScore, 10));
    }

    [Fact]
    public void Top_OfACounter_IsEmpty()
    {
        var store = Store();
        Report(store, Account(1), 40, new Dictionary<string, long> { [StatKeys.Kills] = 5 });

        Assert.Empty(store.Top(StatKeys.Kills, 10));
    }
}

/// <summary>What both stores must answer for how many accounts hold each achievement.</summary>
public abstract class StatsStoreUnlockCountsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlyList<AchievementDefinition> Definitions =
        [new("first-steps", "game-icons:snake", StatKeys.Games, 1), new("high-score", "game-icons:trophy", StatKeys.BestScore, 200)];

    protected abstract IStatsStore Store();

    protected virtual void Prepare(Guid account)
    {
    }

    private void Report(IStatsStore store, int number, long games, long bestScore)
    {
        var account = new Guid($"00000000-0000-0000-0000-{number:D12}");
        Prepare(account);
        store.Apply(account, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = games },
            new Dictionary<string, long> { [StatKeys.BestScore] = bestScore }, Now, Definitions);
    }

    [Fact]
    public void UnlockCounts_NobodyUnlockedAnything_IsEmpty() => Assert.Empty(Store().UnlockCounts());

    [Fact]
    public void UnlockCounts_CountsTheAccountsThatHoldEachAchievement()
    {
        var store = Store();
        Report(store, 1, games: 1, bestScore: 50);
        Report(store, 2, games: 1, bestScore: 250);
        Report(store, 3, games: 0, bestScore: 10);
        Report(store, 2, games: 5, bestScore: 900);

        var counts = Store().UnlockCounts();

        Assert.Equal((2, 1), (counts["first-steps"], counts["high-score"]));
        Assert.Equal(2, counts.Count);
    }
}

public sealed class FileStatsStoreUnlockCountsTests : StatsStoreUnlockCountsTests
{
    private readonly FileStatsStore _store = new(null);

    protected override IStatsStore Store() => _store;
}

public sealed class EfStatsStoreUnlockCountsTests : StatsStoreUnlockCountsTests, IDisposable
{
    private readonly PersistenceTestHost _host = new();

    public EfStatsStoreUnlockCountsTests()
        => Application.Manager.Api.Persistence.AchievementCatalog.Sync(_host.Factory,
            [new("first-steps", "game-icons:snake", StatKeys.Games, 1), new("high-score", "game-icons:trophy", StatKeys.BestScore, 200)]);

    public void Dispose() => _host.Dispose();

    protected override IStatsStore Store() => _host.Stats();
}

public sealed class FileStatsStoreTopTests : StatsStoreTopTests
{
    private readonly FileStatsStore _store = new(null);

    protected override IStatsStore Store() => _store;
}

public sealed class EfStatsStoreTopTests : StatsStoreTopTests, IDisposable
{
    private readonly PersistenceTestHost _host = new();

    public void Dispose() => _host.Dispose();

    protected override IStatsStore Store() => _host.Stats();
}

public sealed class LeaderboardServiceTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly LeaderboardService _leaderboard;
    private int _nextTag = 1;

    public LeaderboardServiceTests() => _leaderboard = new LeaderboardService(_accounts, _stats, _time);

    private Guid Player(string username, long bestScore, string? displayName = null)
    {
        var account = new Account(Guid.NewGuid(), username, _nextTag++, Account.NoPhrase, _time.GetUtcNow(), [], displayName);
        Assert.True(_accounts.TryAdd(account));
        Score(account.Id, bestScore);
        return account.Id;
    }

    private void Score(Guid account, long bestScore)
        => _stats.Apply(account, Guid.NewGuid(), null, new Dictionary<string, long> { [StatKeys.BestScore] = bestScore }, _time.GetUtcNow(), []);

    private void LetTheAnswerExpire() => _time.Advance(LeaderboardService.KeptFor);

    [Fact]
    public void Top_NobodyScored_IsEmpty() => Assert.Empty(_leaderboard.Top().Plain());

    [Fact]
    public void Top_IsTheHighestScoresFirst_WithRankAndName()
    {
        Player("Ana", 120);
        Player("Bia", 900);
        Player("Caio", 40);

        Assert.Equal(new[] { new LeaderboardEntry(1, "Bia", 900), new LeaderboardEntry(2, "Ana", 120), new LeaderboardEntry(3, "Caio", 40) }, _leaderboard.Top().Plain());
    }

    [Fact]
    public void Top_ShowsTheDisplayName_AndNeverTheTag()
    {
        Player("vini", 500, displayName: "The Snake");
        Player("Ana", 100);

        var top = _leaderboard.Top().Plain();

        Assert.Equal(new[] { "The Snake", "Ana" }, top.Select(entry => entry.Name));
        Assert.DoesNotContain(top, entry => entry.Name.Contains('#'));
    }

    [Fact]
    public void Top_HasAtMostTenPlaces()
    {
        for (var number = 1; number <= LeaderboardService.Size + 3; number++)
            Player($"P{number}", number * 10);

        var top = _leaderboard.Top().Plain();

        Assert.Equal(LeaderboardService.Size, top.Count);
        Assert.Equal(("P13", 130L), (top[0].Name, top[0].Score));
        Assert.Equal(("P4", 40L), (top[^1].Name, top[^1].Score));
    }

    [Fact]
    public void Top_TheSameScore_SharesTheRank_AndTheNextOneCountsThemBoth()
    {
        Player("Ana", 300);
        Player("Bia", 300);
        Player("Caio", 100);

        Assert.Equal(new[] { 1, 1, 3 }, _leaderboard.Top().Plain().Select(entry => entry.Rank));
    }

    [Fact]
    public void Top_StatsOfAnAccountThatIsGone_AreLeftOut()
    {
        Score(Guid.NewGuid(), 999);
        Player("Ana", 100);

        Assert.Equal(new[] { new LeaderboardEntry(1, "Ana", 100) }, _leaderboard.Top().Plain());
    }

    [Fact]
    public void Top_AskedAgainSoon_IsTheSameAnswer_AndANewOneOnceItExpired()
    {
        var ana = Player("Ana", 100);
        var first = _leaderboard.Top();
        Score(ana, 250);

        _time.Advance(LeaderboardService.KeptFor - TimeSpan.FromSeconds(1));
        Assert.Same(first, _leaderboard.Top());

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(new[] { new LeaderboardEntry(1, "Ana", 250) }, _leaderboard.Top().Plain());
    }

    [Fact]
    public void Top_ANewNameIsShownOnceTheAnswerExpired()
    {
        var id = Player("Ana", 100);
        _leaderboard.Top().Plain();
        _accounts.Update(_accounts.Find(id)! with { DisplayName = "Anaconda" });

        LetTheAnswerExpire();

        Assert.Equal("Anaconda", Assert.Single(_leaderboard.Top().Plain()).Name);
    }
}

public sealed class LeaderboardControllerTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);

    private JsonElement Answer()
    {
        var result = Assert.IsType<OkObjectResult>(new LeaderboardController(new LeaderboardService(_accounts, _stats, _time)).Top());
        return JsonSerializer.SerializeToElement(result.Value, result.Value!.GetType(), WebJson);
    }

    private Account Player(string username, int tag, long bestScore)
    {
        var account = new Account(Guid.NewGuid(), username, tag, Account.NoPhrase, _time.GetUtcNow(), []);
        _accounts.TryAdd(account);
        _stats.Apply(account.Id, Guid.NewGuid(), null, new Dictionary<string, long> { [StatKeys.BestScore] = bestScore }, _time.GetUtcNow(), []);
        return account;
    }

    [Fact]
    public void Top_NobodyScored_Is200WithNoEntries()
    {
        var body = Answer();

        Assert.Equal(new[] { "entries", "today" }, body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(0, body.GetProperty("entries").GetArrayLength());
        Assert.Equal(0, body.GetProperty("today").GetArrayLength());
    }

    [Fact]
    public void Top_AnswersRankNameAndScore_AndNothingElseOfTheAccount()
    {
        var account = Player("Vini", 9291, 420);

        var body = Answer();
        var entry = body.GetProperty("entries")[0];

        Assert.Equal(new[] { "rank", "name", "score", "player" }, entry.EnumerateObject().Select(property => property.Name));
        Assert.DoesNotContain("badge", body.GetRawText());
        Assert.Equal((1, "Vini", 420L), (entry.GetProperty("rank").GetInt32(), entry.GetProperty("name").GetString(), entry.GetProperty("score").GetInt64()));
        Assert.DoesNotContain("9291", body.GetRawText());
        Assert.DoesNotContain(account.Id.ToString(), body.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Top_IsAPublicGetOnLeaderboard_AndTheControllerOnlyReads()
    {
        var actions = typeof(LeaderboardController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var method = Assert.Single(actions);

        Assert.Equal("leaderboard", method.GetCustomAttribute<HttpGetAttribute>()!.Template);
        Assert.Single(method.GetCustomAttributes<HttpMethodAttribute>());
        Assert.NotNull(typeof(LeaderboardController).GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Null(method.GetCustomAttribute<ApiKeyAuth>());
    }

    [Fact]
    public void AddAccounts_ResolvesOneLeaderboardOverTheSameStores()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        using var provider = new ServiceCollection().AddLogging().AddAccounts(configuration).BuildServiceProvider();
        var id = provider.GetRequiredService<AccountService>().Register("Vini", null, null, "203.0.113.7").Value!.Account.Id;
        provider.GetRequiredService<AchievementService>().Report(id, Guid.NewGuid(), null, new Dictionary<string, long> { [StatKeys.BestScore] = 77 });

        var leaderboard = provider.GetRequiredService<LeaderboardService>();

        Assert.Same(leaderboard, provider.GetRequiredService<LeaderboardService>());
        Assert.Equal(new[] { new LeaderboardEntry(1, "Vini", 77) }, leaderboard.Top().Plain());
    }
}
