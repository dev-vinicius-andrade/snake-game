using Domain.Game.Rules;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

/// <summary>
/// The perk side numbers, the fixed parts of the world events and the skill tree as settings (docs/research/CONFIG_ENGINE.md, phase 4): in the
/// schema, the numbers the game always had by default, and a change counts from the next call.
/// </summary>
public sealed class TuningSettingsTests
{
    private static GameplayConfig Apply(params (string Key, object Value)[] changes)
        => GameSettings.Apply(new GameplayConfig(), changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    private static IReadOnlyList<SettingError> Check(params (string Key, object Value)[] changes)
        => GameSettings.Check(new GameplayConfig(), changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    [Theory]
    [InlineData("perkTuning.", SettingCategories.Perks)]
    [InlineData("worldEventTuning.", SettingCategories.WorldEvents)]
    [InlineData("skillTree.", SettingCategories.Progression)]
    public void Schema_ListsTheGroup_InItsCategory(string prefix, string category)
    {
        var settings = GameSettings.Schema.Where(setting => setting.Key.StartsWith(prefix, StringComparison.Ordinal)).ToArray();

        Assert.NotEmpty(settings);
        Assert.All(settings, setting => Assert.Equal(category, setting.Category));
        Assert.Contains(category, GameSettings.Categories);
    }

    [Fact]
    public void Defaults_AreThePerkSideNumbersTheGameAlwaysHad()
    {
        var defaults = GameSettings.Defaults;

        Assert.Equal(6.0, defaults["perkTuning.magnetPullPerTick"]);
        Assert.Equal(120.0, defaults["perkTuning.shieldTriggerDistance"]);
        Assert.Equal(3L, defaults["perkTuning.vacuumTriggerFoods"]);
        Assert.Equal(0.2, defaults["perkTuning.minReloadFactor"]);
        Assert.Equal(0.2, defaults["perkTuning.minDamageFactor"]);
        Assert.Equal(0.1, defaults["perkTuning.minSpreadFactor"]);
        Assert.Equal(0.95, defaults["perkTuning.maxScaledRatio"]);
        Assert.Equal(5L, defaults["perkTuning.maxExtraLives"]);
    }

    [Fact]
    public void Defaults_AreTheFixedPartsOfTheEventsTheGameAlwaysHad()
    {
        var defaults = GameSettings.Defaults;

        Assert.Equal(40L, defaults["worldEventTuning.maxStrikesPerStorm"]);
        Assert.Equal(40L, defaults["worldEventTuning.maxActiveStrikes"]);
        Assert.Equal(40L, defaults["worldEventTuning.maxActiveMines"]);
        Assert.Equal(3.0, defaults["worldEventTuning.turretWarmUpSeconds"]);
        Assert.Equal(0.6, defaults["worldEventTuning.strikeAimSpread"]);
        var presets = new Dictionary<string, (double Calm, double Wild)>
        {
            ["strikes"] = (0.5, 1.6), ["wait"] = (2, 0.5), ["strikeRadius"] = (0.8, 1.2), ["telegraph"] = (1.3, 0.8), ["aimedShare"] = (0.5, 1.5),
            ["hitPoints"] = (0.6, 1.5), ["turretFireInterval"] = (1.5, 0.7), ["turretArms"] = (0.7, 1.5), ["turretShotSpeed"] = (0.8, 1.3),
            ["vaultPot"] = (1, 1.5), ["zoneShrink"] = (1.5, 0.7), ["zoneDamage"] = (0.5, 2), ["zoneFinalRadius"] = (1.3, 0.8),
        };
        foreach (var (name, (calm, wild)) in presets)
        {
            var suffix = char.ToUpperInvariant(name[0]) + name[1..];
            Assert.Equal(calm, defaults[$"worldEventTuning.calm{suffix}"]);
            Assert.Equal(wild, defaults[$"worldEventTuning.wild{suffix}"]);
        }
    }

    [Fact]
    public void Defaults_GiveTheSkillTreeTheGameAlwaysHad()
    {
        SkillDefinition[] before =
        [
            new("aim", "shooting", SkillEffect.Precision, 0.04, 5),
            new("reload", "shooting", SkillEffect.FasterReload, 0.02, 5, "aim", 2),
            new("range", "shooting", SkillEffect.ShotRange, 0.03, 5, "aim", 2),
            new("armor", "body", SkillEffect.Armor, 0.02, 5),
            new("regeneration", "body", SkillEffect.Regeneration, 0.2, 5, "armor", 2),
            new("resistance", "body", SkillEffect.EventResistance, 0.04, 5, "armor", 2),
            new("magnet", "harvest", SkillEffect.Magnet, 6, 5),
            new("boost", "harvest", SkillEffect.EfficientBoost, 0.03, 5, "magnet", 2),
            new("plunder", "harvest", SkillEffect.Plunder, 0.01, 5, "magnet", 2),
        ];

        Assert.Equal(before, SkillTreeSettings.Defaults.Skills());
        Assert.Equal(before, SkillTreeOptions.BuiltIn);
        Assert.Equal(before, SkillTree.Default.Skills);
        Assert.Equal(1, SkillTree.Default.PointsPerLevel);
        Assert.Equal(0.95, new SkillTreeOptions().MostEventResistance);
        Assert.Equal(1L, GameSettings.Defaults["skillTree.pointsPerLevel"]);
    }

    [Fact]
    public void PerkFloors_ChangedInTheConfig_CountOnTheNextCall()
    {
        var perks = new PerkRules(new PerkOptions { Perks = [new() { Id = "r", Name = "R", FoodsRequired = 1, Effect = PerkEffect.FasterReload, Amount = 0.9 }] });
        Assert.Equal(0.2, perks.EffectsFor(1).ReloadFactor, 9);
        var config = Apply(("perkTuning.minReloadFactor", 0.5));

        perks.Reconfigure(perks.Options, config.PerkTuning);

        Assert.Equal(0.5, perks.EffectsFor(1).ReloadFactor, 9);
        Assert.Equal(0.5, perks.Tuning.MinReloadFactor);
    }

    [Fact]
    public void PerkFloors_AreWhatSkillsAndPowerUpsStopAtToo()
    {
        var floors = new PerkTuningOptions { MinDamageFactor = 0.9 };
        var now = DateTimeOffset.UnixEpoch;

        var skills = SkillTree.Default.Apply(PerkEffects.None, new Dictionary<string, int> { ["armor"] = 5 }, 1, floors);
        var powerUps = PowerUpRules.Apply(PerkEffects.None, [new ActivePowerUp(nameof(PerkEffect.Armor), 0.5, now.AddSeconds(5))], now, floors);

        Assert.Equal(0.9, skills.DamageFactor, 9);
        Assert.Equal(0.9, powerUps.DamageFactor, 9);
        Assert.Equal(0.9, SkillTree.Default.Apply(PerkEffects.None, new Dictionary<string, int> { ["armor"] = 5 }, 1).DamageFactor, 9);
    }

    [Fact]
    public void MaxExtraLives_LoweredUnderWhatAPerkGives_IsRefusedOnItsKey()
    {
        var errors = Check(("perkTuning.maxExtraLives", 0));
        Assert.Contains(errors, error => error.Key == "perkTuning.maxExtraLives");

        var perks = new GameplayConfig
        {
            Perks = new PerkOptions { Perks = [new() { Id = "l", Name = "L", FoodsRequired = 1, Effect = PerkEffect.ExtraLife, Amount = 3 }] }
        };
        var refused = GameSettings.Check(perks, [new SettingChange("perkTuning.maxExtraLives", 2)]);

        Assert.Equal("perkTuning.maxExtraLives", Assert.Single(refused).Key);
        Assert.Empty(GameSettings.Check(perks, [new SettingChange("perkTuning.maxExtraLives", 3)]));
    }

    [Fact]
    public void StrikeCap_LoweredUnderWhatAStormAsksFor_IsRefused_AndRaisedIsAccepted()
    {
        var refused = Check(("worldEventTuning.maxStrikesPerStorm", 5));

        Assert.Contains(refused, error => error.Key == "worldEventTuning.maxStrikesPerStorm" && error.Message.Contains("strikes", StringComparison.Ordinal));
        var config = Apply(("worldEventTuning.maxStrikesPerStorm", 60));
        Assert.Equal(60, config.WorldEventTuning.MaxStrikesPerStorm);
        config.EnsureValid();
    }

    [Fact]
    public void TurretWarmUp_ChangedInTheConfig_IsTheWaitBeforeTheNextTurretsFirstVolley()
    {
        var start = DateTimeOffset.UnixEpoch;
        var options = new WorldEventOptions { Enabled = true, Turret = new TurretOptions { Enabled = true, MinIntervalSeconds = 10, MaxIntervalSeconds = 10 } };
        var rules = new WorldEventRules(options, () => 0);
        var config = Apply(("worldEventTuning.turretWarmUpSeconds", 7.5));

        rules.Reconfigure(options, config.WorldEventTuning);
        var spawned = rules.TurretStep(TurretState.None with { NextSpawnAt = start }, start, 1000, 1000, players: 1);

        Assert.Equal(TurretAction.Spawn, spawned.Action);
        Assert.Equal(start.AddSeconds(7.5), spawned.State.NextFireAt);
    }

    [Fact]
    public void WildFactors_ChangedInTheConfig_ScaleARoomsEventsOnTheNextLook()
    {
        var options = new WorldEventOptions { Lightning = new LightningOptions { MinStrikes = 4, MaxStrikes = 10 } };
        var wild = new RoomGameplay { Lightning = FeaturePreset.Wild };
        Assert.Equal(16, WorldEventPresets.Apply(options, wild).Lightning.MaxStrikes);
        var config = Apply(("worldEventTuning.wildStrikes", 3.0));

        var rules = new WorldEventRules(options);
        rules.Reconfigure(options, config.WorldEventTuning);

        Assert.Equal(30, WorldEventPresets.Apply(options, wild, config.WorldEventTuning).Lightning.MaxStrikes);
        Assert.Equal(12, WorldEventPresets.Apply(options, wild, config.WorldEventTuning).Lightning.MinStrikes);
    }

    [Fact]
    public void SkillNumbers_ChangedInTheConfig_AreTheTreeOfThatConfig()
    {
        var config = Apply(("skillTree.aimPerRank", 0.05), ("skillTree.pointsPerLevel", 2), ("skillTree.ranksNeeded", 1));

        var tree = SkillTree.Of(config.SkillTree);

        Assert.Equal(0.25, SkillTree.AmountAt(tree.Find("aim")!, 5), 9);
        Assert.Equal(4, tree.PointsAt(3));
        Assert.Equal(1, tree.Find("reload")!.RequiresRank);
        Assert.Same(tree, SkillTree.Of(config.SkillTree));
        Assert.Equal(0.04, SkillTree.AmountAt(SkillTree.Default.Find("aim")!, 1), 9);
    }

    [Fact]
    public void SkillNumbers_OverTheCeilingAtTheirCap_AreRefusedOnThePerRankKey()
    {
        var errors = Check(("skillTree.aimPerRank", 0.06));

        Assert.Equal("skillTree.aimPerRank", Assert.Single(errors).Key);
        Assert.Empty(Check(("skillTree.aimPerRank", 0.06), ("skillTree.aimRanks", 4)));
    }

    [Fact]
    public void RanksNeeded_AboveTheRanksOfABranchesFirstSkill_IsRefused()
    {
        Assert.Contains(Check(("skillTree.ranksNeeded", 6)), error => error.Key == "skillTree.ranksNeeded");
        Assert.Contains(Check(("skillTree.magnetRanks", 1)), error => error.Key == "skillTree.ranksNeeded");
    }

    [Fact]
    public void AConfigWrittenBeforeTheGroups_ReadsWithTheDefaults()
    {
        var config = System.Text.Json.JsonSerializer.Deserialize<GameplayConfig>("{}", GameplayConfig.Json)!;

        Assert.Equal(new PerkTuningOptions(), config.PerkTuning);
        Assert.Equal(new WorldEventTuningOptions(), config.WorldEventTuning);
        Assert.Equal(new SkillTreeSettings(), config.SkillTree);
    }

    [Fact]
    public void OutOfRangeNumbersReadFromAConfig_AreRefusedByEnsureValid()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PerkTuningOptions { MagnetPullPerTick = 0 }.EnsureValid());
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorldEventTuningOptions { CalmWait = double.NaN }.EnsureValid());
        Assert.Throws<ArgumentOutOfRangeException>(() => new GameplayConfig { SkillTree = new SkillTreeSettings { PointsPerLevel = 0 } }.EnsureValid());
    }
}
