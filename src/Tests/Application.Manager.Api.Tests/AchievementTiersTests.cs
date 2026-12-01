using Application.Manager.Api.Accounts;
using Library.Commons.Game.Domain.Entities;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>The tier of an achievement, what a bot snake may unlock, which badge is worn, and the unique ones that have one holder.</summary>
public sealed class AchievementTiersTests
{
    private static readonly IReadOnlyList<AchievementDefinition> Definitions =
    [
        new("first-steps", "game-icons:snake", StatKeys.Games, 1),
        new("champion", "game-icons:crown", StatKeys.BestScore, 1000, AchievementTiers.Rare),
        new("legend", "game-icons:diamond-hard", StatKeys.BestScore, 5000, AchievementTiers.Epic),
        new("myth", "game-icons:all-seeing-eye", StatKeys.BestScore, 10000, AchievementTiers.Legendary),
        new("pioneer", "mdi-flag-checkered", StatKeys.BestScore, 10000, AchievementTiers.Unique),
        new("score-king", "mdi-chess-king", StatKeys.BestScore, 2000, AchievementTiers.Unique, Title: true),
    ];

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly AchievementService _achievements;
    private readonly BadgeService _badges;
    private int _nextTag = 1;

    public AchievementTiersTests()
    {
        _achievements = new AchievementService(_accounts, _stats, _time, Definitions);
        _badges = new BadgeService(_achievements, _stats, _time);
    }

    private Guid Account(string username, bool isBot = false)
    {
        var account = new Account(Guid.NewGuid(), username, _nextTag++, Application.Manager.Api.Accounts.Account.NoPhrase, _time.GetUtcNow(), [], IsBot: isBot);
        Assert.True(_accounts.TryAdd(account));
        return account.Id;
    }

