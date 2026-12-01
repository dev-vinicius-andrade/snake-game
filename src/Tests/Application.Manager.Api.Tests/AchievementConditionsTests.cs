using Application.Manager.Api.Accounts;
using Library.Commons.Game.Domain.Entities;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>An achievement that asks for several things at once (docs/ACHIEVEMENTS.md, Combined achievements): the rule, its two scopes and what makes one acceptable.</summary>
public sealed class AchievementConditionsTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly Account _account;

    public AchievementConditionsTests()
    {
        _account = new Account(Guid.NewGuid(), "Vini", 9291, "pbkdf2-sha256$1$c2FsdA==$aGFzaA==", _time.GetUtcNow(), []);
        _accounts.TryAdd(_account);
    }

    private static AchievementDefinition Combined(string scope, string tier = AchievementTiers.Common)
        => new("storm-hunter", "game-icons:trophy", StatKeys.Kills, 5, tier, Scope: scope,
            Also: [new AchievementCondition(StatKeys.LongestLife, 600), new AchievementCondition(StatKeys.LightningHits, 3)]);

    private AchievementService Service(params AchievementDefinition[] definitions) => new(_accounts, _stats, _time, definitions);

    private IReadOnlyList<string> Report(AchievementService service, params (string Key, long Value)[] life)
    {
        var counters = life.Where(value => StatKeys.IsCounter(value.Key)).ToDictionary(value => value.Key, value => value.Value);
        var maxima = life.Where(value => StatKeys.IsMaximum(value.Key)).ToDictionary(value => value.Key, value => value.Value);
        var result = service.Report(_account.Id, Guid.NewGuid(), counters, maxima);
        Assert.True(result.Succeeded);
        return result.Value.Ids;
    }

    [Fact]
    public void ADefinitionWithNoExtraConditions_HasOneCondition_OverAllLives()
    {
        var single = new AchievementDefinition("hunter", "game-icons:crosshair", StatKeys.Kills, 25);

        Assert.Equal([new AchievementCondition(StatKeys.Kills, 25)], single.Conditions);
        Assert.False(single.IsCombined);
        Assert.Equal(AchievementScopes.Lifetime, single.Scope);
    }

    [Fact]
    public void ACombinedDefinition_ListsItsFirstConditionFirst()
        => Assert.Equal([StatKeys.Kills, StatKeys.LongestLife, StatKeys.LightningHits], Combined(AchievementScopes.OneLife).Conditions.Select(condition => condition.Stat));

    [Fact]
    public void Lifetime_NeedsEveryCondition_AllOfThem()
    {
        var service = Service(Combined(AchievementScopes.Lifetime));

        Assert.Empty(Report(service, (StatKeys.Kills, 9), (StatKeys.LongestLife, 700)));
        Assert.Equal(["storm-hunter"], Report(service, (StatKeys.LightningHits, 3)));
    }

    [Fact]
    public void Lifetime_AddsUpTheLives_SoPartsFromDifferentLivesCount()
    {
        var service = Service(Combined(AchievementScopes.Lifetime));

        Assert.Empty(Report(service, (StatKeys.Kills, 3), (StatKeys.LongestLife, 100)));
        Assert.Empty(Report(service, (StatKeys.Kills, 2), (StatKeys.LongestLife, 650)));
        Assert.Equal(["storm-hunter"], Report(service, (StatKeys.LightningHits, 3)));
    }

    [Fact]
    public void OneLife_UnlocksWhenOneLifeMeetsEveryCondition()
    {
        var service = Service(Combined(AchievementScopes.OneLife));

        var unlocked = Report(service, (StatKeys.Kills, 5), (StatKeys.LongestLife, 600), (StatKeys.LightningHits, 3));

        Assert.Equal(["storm-hunter"], unlocked);
        Assert.Contains("storm-hunter", _stats.Get(_account.Id).Unlocked.Keys);
    }

    [Fact]
    public void OneLife_TwoLivesThatEachMeetPart_DoNotUnlockIt()
    {
        var service = Service(Combined(AchievementScopes.OneLife));

        // Together the lives have 8 kills, 700 seconds and 3 lightning hits: more than enough over all lives, but never in the same life.
        Assert.Empty(Report(service, (StatKeys.Kills, 5), (StatKeys.LongestLife, 100), (StatKeys.LightningHits, 0)));
        Assert.Empty(Report(service, (StatKeys.Kills, 3), (StatKeys.LongestLife, 600), (StatKeys.LightningHits, 1)));
        Assert.Empty(Report(service, (StatKeys.Kills, 0), (StatKeys.LongestLife, 0), (StatKeys.LightningHits, 2)));
        Assert.DoesNotContain("storm-hunter", _stats.Get(_account.Id).Unlocked.Keys);
        var totals = _stats.Get(_account.Id);
        Assert.True(totals.ValueOf(StatKeys.Kills) >= 5 && totals.ValueOf(StatKeys.LongestLife) >= 600 && totals.ValueOf(StatKeys.LightningHits) >= 3);
    }

    [Fact]
    public void OneLife_ALaterLifeThatMeetsThemAll_UnlocksItEvenAfterWeakerOnes()
    {
        var service = Service(Combined(AchievementScopes.OneLife));
        Report(service, (StatKeys.Kills, 4), (StatKeys.LongestLife, 900), (StatKeys.LightningHits, 9));

        var unlocked = Report(service, (StatKeys.Kills, 6), (StatKeys.LongestLife, 610), (StatKeys.LightningHits, 3));

        Assert.Equal(["storm-hunter"], unlocked);
    }

    [Fact]
    public void OneLife_AMaximumOfTheLifeIsCheckedAgainstThatLifeToo()
    {
        var service = Service(new AchievementDefinition("sprint-life", "game-icons:trophy", StatKeys.BestScore, 300, Scope: AchievementScopes.OneLife,
            Also: [new AchievementCondition(StatKeys.BestKillsIn30s, 3)]));

        Assert.Empty(Report(service, (StatKeys.BestScore, 900), (StatKeys.BestKillsIn30s, 1)));
        Assert.Empty(Report(service, (StatKeys.BestScore, 100), (StatKeys.BestKillsIn30s, 4)));
        Assert.Equal(["sprint-life"], Report(service, (StatKeys.BestScore, 300), (StatKeys.BestKillsIn30s, 3)));
    }

    [Fact]
    public void OneLife_WithASingleCondition_IsCheckedAgainstTheLifeAlone()
    {
        var service = Service(new AchievementDefinition("one-go", "game-icons:trophy", StatKeys.Kills, 5, Scope: AchievementScopes.OneLife));

        Assert.Empty(Report(service, (StatKeys.Kills, 3)));
        Assert.Empty(Report(service, (StatKeys.Kills, 3)));
        Assert.Equal(["one-go"], Report(service, (StatKeys.Kills, 5)));
    }

    [Fact]
    public void ASingleCondition_BehavesAsItAlwaysDid_OverTheTotals()
    {
        var service = Service(new AchievementDefinition("hunter", "game-icons:crosshair", StatKeys.Kills, 5));

        Assert.Empty(Report(service, (StatKeys.Kills, 3)));
        Assert.Equal(["hunter"], Report(service, (StatKeys.Kills, 2)));
        Assert.Empty(Report(service, (StatKeys.Kills, 9)));
    }

    [Fact]
    public void AnUnlockedCombinedAchievement_IsNotUnlockedAgain()
    {
        var service = Service(Combined(AchievementScopes.OneLife));
        Report(service, (StatKeys.Kills, 5), (StatKeys.LongestLife, 600), (StatKeys.LightningHits, 3));

        Assert.Empty(Report(service, (StatKeys.Kills, 50), (StatKeys.LongestLife, 6000), (StatKeys.LightningHits, 30)));
    }

    [Fact]
    public void ALifeThatDoesNotSayAStat_CountsAsZeroForIt()
    {
        var service = Service(Combined(AchievementScopes.OneLife));

        Assert.Empty(Report(service, (StatKeys.Kills, 5), (StatKeys.LongestLife, 600)));
    }

    // ---- bots ----

    [Fact]
    public void ABotSnake_UnlocksACombinedOneUnderTheSameLimitsAsAnyOther()
    {
        var bot = new Account(Guid.NewGuid(), "Bot", 1, "pbkdf2-sha256$1$c2FsdA==$aGFzaA==", _time.GetUtcNow(), []) with { IsBot = true };
        _accounts.TryAdd(bot);
        var service = Service(
            Combined(AchievementScopes.OneLife, AchievementTiers.Rare) with { Id = "rare-one" },
            Combined(AchievementScopes.OneLife, AchievementTiers.Epic) with { Id = "epic-one" },
            new AchievementDefinition("time-one", "game-icons:trophy", StatKeys.Kills, 5, AchievementTiers.Common, Scope: AchievementScopes.OneLife,
                Also: [new AchievementCondition(StatKeys.PlaySeconds, 100)]));

        var result = service.Report(bot.Id, Guid.NewGuid(),
            new Dictionary<string, long> { [StatKeys.Kills] = 5, [StatKeys.LightningHits] = 3, [StatKeys.PlaySeconds] = 700 },
            new Dictionary<string, long> { [StatKeys.LongestLife] = 700 });

        // Nothing above rare, and nothing that asks for the time played.
        Assert.Equal(["rare-one"], result.Value.Ids);
    }

    // ---- validation ----

    private static AchievementEntry Entry(string scope = AchievementScopes.Lifetime, string stat = StatKeys.Kills, long threshold = 5,
        IReadOnlyList<AchievementCondition>? also = null, string? tier = null, bool title = false)
        => new("storm-hunter", "game-icons:trophy", stat, threshold, Tier: tier, Title: title, Scope: scope, Also: also);

    [Fact]
    public void ACombinedEntryThatIsGood_IsAccepted()
        => Assert.Null(AchievementRules.Validate(Entry(AchievementScopes.OneLife, also: [new(StatKeys.LongestLife, 600), new(StatKeys.LightningHits, 3)])));

    [Fact]
    public void AnEntryWithNoExtraConditions_IsAcceptedAsBefore()
        => Assert.Null(AchievementRules.Validate(Entry()));

    [Fact]
    public void ANameOfAScopeThatIsNotOne_IsRefused()
        => Assert.Equal(AchievementErrors.InvalidScope, AchievementRules.Validate(Entry("forever")));

    [Fact]
    public void AnUnknownStat_InAnExtraCondition_IsRefused()
        => Assert.Equal(AchievementErrors.InvalidStat, AchievementRules.Validate(Entry(also: [new("pizzas", 3)])));

    [Fact]
    public void AThresholdUnderOne_InAnExtraCondition_IsRefused()
        => Assert.Equal(AchievementErrors.InvalidThreshold, AchievementRules.Validate(Entry(also: [new(StatKeys.Foods, 0)])));

    [Fact]
    public void AThresholdOverTheMost_InAnExtraCondition_IsRefused()
        => Assert.Equal(AchievementErrors.InvalidThreshold, AchievementRules.Validate(Entry(also: [new(StatKeys.Foods, AchievementRules.MaxThreshold + 1)])));

    [Fact]
    public void TheSameStatTwice_IsRefused()
    {
        Assert.Equal(AchievementErrors.DuplicateStat, AchievementRules.Validate(Entry(also: [new(StatKeys.Kills, 9)])));
        Assert.Equal(AchievementErrors.DuplicateStat, AchievementRules.Validate(Entry(also: [new(StatKeys.Foods, 9), new(StatKeys.Foods, 20)])));
    }

    [Fact]
    public void MoreThanFourConditions_AreRefused_AndFourAreFine()
    {
        var four = new AchievementCondition[] { new(StatKeys.Foods, 1), new(StatKeys.Prizes, 1), new(StatKeys.LongestLife, 60) };
        AchievementCondition[] five = [.. four, new(StatKeys.BossKills, 1)];

        Assert.Null(AchievementRules.Validate(Entry(also: four)));
        Assert.Equal(AchievementErrors.TooManyConditions, AchievementRules.Validate(Entry(also: five)));
    }

    [Theory]
    [InlineData(StatKeys.Games)]
    [InlineData(StatKeys.Deaths)]
    public void InOneLife_AStatThatALifeDoesNotReportForItself_IsRefused(string stat)
    {
        Assert.Equal(AchievementErrors.NotPerLife, AchievementRules.Validate(Entry(AchievementScopes.OneLife, stat)));
        Assert.Equal(AchievementErrors.NotPerLife, AchievementRules.Validate(Entry(AchievementScopes.OneLife, also: [new(stat, 2)])));
        Assert.Null(AchievementRules.Validate(Entry(AchievementScopes.Lifetime, stat)));
    }

    [Fact]
    public void EveryStatBut_GamesAndDeaths_IsAPerLifeStat()
    {
        Assert.DoesNotContain(StatKeys.Games, StatKeys.PerLife);
        Assert.DoesNotContain(StatKeys.Deaths, StatKeys.PerLife);
        Assert.Equal(StatKeys.Counters.Count + StatKeys.Maxima.Count - 2, StatKeys.PerLife.Count);
        Assert.Contains(StatKeys.LightningHits, StatKeys.PerLife);
    }

    [Fact]
    public void ACombinedUniqueAchievement_IsRefused()
    {
        Assert.Equal(AchievementErrors.CombinedUnique,
            AchievementRules.Validate(Entry(stat: StatKeys.BestScore, tier: AchievementTiers.Unique, also: [new(StatKeys.BestKillsInLife, 2)])));
        Assert.Equal(AchievementErrors.CombinedUnique,
            AchievementRules.Validate(Entry(AchievementScopes.OneLife, StatKeys.BestScore, tier: AchievementTiers.Unique)));
        Assert.Null(AchievementRules.Validate(Entry(stat: StatKeys.BestScore, tier: AchievementTiers.Unique, title: true)));
    }

    [Fact]
    public void EveryErrorHasWordsForAPerson()
    {
        var codes = typeof(AchievementErrors).GetFields().Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!);

        Assert.All(codes, code => Assert.NotEqual(code, AchievementRules.Explain(code)));
    }
}
