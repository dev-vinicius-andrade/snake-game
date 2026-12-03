using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Tests.Persistence;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

public sealed class XpRulesTests
{
    private static Dictionary<string, long> Of(params (string Key, long Value)[] values) => values.ToDictionary(value => value.Key, value => value.Value);

    [Fact]
    public void ALife_GivesHalfItsFoods_FifteenPerKill_ThirtyPerFeat_AndFiveAMinute()
    {
        var xp = XpRules.ForLife(Of((StatKeys.Foods, 71), (StatKeys.Kills, 2), (StatKeys.Bounties, 1), (StatKeys.BossKills, 1), (StatKeys.PlaySeconds, 185)));

        Assert.Equal(35 + 30 + 60 + 15, xp);
    }

    [Fact]
    public void ALife_NeverGivesMoreThanTheCap()
        => Assert.Equal(RuleDefaults.Xp.MaxPerLife, XpRules.ForLife(Of((StatKeys.Kills, 500), (StatKeys.Foods, 100_000))));

    [Fact]
    public void ALife_WithNothingReported_OrNegativeNumbers_GivesNothing()
    {
        Assert.Equal(0, XpRules.ForLife(null));
        Assert.Equal(0, XpRules.ForLife(Of((StatKeys.Kills, -4), (StatKeys.Foods, -50))));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(99, 1)]
    [InlineData(100, 2)]
    [InlineData(299, 2)]
    [InlineData(300, 3)]
    [InlineData(4_500, 10)]
    [InlineData(43_499, 29)]
    [InlineData(43_500, 30)]
    [InlineData(10_000_000, 30)]
    public void TheLevel_FollowsFromTheExperience_AndStopsAtTheHighest(long xp, int level)
        => Assert.Equal(level, XpRules.LevelOf(xp));

    [Fact]
    public void AStanding_SaysHowFarIntoTheLevel_AndWhatTheLevelTakes()
        => Assert.Equal(new Standing(350, 3, 50, 300), XpRules.StandingOf(350));

    [Fact]
    public void AStanding_AtTheHighestLevel_HasNoNext()
        => Assert.Equal(new Standing(50_000, RuleDefaults.Xp.MaxLevel, 0, 0), XpRules.StandingOf(50_000));
}

public sealed class ProgressionServiceTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly MemoryProgressStore _store = new();
    private readonly Guid _account = Guid.NewGuid();

    private ProgressionService Service() => new(_store, _time);

    private static Dictionary<string, long> Kills(long kills) => new() { [StatKeys.Kills] = kills };

    [Fact]
    public void AnAccountThatNeverPlayed_IsAtTheFirstLevel()
        => Assert.Equal(new Standing(0, 1, 0, 100), Service().StandingOf(_account));

    [Fact]
    public void TheFirstLifeOfADay_GivesTheDailyExperienceOnTop_AndTheNextOneDoesNot()
    {
        var service = Service();

        var first = service.Earn(_account, Kills(1), 0);
        var second = service.Earn(_account, Kills(1), 0);

        Assert.Equal((15 + RuleDefaults.Xp.Daily, 15), (first.Earned, second.Earned));
        Assert.Equal(130, second.Standing.Xp);
    }

    [Fact]
    public void TheNextDay_GivesTheDailyExperienceAgain()
    {
        var service = Service();
        service.Earn(_account, Kills(1), 0);
        _time.Advance(TimeSpan.FromDays(1));

        Assert.Equal(15 + RuleDefaults.Xp.Daily, service.Earn(_account, Kills(1), 0).Earned);
    }

    [Fact]
    public void AnAchievementUnlocked_GivesItsExperience()
    {
        var service = Service();
        service.Earn(_account, null, 0);

        Assert.Equal(2 * RuleDefaults.Xp.PerAchievement, service.Earn(_account, null, 2).Earned);
    }

    [Fact]
    public void Earning_SaysWhenALevelWasReached()
    {
        var service = Service();

        var first = service.Earn(_account, Kills(0), 0);
        var second = service.Earn(_account, Kills(1), 0);

        Assert.Equal((2, true), (first.Standing.Level, first.LeveledUp));
        Assert.Equal((2, false), (second.Standing.Level, second.LeveledUp));
    }

    [Fact]
    public void LevelsOf_AnswersEveryAccountAsked_TheOnesThatNeverPlayedAtTheFirst()
    {
        var service = Service();
        var stranger = Guid.NewGuid();
        service.Earn(_account, Kills(20), 0);

        var levels = service.LevelsOf([_account, stranger, _account]);

        Assert.Equal(XpRules.LevelOf(400), levels[_account]);
        Assert.Equal(1, levels[stranger]);
    }
}

