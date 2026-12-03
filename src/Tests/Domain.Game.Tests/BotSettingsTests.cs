using System.Text.Json;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

/// <summary>
/// The bots and their brain as settings groups of the one engine (docs/research/CONFIG_ENGINE.md, phase 5, section 4): <c>bots</c> (what was the game
/// server's <c>BotConfiguration</c>) and <c>botBrain</c> (the constants of the brain, Advanced), both owner only, both read live; the defaults are the
/// numbers of the code before them.
/// </summary>
public sealed class BotSettingsTests
{
    private static readonly GameplayConfig Config = new();

    private static IReadOnlyList<SettingDescriptor> Of(string group)
        => GameSettings.Schema.Where(setting => setting.Key.StartsWith(group + ".", StringComparison.Ordinal)).ToArray();

    private static IReadOnlyList<SettingError> Check(params (string Key, object? Value)[] changes)
        => GameSettings.Check(Config, changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    private static GameplayConfig Apply(params (string Key, object? Value)[] changes)
        => GameSettings.Apply(Config, changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    [Fact]
    public void Bots_Defaults_AreTheOldBotConfiguration()
    {
        Assert.Equal(new Dictionary<string, object>
        {
            ["bots.enabled"] = true, ["bots.targetSnakes"] = 8L, ["bots.maxBotsPerRoom"] = 8L, ["bots.inPrivateRooms"] = false,
            ["bots.spawnIntervalSeconds"] = 4.0, ["bots.fillAtOnce"] = true, ["bots.maxStartScore"] = 40L, ["bots.lingerSeconds"] = 60.0,
            ["bots.minScoreToShoot"] = 6L, ["bots.shotChance"] = 0.1, ["bots.headShotEagerness"] = 3.0, ["bots.minScoreToBoost"] = 15L,
            ["bots.reactionSpread"] = 0.3, ["bots.maxAimErrorDegrees"] = 8.0, ["bots.steeringNoiseDegrees"] = 4.0, ["bots.slipChance"] = 0.06,
            ["bots.goalSeconds"] = 6.0, ["bots.minScoreForObjectives"] = 25L, ["bots.objectiveShotChance"] = 0.6,
        }, GameSettings.Defaults.Where(pair => pair.Key.StartsWith("bots.", StringComparison.Ordinal)).ToDictionary());
    }

    [Fact]
    public void BotBrain_Defaults_AreTheConstantsOfTheOldBrain()
    {
        Assert.Equal(new Dictionary<string, object>
        {
            // BotSkill.From and BotDifficulties
            ["botBrain.lookaheadLeast"] = 140.0, ["botBrain.lookaheadMore"] = 160.0, ["botBrain.senseLeast"] = 350.0, ["botBrain.senseMore"] = 450.0,
            ["botBrain.reactionLeastMilliseconds"] = 110.0, ["botBrain.reactionMoreMilliseconds"] = 240.0, ["botBrain.lowBandTop"] = 0.35,
            ["botBrain.highBandBottom"] = 0.65, ["botBrain.easyAggressionTop"] = 0.3, ["botBrain.hardAggressionBottom"] = 0.6,
            // BotRunner
            ["botBrain.sightRadius"] = 460.0, ["botBrain.headWaySteps"] = 3L, ["botBrain.headWayStepHeads"] = 2.0, ["botBrain.shotWaySteps"] = 6L,
            ["botBrain.shotWayStepHeads"] = 3.0,
            // BotAim
            ["botBrain.sharpestAimShare"] = 0.15, ["botBrain.clumsiestLead"] = 0.4, ["botBrain.leadWobble"] = 0.2, ["botBrain.perceivedRangeShare"] = 0.25,
            // BotBrain
            ["botBrain.dangerWeight"] = 4.0, ["botBrain.dangerAtSight"] = 0.55, ["botBrain.widthMargin"] = 1.5, ["botBrain.turnCostPerRadian"] = 0.05,
            ["botBrain.sweepTurnDegrees"] = 60.0, ["botBrain.sweepReach"] = 110.0, ["botBrain.alarmShare"] = 0.6, ["botBrain.wanderTurnRadians"] = 0.3,
            ["botBrain.foodDistanceBias"] = 30.0, ["botBrain.richFoodValue"] = 5.0, ["botBrain.nibbleReach"] = 120.0, ["botBrain.pileReach"] = 200.0,
            ["botBrain.crowdReach"] = 250.0, ["botBrain.shotDistance"] = 420.0, ["botBrain.chaseAggression"] = 0.5, ["botBrain.aimConeDegrees"] = 30.0,
            ["botBrain.aimTolerance"] = 0.75, ["botBrain.huntFocus"] = 2.0, ["botBrain.killShare"] = 0.6, ["botBrain.shotWidth"] = 15.0,
            ["botBrain.steadiestSlipShare"] = 0.15, ["botBrain.overshootLeastDegrees"] = 15.0, ["botBrain.overshootMostDegrees"] = 40.0,
            ["botBrain.lateLeastShare"] = 0.5, ["botBrain.lateMostShare"] = 1.2, ["botBrain.hurtMass"] = 3L, ["botBrain.healAfterHurtSeconds"] = 3.0,
            ["botBrain.healAnyway"] = 0.03, ["botBrain.vacuumFoods"] = 4L, ["botBrain.shieldWarningSeconds"] = 0.5, ["botBrain.standoffMost"] = 320.0,
            ["botBrain.standoffShare"] = 0.8, ["botBrain.tooCloseShare"] = 0.55, ["botBrain.circleTurnDegrees"] = 126.0, ["botBrain.breakOffLeast"] = 160.0,
            ["botBrain.breakOffMore"] = 140.0, ["botBrain.breakOffTurnDegrees"] = 108.0, ["botBrain.escapeBoostReach"] = 300.0, ["botBrain.prizeRush"] = 500.0,
            ["botBrain.contestMargin"] = 1.2, ["botBrain.shelterReach"] = 400.0, ["botBrain.strikeSpare"] = 0.3,
            // BotGoals
            ["botBrain.escapeHoldSeconds"] = 0.3, ["botBrain.patchSide"] = 160.0, ["botBrain.pileDistanceScale"] = 400.0, ["botBrain.leastPrey"] = 10L,
            ["botBrain.reconsiderChance"] = 0.06, ["botBrain.stickiness"] = 2.0, ["botBrain.wanderWeight"] = 0.15, ["botBrain.fleeReach"] = 260.0,
            ["botBrain.comingConeDegrees"] = 45.0, ["botBrain.shootingConeDegrees"] = 25.0, ["botBrain.hurtForSeconds"] = 1.5, ["botBrain.zoneEdgeShare"] = 0.85,
            ["botBrain.zoneDepth"] = 0.75, ["botBrain.approachLeast"] = 150.0, ["botBrain.approachMost"] = 500.0, ["botBrain.approachSlack"] = 200.0,
            ["botBrain.zoneSpread"] = 0.4, ["botBrain.zoneSpare"] = 2.0, ["botBrain.pileCrowdReach"] = 250.0, ["botBrain.fleeLeastSeconds"] = 1.5,
            ["botBrain.fleeMostSeconds"] = 3.0, ["botBrain.fleeTimidFactor"] = 1.5, ["botBrain.fleeBiasRadians"] = 0.6, ["botBrain.threatOutsizeLeast"] = 1.2,
            ["botBrain.threatOutsizeMore"] = 1.3, ["botBrain.threatMassMargin"] = 10.0, ["botBrain.shooterLeastShare"] = 0.8, ["botBrain.huntKeepShare"] = 1.5,
            ["botBrain.prizeMovedReach"] = 60.0, ["botBrain.goalLeastShare"] = 0.6, ["botBrain.goalMostShare"] = 1.4, ["botBrain.feedBase"] = 0.4,
            ["botBrain.feedLeastWeight"] = 0.3, ["botBrain.feedMostWeight"] = 1.5, ["botBrain.feedMassPerWeight"] = 6.0, ["botBrain.huntWeight"] = 1.5,
            ["botBrain.huntSecondsFactor"] = 1.5, ["botBrain.prizeBase"] = 0.3, ["botBrain.prizeWeight"] = 1.4, ["botBrain.prizeNearScale"] = 1500.0,
            ["botBrain.prizeSecondsFactor"] = 4.0, ["botBrain.vaultBase"] = 0.3, ["botBrain.vaultWeight"] = 1.2, ["botBrain.vaultNearScale"] = 2000.0,
            ["botBrain.vaultSecondsFactor"] = 6.0, ["botBrain.turretLeastBoldness"] = 0.4, ["botBrain.turretNearScale"] = 1500.0,
            ["botBrain.turretSecondsFactor"] = 4.0, ["botBrain.preyOutsizeLeast"] = 1.2, ["botBrain.preyOutsizeMore"] = 0.6, ["botBrain.preyNearScale"] = 500.0,
            // SkillTree.AutoSpend
            ["botBrain.likedBranchWeight"] = 3L,
        }, GameSettings.Defaults.Where(pair => pair.Key.StartsWith("botBrain.", StringComparison.Ordinal)).ToDictionary());
    }

    [Theory]
    [InlineData("bots", false)]
    [InlineData("botBrain", true)]
    public void EverySetting_IsOwnerOnly_InTheBotsCategory_Described_AndRanged(string group, bool advanced)
    {
        var settings = Of(group);

        Assert.NotEmpty(settings);
        Assert.All(settings, setting =>
        {
            Assert.True(setting.OwnerOnly, setting.Key);
            Assert.Equal(SettingCategories.Bots, setting.Category);
            Assert.Equal(advanced, setting.Advanced);
            Assert.False(string.IsNullOrWhiteSpace(setting.Label), setting.Key);
            Assert.False(string.IsNullOrWhiteSpace(setting.Description), setting.Key);
            if (setting.Type is SettingTypes.Integer or SettingTypes.Number)
            {
                Assert.NotNull(setting.Min);
                Assert.NotNull(setting.Max);
            }
        });
    }

    [Fact]
    public void ThePersonalityOfABot_AppliesFromTheNextBotBorn_TheRestLive()
    {
        var nextLife = new[] { "lookaheadLeast", "lookaheadMore", "senseLeast", "senseMore", "reactionLeastMilliseconds", "reactionMoreMilliseconds",
            "lowBandTop", "highBandBottom", "easyAggressionTop", "hardAggressionBottom" }.Select(name => "botBrain." + name).ToHashSet();

        Assert.All(Of("botBrain").Concat(Of("bots")),
            setting => Assert.Equal(nextLife.Contains(setting.Key) ? SettingApplies.NextLife : SettingApplies.Live, setting.Applies));
    }

    [Fact]
    public void NoSetting_NamesABotOrAPlayer()
    {
        var texts = Of("bots").Concat(Of("botBrain")).SelectMany(setting => new[] { setting.Key, setting.Label, setting.Description }).ToArray();
        var names = BotNames.Pool(400);

        Assert.DoesNotContain(texts, text => text.Contains("bot:", StringComparison.OrdinalIgnoreCase));
        Assert.All(texts, text => Assert.DoesNotContain(text.Split([' ', ',', '.', ':', ';', '(', ')'], StringSplitOptions.RemoveEmptyEntries),
            word => names.Contains(word, StringComparer.Ordinal)));
        Assert.DoesNotContain(GameSettings.Schema, setting => setting.Key.EndsWith(".names", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TheNamesOfCode_AreNeverWrittenWithTheConfig()
    {
        var config = Config with { Bots = new BotOptions { Names = ["Fang"] } };

        var json = JsonSerializer.Serialize(config, GameplayConfig.Json);

        Assert.DoesNotContain("Fang", json, StringComparison.Ordinal);
        Assert.Contains("\"bots\"", json, StringComparison.Ordinal);
        Assert.Contains("\"botBrain\"", json, StringComparison.Ordinal);
        Assert.Empty(JsonSerializer.Deserialize<GameplayConfig>(json, GameplayConfig.Json)!.Bots.Names);
    }

    [Fact]
    public void AConfigWrittenBeforeThem_ReadsWithTheDefaults()
    {
        var read = JsonSerializer.Deserialize<GameplayConfig>("{}", GameplayConfig.Json)!;

        Assert.Equal(new BotOptions(), read.Bots);
        Assert.Equal(new BotBrainOptions(), read.BotBrain);
    }

    [Fact]
    public void Change_InRange_IsMade_OnTheGroupsRecords()
    {
        var changed = Apply(("bots.targetSnakes", 12), ("bots.enabled", false), ("botBrain.sightRadius", 600), ("botBrain.likedBranchWeight", 5));

        Assert.Equal(12, changed.Bots.TargetSnakes);
        Assert.False(changed.Bots.Enabled);
        Assert.Equal(600, changed.BotBrain.SightRadius);
        Assert.Equal(5, changed.BotBrain.LikedBranchWeight);
    }

    [Theory]
    [InlineData("bots.reactionSpread", 0.95)]
    [InlineData("bots.maxAimErrorDegrees", 46)]
    [InlineData("bots.slipChance", 1.1)]
    [InlineData("bots.goalSeconds", 0.5)]
    [InlineData("botBrain.sightRadius", 50)]
    [InlineData("botBrain.patchSide", 10)]
    [InlineData("botBrain.highBandBottom", 0.2)]
    [InlineData("botBrain.fleeMostSeconds", 1)]
    [InlineData("botBrain.goalMostShare", 0.5)]
    public void Change_ABotCouldNotPlayWith_IsRefused_OnItsKey(string key, double value)
        => Assert.Equal(key, Assert.Single(Check((key, value))).Key);

    [Fact]
    public void WholeConfig_WithABotGroupOutOfRange_DoesNotHoldUp()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => (Config with { Bots = new BotOptions { SlipChance = 2 } }).EnsureValid());
        Assert.Throws<ArgumentOutOfRangeException>(() => (Config with { BotBrain = new BotBrainOptions { LowBandTop = 0.9 } }).EnsureValid());
    }

    [Fact]
    public void ThePersonality_ByDefault_IsTheOldFormula()
    {
        foreach (var roll in new[] { 0, 0.1, 0.25, 0.5, 0.75, 0.999 })
        {
            var skill = BotSkill.From(roll, roll, roll);
            Assert.Equal(140 + 160 * roll, skill.Lookahead);
            Assert.Equal(350 + 450 * roll, skill.SenseRadius);
            Assert.Equal(110 + 240 * roll, skill.ReactionMilliseconds);
            // The old bands: low [0, 0.35), high [0.65, 1), easy boldness [0, 0.3), hard [0.6, 1).
            var (low, high) = (Band(0, 0.35, roll), Band(0.65, 1, roll));
            var easy = BotDifficulties.SkillFor(BotDifficulty.Easy, roll, roll, roll, roll, 0.5, roll);
            Assert.Equal(BotSkill.From(low, Band(0, 0.3, roll), high, low, 0.5, low), easy);
            var hard = BotDifficulties.SkillFor(BotDifficulty.Hard, roll, roll, roll, roll, 0.5, roll);
            Assert.Equal(BotSkill.From(high, Band(0.6, 1, roll), low, high, 0.5, high), hard);
        }
    }

    /// <summary>What the old code drew in a band.</summary>
    private static double Band(double from, double to, double roll) => from + (to - from) * roll;

    [Fact]
    public void ThePersonality_FollowsTheBrainSettings()
    {
        var brain = new BotBrainOptions { LookaheadLeast = 100, LookaheadMore = 0, LowBandTop = 0.1 };

        Assert.Equal(100, BotSkill.From(0.9, 0.5, 0.5, brain: brain).Lookahead);
        Assert.Equal(0.1 * 0.5, BotDifficulties.SkillFor(BotDifficulty.Easy, 0.5, 0.5, 0.5, aim: 0.5, brain: brain).Aim, 9);
    }

    [Fact]
    public void TheBrain_ReadsItsSettingsLive_FromItsNextThought()
    {
        var bots = new LiveSettings<BotOptions>(new BotOptions());
        var brainSettings = new LiveSettings<BotBrainOptions>(new BotBrainOptions());
        var brain = new BotBrain(bots, brainSettings);
        var now = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
        var view = new BotView(new Point(500, 500), 0, 100, 10, 4000, 4000, [], [], []) { Now = now };
        var memory = BotMemory.Fresh(0) with { LastScore = 103 };
        var skill = BotSkill.From(0.5, 0.5, 0.5);

        var dice = new BotDice(7);
        Assert.Equal(now, brain.Think(view, skill, memory, ref dice).Memory.HurtAt);

        // Losing 3 mass between two thoughts is a hit by default; with more needed, it is not.
        brainSettings.Reconfigure(new BotBrainOptions { HurtMass = 5 });
        dice = new BotDice(7);
        Assert.Equal(default, brain.Think(view, skill, memory, ref dice).Memory.HurtAt);
    }

    [Fact]
    public void SkillPoints_OfABot_GoMoreOftenToTheLikedBranch_ByTheBrainSettings()
    {
        var tree = SkillTree.Default;

        Assert.Equal(tree.AutoSpend(20, 11), tree.AutoSpend(20, 11, new BotBrainOptions()));
        var plans = Enumerable.Range(0, 30).Count(seed => !tree.AutoSpend(20, seed).SequenceEqual(tree.AutoSpend(20, seed, new BotBrainOptions { LikedBranchWeight = 50 })));
        Assert.True(plans > 0);
    }
}
