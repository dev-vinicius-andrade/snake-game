using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

/// <summary>The skill tree (docs/PROGRESSION.md, rounds 2 and 3): points per level, what an allocation may hold, and what ranks add to a snake.</summary>
public sealed class SkillTreeTests
{
    private static readonly SkillTree Tree = SkillTree.Default;

    private static Dictionary<string, int> Ranks(params (string Id, int Rank)[] ranks) => ranks.ToDictionary(rank => rank.Id, rank => rank.Rank);

    // Points

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(10, 9)]
    [InlineData(30, 29)]
    public void PointsAt_GivesOnePointForEachLevelPastTheFirst(int level, int points)
        => Assert.Equal(points, Tree.PointsAt(level));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void PointsAt_ALevelBelowTheFirst_IsNone(int level)
        => Assert.Equal(0, Tree.PointsAt(level));

    [Fact]
    public void AMaxedAccount_CannotTakeEverySkillToItsCap_SoItMustChoose()
        => Assert.True(Tree.Skills.Sum(skill => skill.MaxRanks) > Tree.PointsAt(30));

    // Validation

    [Fact]
    public void Validate_NoRanks_IsValidAtAnyLevel()
        => Assert.Null(Tree.Validate(Ranks(), 1));

    [Fact]
    public void Validate_RanksWithinThePointsAndCaps_IsValid()
        => Assert.Null(Tree.Validate(Ranks(("aim", 2), ("range", 1)), 4));

    [Fact]
    public void Validate_AnUnknownSkill_IsRefused()
        => Assert.Equal(SkillErrors.UnknownSkill, Tree.Validate(Ranks(("flight", 1)), 30));

    [Fact]
    public void Validate_ARankOverTheCap_IsRefused()
        => Assert.Equal(SkillErrors.RankOverCap, Tree.Validate(Ranks(("aim", 6)), 30));

    [Fact]
    public void Validate_ANegativeRank_IsRefused()
        => Assert.Equal(SkillErrors.RankOverCap, Tree.Validate(Ranks(("aim", -1)), 30));

    [Fact]
    public void Validate_MorePointsThanTheLevelGives_IsRefused()
        => Assert.Equal(SkillErrors.NotEnoughPoints, Tree.Validate(Ranks(("aim", 3)), 3));

    [Fact]
    public void Validate_ASkillWithoutItsPrerequisite_IsRefused()
        => Assert.Equal(SkillErrors.PrerequisiteMissing, Tree.Validate(Ranks(("aim", 1), ("range", 1)), 30));

    [Fact]
    public void Validate_AZeroRank_CountsAsNone()
        => Assert.Null(Tree.Validate(Ranks(("range", 0)), 1));

    // Spending

    [Fact]
    public void Spend_AddsOneRank()
    {
        var spent = Tree.Spend(Ranks(("aim", 1)), "aim", 3);

        Assert.Null(spent.Error);
        Assert.Equal(2, spent.Ranks["aim"]);
    }

    [Fact]
    public void Spend_WithoutAFreePoint_IsRefused()
        => Assert.Equal(SkillErrors.NotEnoughPoints, Tree.Spend(Ranks(("aim", 2)), "magnet", 3).Error);

    [Fact]
    public void Spend_AtTheCap_IsRefused()
        => Assert.Equal(SkillErrors.RankOverCap, Tree.Spend(Ranks(("aim", 5)), "aim", 30).Error);

    [Fact]
    public void Spend_OnAnUnknownSkill_IsRefused()
        => Assert.Equal(SkillErrors.UnknownSkill, Tree.Spend(Ranks(), "flight", 30).Error);

    [Fact]
    public void Spend_BeforeThePrerequisite_IsRefused()
        => Assert.Equal(SkillErrors.PrerequisiteMissing, Tree.Spend(Ranks(("aim", 1)), "range", 30).Error);

    [Fact]
    public void Spend_LeavesTheRanksItWasGivenAsTheyWere()
    {
        var before = Ranks(("aim", 1));

        Tree.Spend(before, "aim", 30);

        Assert.Equal(1, before["aim"]);
    }

    // What counts in a game

    [Fact]
    public void Counted_DropsWhatTheTreeDoesNotHave_ClampsToTheCap_AndDropsWhatMissesItsPrerequisite()
    {
        var counted = Tree.Counted(Ranks(("flight", 3), ("aim", 9), ("magnet", 1), ("boost", 2)));

        Assert.Equal(Ranks(("aim", 5), ("magnet", 1)), counted);
    }

    // Effects

    [Fact]
    public void Apply_WithACapOfZero_ChangesNothing()
    {
        var effects = Tree.Apply(PerkEffects.None, Ranks(("aim", 5), ("range", 5), ("armor", 5)), 0);

        Assert.Equal(PerkEffects.None, effects);
    }

    [Fact]
    public void Apply_WithoutRanks_ChangesNothing()
        => Assert.Equal(PerkEffects.None, Tree.Apply(PerkEffects.None, null, 1));

    [Fact]
    public void Apply_AddsWhatEachSkillGivesAtItsRank()
    {
        var all = Tree.Skills.ToDictionary(skill => skill.Id, skill => skill.MaxRanks);

        var effects = Tree.Apply(PerkEffects.None, all, 1);

        Assert.Equal(0.80, effects.SpreadFactor, 6);
        Assert.Equal(0.90, effects.ReloadFactor, 6);
        Assert.Equal(1.15, effects.ShotRangeFactor, 6);
        Assert.Equal(0.90, effects.DamageFactor, 6);
        Assert.Equal(1.0, effects.RegenPerSecond, 6);
        Assert.Equal(0.20, effects.LightningResistance, 6);
        Assert.Equal(0.20, effects.MeteorResistance, 6);
        Assert.Equal(0.20, effects.MineResistance, 6);
        Assert.Equal(0.20, effects.ZoneResistance, 6);
        Assert.Equal(30, effects.MagnetRadius, 6);
        Assert.Equal(1.15, effects.BoostLengthFactor, 6);
        Assert.Equal(0.05, effects.PlunderShare, 6);
    }

    [Fact]
    public void Apply_ScalesEverythingByTheCapOfTheRoom()
    {
        var effects = Tree.Apply(PerkEffects.None, Ranks(("aim", 5), ("range", 5), ("magnet", 5)), 0.5);

        Assert.Equal(0.90, effects.SpreadFactor, 6);
        Assert.Equal(1.075, effects.ShotRangeFactor, 6);
        Assert.Equal(15, effects.MagnetRadius, 6);
    }

    [Fact]
    public void Apply_ACapOverOne_CountsAsOne()
        => Assert.Equal(1.15, Tree.Apply(PerkEffects.None, Ranks(("aim", 2), ("range", 5)), 3).ShotRangeFactor, 6);

    [Fact]
    public void Apply_ComesOnTopOfThePerks_TheWayPerksOfTheSameEffectCombine()
    {
        var perks = PerkEffects.None with { DamageFactor = 0.5, MagnetRadius = 60, LightningResistance = 0.5 };

        var effects = Tree.Apply(perks, Ranks(("armor", 5), ("magnet", 5), ("resistance", 5)), 1);

        Assert.Equal(0.45, effects.DamageFactor, 6);
        Assert.Equal(90, effects.MagnetRadius, 6);
        Assert.Equal(0.6, effects.LightningResistance, 6);
    }

    [Fact]
    public void Apply_NeverGoesPastTheFloorsOfThePerks()
    {
        var perks = PerkEffects.None with { DamageFactor = 0.2, ReloadFactor = 0.2, SpreadFactor = 0.1 };

        var effects = Tree.Apply(perks, Ranks(("aim", 5), ("reload", 5), ("armor", 5)), 1);

        Assert.Equal(0.2, effects.DamageFactor, 6);
        Assert.Equal(0.2, effects.ReloadFactor, 6);
        Assert.Equal(0.1, effects.SpreadFactor, 6);
    }

    [Fact]
    public void Apply_IgnoresRanksTheTreeWouldNotCount()
    {
        var effects = Tree.Apply(PerkEffects.None, Ranks(("range", 5), ("flight", 3)), 1);

        Assert.Equal(1.0, effects.ShotRangeFactor, 6);
    }

    [Fact]
    public void AMaxedTree_IsSmall_NoShareOverAQuarter()
    {
        foreach (var skill in Tree.Skills.Where(skill => skill.Effect is not (SkillEffect.Magnet or SkillEffect.Regeneration)))
            Assert.True(skill.PerRank * skill.MaxRanks <= 0.25, skill.Id);
    }

    // Bots

    [Fact]
    public void AutoSpend_SpendsEveryPointTheLevelGives_InAValidAllocation()
    {
        for (var level = 1; level <= 30; level++)
        {
            var ranks = Tree.AutoSpend(level, seed: 1234 + level);

            Assert.Null(Tree.Validate(ranks, level));
            Assert.Equal(Tree.PointsAt(level), ranks.Values.Sum());
        }
    }

    [Fact]
    public void AutoSpend_IsAlwaysTheSameForTheSameSeed_AndDiffersBetweenSeeds()
    {
        Assert.Equal(Tree.AutoSpend(20, 7), Tree.AutoSpend(20, 7));
        var plans = Enumerable.Range(0, 20).Select(seed => SkillRanks.Format(Tree.AutoSpend(12, seed))).Distinct().Count();
        Assert.True(plans > 5);
    }

    // Options

    [Fact]
    public void Options_TheBuiltInTree_IsValid()
        => new SkillTreeOptions().EnsureValid();

    [Theory]
    [MemberData(nameof(BadOptions))]
    public void Options_ThatCouldNotBePlayed_AreRefused(SkillTreeOptions options)
        => Assert.ThrowsAny<ArgumentException>(options.EnsureValid);

    public static TheoryData<SkillTreeOptions> BadOptions()
    {
        var aim = new SkillDefinition("aim", "shooting", SkillEffect.Precision, 0.04, 5);
        return new TheoryData<SkillTreeOptions>
        {
            new SkillTreeOptions { PointsPerLevel = 0 },
            new SkillTreeOptions { Skills = [] },
            new SkillTreeOptions { Skills = [aim, aim] },
            new SkillTreeOptions { Skills = [aim with { Id = "Not An Id" }] },
            new SkillTreeOptions { Skills = [aim with { MaxRanks = 0 }] },
            new SkillTreeOptions { Skills = [aim with { MaxRanks = 11 }] },
            new SkillTreeOptions { Skills = [aim with { PerRank = 0 }] },
            new SkillTreeOptions { Skills = [aim with { PerRank = 0.1 }] },
            new SkillTreeOptions { Skills = [aim with { Effect = SkillEffect.Magnet, PerRank = 20 }] },
            new SkillTreeOptions { Skills = [aim with { Requires = "nothing", RequiresRank = 1 }] },
            new SkillTreeOptions { Skills = [aim, aim with { Id = "range", Requires = "aim", RequiresRank = 6 }] },
            new SkillTreeOptions { Skills = [aim with { Requires = "aim", RequiresRank = 1 }] },
            new SkillTreeOptions
            {
                Skills = [aim, aim with { Id = "b", Requires = "aim", RequiresRank = 1 }, aim with { Id = "c", Requires = "b", RequiresRank = 1 }]
            },
        };
    }
}