public sealed class ProgressionOfALifeTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly ProgressionService _progression;
    private readonly AchievementService _achievements;
    private int _nextTag = 4711;

    public ProgressionOfALifeTests()
    {
        _progression = new ProgressionService(new MemoryProgressStore(), _time);
        _achievements = new AchievementService(_accounts, _stats, _time,
            [new AchievementDefinition("first-blood", "game-icons:sword", StatKeys.Kills, 1), new AchievementDefinition("patient", "game-icons:hourglass", StatKeys.PlaySeconds, 60)],
            progression: _progression);
    }

    private Account Player(string name, bool isBot = false)
    {
        var account = new Account(Guid.NewGuid(), name, _nextTag++, Account.NoPhrase, _time.GetUtcNow(), [], IsBot: isBot);
        Assert.True(_accounts.TryAdd(account));
        return account;
    }

    private static Dictionary<string, long> Life(long kills = 0, long seconds = 0) => new() { [StatKeys.Games] = 1, [StatKeys.Kills] = kills, [StatKeys.PlaySeconds] = seconds };

    private static Dictionary<string, long> Best(long score) => new() { [StatKeys.BestScore] = score };

    [Fact]
    public void AReport_AnswersTheExperienceOfTheLife_OfWhatItUnlocked_AndOfTheDay()
    {
        var account = Player("Vini");

        var xp = _achievements.Report(account.Id, Guid.NewGuid(), Life(kills: 2), Best(50)).Value!.Xp;

        Assert.NotNull(xp);
        Assert.Equal(30 + RuleDefaults.Xp.PerAchievement + RuleDefaults.Xp.Daily, xp.Earned);
        Assert.Equal((230L, 2, true), (xp.Standing.Xp, xp.Standing.Level, xp.LeveledUp));
    }

    [Fact]
    public void AReportSentAgain_GivesNoExperienceTwice()
    {
        var account = Player("Vini");
        var report = Guid.NewGuid();
        _achievements.Report(account.Id, report, Life(kills: 2), Best(50));

        var again = _achievements.Report(account.Id, report, Life(kills: 2), Best(50));

        Assert.Null(again.Value!.Xp);
        Assert.Equal(230, _progression.StandingOf(account.Id).Xp);
    }

    [Fact]
    public void WithoutProgression_AReportStillCounts_AndTellsOfNoExperience()
    {
        var account = Player("Vini");
        var plain = new AchievementService(_accounts, _stats, _time);

        Assert.Null(plain.Report(account.Id, Guid.NewGuid(), Life(kills: 1), Best(10)).Value!.Xp);
    }

    /// <summary>
    /// The stats of every account are public, so a bot whose experience left the time out could be told from a person by adding them up.
    /// The only thing that differs is what differs for anyone: the achievement for time played, which a bot never unlocks.
    /// </summary>
    [Fact]
    public void ABot_EarnsExperienceByTheSameRuleAsAPerson_TimePlayedIncluded()
    {
        var person = Player("Vini");
        var bot = Player("luca_07", isBot: true);

        var ofPerson = _achievements.Report(person.Id, Guid.NewGuid(), Life(seconds: 600), Best(10)).Value!;
        var ofBot = _achievements.Report(bot.Id, Guid.NewGuid(), Life(seconds: 600), Best(10)).Value!;

        Assert.Equal(50 + RuleDefaults.Xp.Daily + RuleDefaults.Xp.PerAchievement * ofPerson.Ids.Count, ofPerson.Xp!.Earned);
        Assert.Equal(50 + RuleDefaults.Xp.Daily + RuleDefaults.Xp.PerAchievement * ofBot.Ids.Count, ofBot.Xp!.Earned);
    }

    [Fact]
    public void TheAnswerToAGameServer_HasTheExperienceAndTheLevel()
    {
        var account = Player("Vini");
        var unlocked = _achievements.Report(account.Id, Guid.NewGuid(), Life(kills: 2), Best(50)).Value!;

        var xp = JsonSerializer.SerializeToElement((StatsReportResponse)unlocked, WebJson).GetProperty("xp");

        Assert.Equal((230, 230, 2, 130, 200, true),
            (xp.GetProperty("earned").GetInt32(), xp.GetProperty("total").GetInt32(), xp.GetProperty("level").GetInt32(),
             xp.GetProperty("intoLevel").GetInt32(), xp.GetProperty("forNext").GetInt32(), xp.GetProperty("leveledUp").GetBoolean()));
    }

    [Fact]
    public void ThePlayersList_AndAPlayer_SayTheLevel_OfPeopleAndBotsAlike_AndNothingElseNew()
    {
        var person = Player("Vini");
        var bot = Player("luca_07", isBot: true);
        _achievements.Report(person.Id, Guid.NewGuid(), Life(kills: 20), Best(90));
        _achievements.Report(bot.Id, Guid.NewGuid(), Life(kills: 20), Best(80));
        var players = new PlayerDirectory(_accounts, _stats, _achievements, new BadgeService(_achievements, _stats, _time), _time, _progression);
        var controller = new PlayersController(players);

        var list = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(controller.List()).Value, WebJson).GetProperty("players");
        var one = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(controller.One(PlayerDirectory.KeyOf(bot.Id))).Value, WebJson);

        var expected = XpRules.LevelOf(300 + RuleDefaults.Xp.PerAchievement + RuleDefaults.Xp.Daily);
        Assert.Equal(new[] { expected, expected }, list.EnumerateArray().Select(player => player.GetProperty("level").GetInt32()));
        Assert.Equal(expected, one.GetProperty("level").GetInt32());
        Assert.DoesNotContain("bot", one.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("xp", list.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheRanking_SaysTheLevelOfAnAccount_AndNoneOfASnakeWithoutOne()
    {
        var person = Player("Vini");
        _achievements.Report(person.Id, Guid.NewGuid(), Life(kills: 20), Best(90));
        var boards = new MemoryScoreBoardStore();
        new ScoreIntake(_accounts, boards, _time, SimpleWordFilter.Default).Take([new ReportedScore("guest", null, 40)]);
        var controller = new LeaderboardController(new LeaderboardService(_accounts, _stats, _time, boards, progression: _progression));

        var entries = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(controller.Top()).Value, WebJson).GetProperty("entries");

        Assert.Equal(XpRules.LevelOf(500), entries[0].GetProperty("level").GetInt32());
        Assert.False(entries[1].TryGetProperty("level", out _));
    }
}

