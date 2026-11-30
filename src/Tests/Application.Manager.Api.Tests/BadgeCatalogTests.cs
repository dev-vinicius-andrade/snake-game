using System.Reflection;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Library.Commons.Api.Attributes.Filters;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

public sealed class BadgeCatalogTests
{
    private static readonly IReadOnlyList<AchievementDefinition> Definitions =
    [
        new("first-steps", "game-icons:snake", StatKeys.Games, 1),
        new("high-score", "game-icons:trophy", StatKeys.BestScore, 200),
        new("champion", "game-icons:crown", StatKeys.BestScore, 1000),
    ];

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _store = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly AccountService _accounts;
    private readonly AchievementService _achievements;
    private readonly BadgeCatalog _catalog;
    private int _nextTag = 100;

    public BadgeCatalogTests()
    {
        _accounts = new AccountService(_store, AccountThrottles.Create(_time), null, new RecoveryPhrase(), new SecretHasher(1), _time);
        _achievements = new AchievementService(_store, _stats, _time, Definitions);
        var badges = new BadgeService(_achievements, _stats, _time);
        _catalog = new BadgeCatalog(_achievements, badges, new PlayerDirectory(_store, _stats, _achievements, badges, _time), _stats);
    }

    private void Play(Guid accountId, long bestScore, int games = 1)
        => Assert.True(_achievements.Report(accountId, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = games },
            new Dictionary<string, long> { [StatKeys.BestScore] = bestScore }).Succeeded);

    private Guid Player(string username, long bestScore, bool isBot = false)
    {
        var account = new Account(Guid.NewGuid(), username, _nextTag++, Account.NoPhrase, _time.GetUtcNow(), [], IsBot: isBot);
        Assert.True(_store.TryAdd(account));
        Play(account.Id, bestScore);
        return account.Id;
    }

    private Registration Register() => _accounts.Register("Vini", 9291, null, "203.0.113.7").Value!;

    private JsonElement Get(string? authorization = null)
    {
        var http = new DefaultHttpContext();
        if (authorization is not null)
            http.Request.Headers.Authorization = authorization;
        var controller = new BadgeCatalogController(_catalog, _accounts) { ControllerContext = new ControllerContext { HttpContext = http } };
        var ok = Assert.IsType<OkObjectResult>(controller.List());
        return JsonSerializer.SerializeToElement(ok.Value, ok.Value!.GetType(), WebJson);
    }

    private static IEnumerable<string> Names(JsonElement element) => element.EnumerateObject().Select(property => property.Name);

    private static JsonElement Badge(JsonElement body, string id)
        => body.GetProperty("badges").EnumerateArray().Single(badge => badge.GetProperty("id").GetString() == id);

    [Fact]
    public void For_NoAccount_ListsEveryBadgeInTheOrderOfTheGame_WithHowManyHoldEach_AndNoneHeld()
    {
        Player("ana", 50);
        Player("bia", 250);
        Player("caio", 1500);

        var list = _catalog.For(null);

        Assert.Equal(3, list.Players);
        Assert.Null(list.Worn);
        Assert.Equal(new[] { ("first-steps", 3), ("high-score", 2), ("champion", 1) }, list.Badges.Select(badge => (badge.Entry.Id, badge.Holders)));
        Assert.All(list.Badges, badge => Assert.Null(badge.UnlockedAt));
    }

    [Fact]
    public void For_AnAccount_SaysWhenItUnlockedWhatItHolds_AndWhichOneItWears()
    {
        Player("ana", 50);
        var good = Player("bia", 250);

        var list = _catalog.For(good);

        Assert.Equal("high-score", list.Worn);
        Assert.Equal(new DateTimeOffset?[] { _time.GetUtcNow(), _time.GetUtcNow(), null }, list.Badges.Select(badge => badge.UnlockedAt));
    }

    [Fact]
    public void For_ABadgeNobodyHolds_HasNoHolders()
    {
        Player("ana", 50);

        Assert.Equal(0, _catalog.For(null).Badges.Single(badge => badge.Entry.Id == "champion").Holders);
    }

    [Fact]
    public void For_AnAccountThatIsGone_IsAsForNoAccount()
    {
        Player("ana", 50);

        var list = _catalog.For(Guid.NewGuid());

        Assert.Null(list.Worn);
        Assert.All(list.Badges, badge => Assert.Null(badge.UnlockedAt));
    }

    [Fact]
    public void For_OnlyListsTheAchievementsThatAreOn()
    {
        var catalog = new MemoryAchievementCatalog();
        catalog.Save(new AchievementEntry("first-steps", "game-icons:snake", StatKeys.Games, 1));
        catalog.Save(new AchievementEntry("retired", "game-icons:crown", StatKeys.Games, 2, Enabled: false));
        var achievements = new AchievementService(_store, _stats, _time, catalog: catalog);
        var badges = new BadgeService(achievements, _stats, _time);
        var listed = new BadgeCatalog(achievements, badges, new PlayerDirectory(_store, _stats, achievements, badges, _time), _stats);

        Assert.Equal(new[] { "first-steps" }, listed.For(null).Badges.Select(badge => badge.Entry.Id));
    }

    [Fact]
    public void List_WithoutAToken_Is200WithEveryBadge_NotSignedIn()
    {
        Player("ana", 250);

        var body = Get();

        Assert.Equal(new[] { "players", "signedIn", "badges" }, Names(body));
        Assert.Equal(1, body.GetProperty("players").GetInt32());
        Assert.False(body.GetProperty("signedIn").GetBoolean());
        Assert.Equal(new[] { "first-steps", "high-score", "champion" }, body.GetProperty("badges").EnumerateArray().Select(badge => badge.GetProperty("id").GetString()));
        Assert.Equal(new[] { "id", "icon", "stat", "threshold", "texts", "tier", "title", "holders" }, Names(Badge(body, "high-score")));
        Assert.Equal(AchievementTiers.Common, Badge(body, "high-score").GetProperty("tier").GetString());
        Assert.Equal(("game-icons:trophy", StatKeys.BestScore, 200L, 1),
            (Badge(body, "high-score").GetProperty("icon").GetString(), Badge(body, "high-score").GetProperty("stat").GetString(),
                Badge(body, "high-score").GetProperty("threshold").GetInt64(), Badge(body, "high-score").GetProperty("holders").GetInt32()));
    }

    [Fact]
    public void List_WithAValidToken_IsSignedIn_WithWhatTheCallerHoldsAndWears()
    {
        var registration = Register();
        Play(registration.Account.Id, 250);

        var body = Get($"Bearer {registration.Token}");

        Assert.Equal(new[] { "players", "signedIn", "worn", "badges" }, Names(body));
        Assert.True(body.GetProperty("signedIn").GetBoolean());
        Assert.Equal("high-score", body.GetProperty("worn").GetString());
        Assert.Equal(_time.GetUtcNow(), Badge(body, "first-steps").GetProperty("unlockedAt").GetDateTimeOffset());
        Assert.False(Badge(body, "champion").TryGetProperty("unlockedAt", out _));
    }

    [Theory]
    [InlineData("Bearer")]
    [InlineData("Bearer not-a-token")]
    [InlineData("Basic dmluaTpwYXNzd29yZA==")]
    public void List_WithATokenThatIsNotOne_IsStill200_NotSignedIn(string authorization)
    {
        var registration = Register();
        Play(registration.Account.Id, 250);

        var body = Get(authorization);

        Assert.False(body.GetProperty("signedIn").GetBoolean());
        Assert.All(body.GetProperty("badges").EnumerateArray(), badge => Assert.False(badge.TryGetProperty("unlockedAt", out _)));
    }

    [Fact]
    public void List_CountsBotSnakesAsPlayers_AndSaysNothingThatTellsThemApart()
    {
        Player("ana", 250);
        Player("luca_07", 1500, isBot: true);

        var raw = Get().GetRawText();

        Assert.Equal(2, Get().GetProperty("players").GetInt32());
        Assert.Equal(2, Badge(Get(), "high-score").GetProperty("holders").GetInt32());
        Assert.DoesNotContain("bot", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("luca", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void List_IsAGetOfBadges_ForAnyone_WithNoApiKey()
    {
        var method = typeof(BadgeCatalogController).GetMethod(nameof(BadgeCatalogController.List))!;

        Assert.Equal("badges", method.GetCustomAttribute<HttpGetAttribute>()!.Template);
        Assert.NotNull(typeof(BadgeCatalogController).GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Null(method.GetCustomAttribute<ApiKeyAuth>());
    }
}