/// <summary>The ranks of a snake as they travel: <c>aim:2,range:1</c>.</summary>
public sealed class SkillRanksTests
{
    [Fact]
    public void Format_WritesTheRanksAboveZero_InTheOrderOfTheIds()
        => Assert.Equal("aim:2,range:1", SkillRanks.Format(new Dictionary<string, int> { ["range"] = 1, ["magnet"] = 0, ["aim"] = 2 }));

    [Fact]
    public void Format_NoRanks_IsNull()
        => Assert.Null(SkillRanks.Format(new Dictionary<string, int>()));

    [Fact]
    public void Parse_ReadsWhatFormatWrote()
        => Assert.Equal(new Dictionary<string, int> { ["aim"] = 2, ["range"] = 1 }, SkillRanks.Parse("aim:2,range:1"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("aim:x,:3,range:-1")]
    public void Parse_LeavesOutWhatIsNotARank(string? text)
        => Assert.Empty(SkillRanks.Parse(text));

    [Fact]
    public void Parse_TextThatIsTooLong_IsNone()
        => Assert.Empty(SkillRanks.Parse(string.Join(',', Enumerable.Range(0, 100).Select(index => $"skill{index}:1"))));
}

/// <summary>How much skills count in a room travels with its other choices, in its gameplay.</summary>
public sealed class RoomGameplaySkillsTests
{
    [Fact]
    public void ANewOne_CountsSkillsInFull_SoTheyCountInEveryRoom()
    {
        Assert.Equal(1, new RoomGameplay().Skills);
        Assert.True(new RoomGameplay().IsDefault);
        Assert.Equal(1, RoomGameplay.FromMap(null).Skills);
        Assert.Equal(1, RoomGameplay.FromMap(new Dictionary<string, string> { ["turret"] = "off" }).Skills);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0)]
    public void CountingSkillsLess_IsNoLongerTheDefault(double cap)
        => Assert.False(new RoomGameplay { Skills = cap }.IsDefault);