    private IReadOnlyList<string> Score(Guid accountId, long bestScore)
    {
        var report = _achievements.Report(accountId, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = 1 },
            new Dictionary<string, long> { [StatKeys.BestScore] = bestScore });
        Assert.True(report.Succeeded);
        return report.Value!.Ids;
    }

    private IReadOnlyCollection<string> Held(Guid accountId) => _stats.Get(accountId).Unlocked.Keys.ToList();

    [Fact]
    public void Tiers_GoFromCommonToUnique_AndRankInThatOrder()
    {
        Assert.Equal(new[] { "common", "uncommon", "rare", "epic", "legendary", "unique" }, AchievementTiers.All);
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, AchievementTiers.All.Select(AchievementTiers.Rank));
        Assert.Equal(0, AchievementTiers.Rank("nonsense"));
        Assert.False(AchievementTiers.IsKnown("nonsense"));
    }

    [Fact]
    public void TheGame_HasEveryTier_KnownTiersOnly_AndItsTitlesAreUniqueOnesOnAMaximum()
    {
        Assert.All(Achievements.Defaults, definition => Assert.True(AchievementTiers.IsKnown(definition.Tier), definition.Id));
        Assert.Equal(AchievementTiers.All.ToHashSet(), Achievements.Defaults.Select(definition => definition.Tier).ToHashSet());
        Assert.All(Achievements.Defaults.Where(definition => definition.Title),
            definition => Assert.True(definition.IsUnique && StatKeys.IsMaximum(definition.Stat), definition.Id));
        // None of the game's own is "first ever, kept for good": that would put it out of everybody else's reach.
        Assert.DoesNotContain(Achievements.Defaults, definition => definition.IsUnique && !definition.Title);
        Assert.Equal(Achievements.Defaults.Count, Achievements.Defaults.Select(definition => definition.Id).Distinct().Count());
    }

    [Fact]
    public void AnEntry_HasTheTierGiven_ElseTheOneOfTheGameForItsId_ElseCommon()
    {
        Assert.Equal(AchievementTiers.Epic, new AchievementEntry("myth", "mdi-eye", StatKeys.BestScore, 5, Tier: AchievementTiers.Epic).EffectiveTier);
        Assert.Equal(AchievementTiers.Legendary, new AchievementEntry("myth", "mdi-eye", StatKeys.BestScore, 5).EffectiveTier);
        Assert.Equal(AchievementTiers.Common, new AchievementEntry("made-up", "mdi-eye", StatKeys.BestScore, 5).EffectiveTier);
        Assert.Equal(AchievementTiers.Legendary, new AchievementEntry("myth", "mdi-eye", StatKeys.BestScore, 5).ToDefinition().Tier);
    }

    [Fact]
    public void AnEntry_IsATitleOnlyWhenItIsUnique()
    {
        Assert.False(new AchievementEntry("made-up", "mdi-eye", StatKeys.BestScore, 5, Tier: AchievementTiers.Epic, Title: true).ToDefinition().Title);
        Assert.True(new AchievementEntry("made-up", "mdi-eye", StatKeys.BestScore, 5, Tier: AchievementTiers.Unique, Title: true).ToDefinition().Title);
    }

    [Fact]
    public void Rules_RefuseATierThatIsNotOne_AndATitleThatIsNotUniqueOrNotOnAMaximum()
    {
        var entry = new AchievementEntry("made-up", "mdi-eye", StatKeys.BestScore, 5);

        Assert.Null(AchievementRules.Validate(entry with { Tier = AchievementTiers.Unique, Title = true }));
        Assert.Null(AchievementRules.Validate(entry with { Tier = AchievementTiers.Unique }));
        Assert.Null(AchievementRules.Validate(entry with { Tier = AchievementTiers.Epic }));
        Assert.Equal(AchievementErrors.InvalidTier, AchievementRules.Validate(entry with { Tier = "mythic" }));
        Assert.Equal(AchievementErrors.InvalidTier, AchievementRules.Validate(entry with { Tier = AchievementTiers.Epic, Title = true }));
        Assert.Equal(AchievementErrors.InvalidTier, AchievementRules.Validate(entry with { Stat = StatKeys.Kills, Tier = AchievementTiers.Unique, Title = true }));
    }

    [Fact]
    public void ABot_UnlocksNothingAboveRare_WhileAPersonDoes()
    {
        var bot = Account("luca_07", isBot: true);
        var person = Account("ana");

        Score(bot, 20000);
        Score(person, 6000);

        Assert.Equal(new[] { "first-steps", "champion" }, Held(bot));
        Assert.Contains("legend", Held(person));
    }

    [Fact]
    public void Badge_IsTheOneOfTheHighestTier_EvenWhenAnEasierOneIsHeldByFewer()
    {
        // Nobody else played a game: first-steps has one holder, as legend has. The tier decides.
        var achievements = new AchievementService(_accounts, _stats, _time, [Definitions[2], Definitions[0]]);
        var person = Account("ana");
        achievements.Report(person, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = 1 }, new Dictionary<string, long> { [StatKeys.BestScore] = 6000 });

        Assert.Equal("legend", new BadgeService(achievements, _stats, _time).Of(person)!.Id);
    }

    [Fact]
    public void Badge_AUniqueOne_WinsOverALegendaryOne()
    {
        var person = Account("ana");
        Score(person, 12000);

        Assert.Contains(_badges.Of(person)!.Id, new[] { "pioneer", "score-king" });
    }

    [Fact]
    public void AUnique_GoesToTheFirstToGetThere_AndStaysThere()
    {
        var first = Account("ana");
        var second = Account("bia");

        var ofFirst = Score(first, 10000);
        var ofSecond = Score(second, 50000);

        Assert.Contains("pioneer", ofFirst);
        Assert.DoesNotContain("pioneer", ofSecond);
        Assert.Contains("myth", ofSecond);
        Assert.Equal(new[] { first }, _stats.HoldersOf("pioneer"));
    }

    [Fact]
    public void AUnique_IsNotGivenTwiceToItsHolder()
    {
        var first = Account("ana");
        Score(first, 10000);

        Assert.DoesNotContain("pioneer", Score(first, 11000));
        Assert.Equal(new[] { first }, _stats.HoldersOf("pioneer"));
    }

    [Fact]
    public void ATitle_GoesToTheRecordHolder_AndPassesOnWhenTheRecordIsBeaten()
    {
        var first = Account("ana");
        var second = Account("bia");

        Assert.Contains("score-king", Score(first, 2500));
        Assert.DoesNotContain("score-king", Score(second, 2400));
        Assert.Equal(new[] { first }, _stats.HoldersOf("score-king"));

        Assert.Contains("score-king", Score(second, 2600));

        Assert.Equal(new[] { second }, _stats.HoldersOf("score-king"));
        Assert.DoesNotContain("score-king", Held(first));
        Assert.Equal(_time.GetUtcNow(), _stats.Get(second).Unlocked["score-king"]);
    }

    [Fact]
    public void ATitle_StaysWithItsHolderOnATie_AndBelowTheThresholdNobodyHasIt()
    {
        var first = Account("ana");
        var second = Account("bia");

        Assert.DoesNotContain("score-king", Score(first, 1999));
        Assert.Empty(_stats.HoldersOf("score-king"));

        Score(first, 2500);
        Score(second, 2500);

        Assert.Equal(new[] { first }, _stats.HoldersOf("score-king"));
    }

    [Fact]
    public void ATitleNobodyHolds_IsNotGivenToAnAccountWhileAnotherPersonHasMore()
    {
        // The record was set before the title existed: its owner takes the title with their next life, nobody below does.
        var record = Account("ana");
        var plain = new AchievementService(_accounts, _stats, _time, [Definitions[0]]);
        plain.Report(record, Guid.NewGuid(), null, new Dictionary<string, long> { [StatKeys.BestScore] = 9000 });
        var other = Account("bia");

        Assert.DoesNotContain("score-king", Score(other, 3000));
        Assert.Empty(_stats.HoldersOf("score-king"));

        Assert.Contains("score-king", Score(record, 100));
        Assert.Equal(new[] { record }, _stats.HoldersOf("score-king"));
    }

    [Fact]
    public void ABot_NeverHoldsAUnique_AndItsRecordKeepsNoPersonFromATitle()
    {
        var bot = Account("luca_07", isBot: true);
        var person = Account("ana");

        var ofBot = Score(bot, 50000);
        var ofPerson = Score(person, 10000);

        Assert.DoesNotContain("pioneer", ofBot);
        Assert.DoesNotContain("score-king", ofBot);
        Assert.Equal(new[] { person }, _stats.HoldersOf("pioneer"));
        Assert.Equal(new[] { person }, _stats.HoldersOf("score-king"));
    }

    [Fact]
    public void AReportSentTwice_GivesNoUniqueTheSecondTime()
    {
        var person = Account("ana");
        var id = Guid.NewGuid();
        var best = new Dictionary<string, long> { [StatKeys.BestScore] = 10000 };

        var first = _achievements.Report(person, id, null, best).Value!.Ids;
        var again = _achievements.Report(person, id, null, best).Value!.Ids;

        Assert.Contains("pioneer", first);
        Assert.Empty(again);
    }

    [Fact]
    public void Store_GrantsOnce_RevokesOnce_AndListsTheHolders()
    {
        var person = Account("ana");
        var unique = Definitions[4];

        Assert.True(_stats.Grant(person, unique, _time.GetUtcNow()));
        Assert.False(_stats.Grant(person, unique, _time.GetUtcNow()));
        Assert.Equal(new[] { person }, _stats.HoldersOf(unique.Id));
        Assert.True(_stats.Revoke(person, unique.Id));
        Assert.False(_stats.Revoke(person, unique.Id));
        Assert.Empty(_stats.HoldersOf(unique.Id));
    }
}
