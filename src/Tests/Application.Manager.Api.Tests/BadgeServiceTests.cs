using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Library.Commons.Api.Attributes.Filters;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;
using System.Reflection;
using System.Text.Json;

namespace Application.Manager.Api.Tests;

public sealed class BadgeServiceTests
{
    private static readonly IReadOnlyList<AchievementDefinition> Definitions =
    [
        new("first-steps", "game-icons:snake", StatKeys.Games, 1),
        new("high-score", "game-icons:trophy", StatKeys.BestScore, 200),
        new("champion", "game-icons:crown", StatKeys.BestScore, 1000),
    ];

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly MemoryScoreBoardStore _boards = new();
    private readonly AchievementService _achievements;
    private readonly BadgeService _badges;
    private int _nextTag = 1;

    public BadgeServiceTests()
    {
        _achievements = new AchievementService(_accounts, _stats, _time, Definitions);
        _badges = new BadgeService(_achievements, _stats, _time);
    }

    private Guid Account(string username, long bestScore, int games = 1, bool isBot = false)
    {
        var account = new Account(Guid.NewGuid(), username, _nextTag++, Application.Manager.Api.Accounts.Account.NoPhrase, _time.GetUtcNow(), [], IsBot: isBot);
        Assert.True(_accounts.TryAdd(account));
        var report = _achievements.Report(account.Id, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = games },
            new Dictionary<string, long> { [StatKeys.BestScore] = bestScore });
        Assert.True(report.Succeeded);
        return account.Id;
    }

    [Fact]
    public void Of_IsTheRarestAchievementTheAccountUnlocked()
    {
        var beginner = Account("ana", 50);
        var good = Account("bia", 250);
        var best = Account("caio", 1500);
        // Everyone has first-steps (3), two have high-score, one has champion: the rarer wins.

        Assert.Equal(new PlayerBadge("first-steps", "game-icons:snake"), _badges.Of(beginner));
        Assert.Equal(new PlayerBadge("high-score", "game-icons:trophy"), _badges.Of(good));
        Assert.Equal(new PlayerBadge("champion", "game-icons:crown"), _badges.Of(best));
    }

    [Fact]
    public void Of_AnEasyAchievementFewHave_WinsOverAHardOneEveryoneHas()
    {
        foreach (var number in Enumerable.Range(1, 3)) Account($"champ{number}", 1500, games: 0);
        var odd = Account("odd", 1500);

        Assert.Equal(new PlayerBadge("first-steps", "game-icons:snake"), _badges.Of(odd));
    }

    [Fact]
    public void Of_BetweenTwoAsRare_IsTheOneLaterInTheList()
    {
        var only = Account("solo", 1500);

        Assert.Equal(new PlayerBadge("champion", "game-icons:crown"), _badges.Of(only));
    }

    [Fact]
    public void Of_CountsWhoHasWhatAgainOnlyAfterAWhile()
    {
        var first = Account("ana", 1500, games: 0);
        Assert.Equal("champion", _badges.Of(first)!.Id);
        foreach (var number in Enumerable.Range(1, 2)) Account($"late{number}", 1500, games: 0);
        var odd = Account("odd", 250);

        // odd has first-steps (1 holder) and high-score (4 holders), but the count is the old one, where it is in neither: the later wins.
        Assert.Equal("high-score", _badges.Of(odd)!.Id);

        _time.Advance(BadgeService.CountsKeptFor);

        Assert.Equal("first-steps", _badges.Of(odd)!.Id);
    }

    [Fact]
    public void Report_ABot_NeverAddsUpTimePlayed_SoItEarnsNothingForIt_WhileAPersonDoes()
    {
        var achievements = new AchievementService(_accounts, _stats, _time, [new("marathon", "game-icons:sands-of-time", StatKeys.PlaySeconds, 3600), .. Definitions]);
        var bot = new Account(Guid.NewGuid(), "luca_07", 901, Application.Manager.Api.Accounts.Account.NoPhrase, _time.GetUtcNow(), [], IsBot: true);
        var person = new Account(Guid.NewGuid(), "ana", 902, Application.Manager.Api.Accounts.Account.NoPhrase, _time.GetUtcNow(), []);
        Assert.True(_accounts.TryAdd(bot) && _accounts.TryAdd(person));
        var life = new Dictionary<string, long> { [StatKeys.Games] = 1, [StatKeys.PlaySeconds] = 5000, [StatKeys.Kills] = 3 };

        var ofBot = achievements.Report(bot.Id, Guid.NewGuid(), life, null);
        var ofPerson = achievements.Report(person.Id, Guid.NewGuid(), life, null);

        Assert.Equal(new[] { "first-steps" }, ofBot.Value!.Ids);
        Assert.Equal(new[] { "marathon", "first-steps" }, ofPerson.Value!.Ids);
        Assert.Equal((0L, 1L, 3L), (_stats.Get(bot.Id).ValueOf(StatKeys.PlaySeconds), _stats.Get(bot.Id).ValueOf(StatKeys.Games), _stats.Get(bot.Id).ValueOf(StatKeys.Kills)));
        Assert.Equal(5000, _stats.Get(person.Id).ValueOf(StatKeys.PlaySeconds));
    }

    [Fact]
    public void Of_AnAccountThatUnlockedNothing_OrThatIsNotThere_HasNoBadge()
    {
        var idle = Account("ana", 0, games: 0);

        Assert.Null(_badges.Of(idle));
        Assert.Null(_badges.Of(Guid.NewGuid()));
        Assert.Empty(_badges.Of((IReadOnlyCollection<Guid>?)null));
    }

    [Fact]
    public void Of_Many_GivesOnlyTheAccountsWithABadge()
    {
        var idle = Account("ana", 0, games: 0);
        var good = Account("bia", 250);

        var badges = _badges.Of([idle, good, good]);

        Assert.Equal(new[] { KeyValuePair.Create(good, new PlayerBadge("high-score", "game-icons:trophy")) }, badges);
    }

    [Fact]
    public void Leaderboard_ShowsTheBadgeOfAccounts_BotsToo_AndNoneForAGuest()
    {
        var person = Account("Lucio", 1206);
        var bot = Account("luca_07", 250, isBot: true);
        new ScoreIntake(_accounts, _boards, _time).Take([new ReportedScore("Zeca", null, 180), new ReportedScore("luca_07", bot, 90)]);
        var leaderboard = new LeaderboardService(_accounts, _stats, _time, _boards, _badges);

        Assert.Equal(
            new[] { new LeaderboardEntry(1, "Lucio", 1206, "game-icons:crown", "champion"), new LeaderboardEntry(2, "luca_07", 250, "game-icons:trophy", "high-score"), new LeaderboardEntry(3, "Zeca", 180) },
            leaderboard.Top());
        Assert.Equal(new[] { new LeaderboardEntry(1, "Zeca", 180), new LeaderboardEntry(2, "luca_07", 90, "game-icons:trophy", "high-score") }, leaderboard.Today());
    }

    [Fact]
    public void Leaderboard_Answer_HasTheBadgeOnlyWhereThereIsOne()
    {
        Account("Lucio", 1206);
        new ScoreIntake(_accounts, _boards, _time).Take([new ReportedScore("Zeca", null, 180)]);
        var controller = new LeaderboardController(new LeaderboardService(_accounts, _stats, _time, _boards, _badges));

        var result = Assert.IsType<OkObjectResult>(controller.Top());
        var entries = JsonSerializer.SerializeToElement(result.Value, result.Value!.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web)).GetProperty("entries");

        Assert.Equal(("game-icons:crown", "champion"), (entries[0].GetProperty("badge").GetString(), entries[0].GetProperty("badgeId").GetString()));
        Assert.False(entries[1].TryGetProperty("badge", out _));
        Assert.False(entries[1].TryGetProperty("badgeId", out _));
    }

    [Fact]
    public void Controller_IsForGameServersOnly_AndAnswersAccountAndIcon()
    {
        var good = Account("bia", 250);

        var result = Assert.IsType<JsonResult>(new BadgesController(_badges).Of(new BadgesRequest { AccountIds = [good, Guid.NewGuid()] }));
        var badges = JsonSerializer.SerializeToElement(result.Value, result.Value!.GetType()).GetProperty("badges");

        Assert.NotNull(typeof(BadgesController).GetMethod(nameof(BadgesController.Of))!.GetCustomAttribute<ApiKeyAuth>());
        Assert.Equal(1, badges.GetArrayLength());
        Assert.Equal((good, "high-score", "game-icons:trophy"),
            (badges[0].GetProperty("accountId").GetGuid(), badges[0].GetProperty("id").GetString(), badges[0].GetProperty("icon").GetString()));
    }
}