    [Theory]
    [InlineData(0.5, "0.5")]
    [InlineData(0, "0")]
    public void ToMap_WritesTheCap_WhenSkillsCountLessThanInFull(double cap, string text)
        => Assert.Equal(text, new RoomGameplay { Skills = cap }.ToMap()[RoomGameplay.SkillsKey]);

    [Fact]
    public void ToMap_LeavesItOut_WhenTheyCountInFull()
        => Assert.False(new RoomGameplay().ToMap().ContainsKey(RoomGameplay.SkillsKey));

    [Fact]
    public void ARoomThatSwitchedSkillsOff_StaysOffThroughTheWire()
        => Assert.Equal(0, RoomGameplay.FromMap(new RoomGameplay { Skills = 0 }.ToMap()).Skills);

    [Theory]
    [InlineData("1", 1)]
    [InlineData("0.5", 0.5)]
    [InlineData("0.25", 0.25)]
    [InlineData("7", 1)]
    [InlineData("-1", 0)]
    [InlineData("0", 0)]
    [InlineData("half", 1)]
    [InlineData("NaN", 1)]
    public void FromMap_ReadsACapFromZeroToOne(string text, double cap)
        => Assert.Equal(cap, RoomGameplay.FromMap(new Dictionary<string, string> { ["skills"] = text }).Skills);

    [Fact]
    public void TwoRooms_ThatCountSkillsDifferently_AreNotTheSame()
        => Assert.NotEqual(new RoomGameplay { Skills = 1 }, new RoomGameplay { Skills = 0.5 });

    [Fact]
    public void CapOf_ARoomWithoutGameplay_IsInFull()
        => Assert.Equal(1, SkillTree.CapOf(null));
}