public sealed class EfProgressStoreTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();
    private readonly Guid _account = Guid.NewGuid();

    public void Dispose() => _host.Dispose();

    private EfProgressStore Store() => new(_host.Factory);

    [Fact]
    public void AnAccountWithNothingKept_HasNoProgress()
    {
        Assert.Equal(Progress.None, Store().Get(_account));
        Assert.Empty(Store().XpOf([_account]));
    }

    [Fact]
    public void AChange_IsKept_WithItsDay_AndTheNextOneStartsFromIt()
    {
        var day = new DateOnly(2026, 11, 30);
        Store().Change(_account, kept => new Progress(kept.Xp + 120, day));

        var after = Store().Change(_account, kept => kept with { Xp = kept.Xp + 30 });

        Assert.Equal(new Progress(150, day), after);
        Assert.Equal(new Progress(150, day), Store().Get(_account));
    }

    [Fact]
    public void AChangeThatAnswersNothing_KeepsWhatWasThere()
    {
        Store().Change(_account, _ => new Progress(40));

        Assert.Equal(new Progress(40), Store().Change(_account, _ => null));
    }

    [Fact]
    public void XpOf_AnswersOnlyTheAccountsAskedThatHaveAny()
    {
        var other = Guid.NewGuid();
        Store().Change(_account, _ => new Progress(40));
        Store().Change(other, _ => new Progress(900));

        var xp = Store().XpOf([_account, Guid.NewGuid()]);

        Assert.Equal(new Dictionary<Guid, long> { [_account] = 40 }, xp);
    }
}
