using System.Reflection;
using Domain.Game.Accounts;
using Domain.Game.Keeping;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Domain.Game.Tests;

/// <summary>The manager-side groups of the config engine, phase 4 (docs/research/CONFIG_ENGINE.md): progression, coins, kept lives, bot careers, cosmetic drops.</summary>
public sealed class ManagerSettingsGroupsTests
{
    private static readonly GameplayConfig Config = new();

    private static IReadOnlyList<SettingError> Check(params (string Key, object? Value)[] changes)
        => GameSettings.Check(Config, changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    private static GameplayConfig Apply(params (string Key, object? Value)[] changes)
        => GameSettings.Apply(Config, changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    [Theory]
    [InlineData(typeof(ProgressionOptions), "progression", SettingCategories.Progression)]
    [InlineData(typeof(CoinOptions), "coins", SettingCategories.Coins)]
    [InlineData(typeof(LifeKeepingOptions), "keptLives", SettingCategories.KeptLives)]
    [InlineData(typeof(BotCareerOptions), "botCareer", SettingCategories.Bots)]
    [InlineData(typeof(CosmeticDropOptions), "cosmeticDrops", SettingCategories.Coins)]
    public void Schema_ListsEveryPropertyOfTheGroup_InItsCategory(Type group, string prefix, string category)
    {
        var properties = group.GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(property => property.MetadataToken).ToArray();

        var settings = GameSettings.Schema.Where(setting => setting.Key.StartsWith(prefix + ".", StringComparison.Ordinal)).ToArray();

        Assert.Equal(properties.Select(property => $"{prefix}.{char.ToLowerInvariant(property.Name[0])}{property.Name[1..]}"), settings.Select(setting => setting.Key));
        Assert.All(settings, setting =>
        {
            Assert.Equal(category, setting.Category);
            Assert.False(string.IsNullOrWhiteSpace(setting.Description), setting.Key);
            Assert.Equal(SettingApplies.Live, setting.Applies);
            if (setting.Type is SettingTypes.Integer or SettingTypes.Number)
            {
                Assert.NotNull(setting.Min);
                Assert.NotNull(setting.Max);
            }
        });
    }

    [Fact]
    public void Schema_BotCareerIsOwnerOnly_AndNothingElseOfTheseGroups()
    {
        var keys = new[] { "progression.", "coins.", "keptLives.", "cosmeticDrops." };

        Assert.All(GameSettings.Schema.Where(setting => setting.Key.StartsWith("botCareer.", StringComparison.Ordinal)), setting => Assert.True(setting.OwnerOnly, setting.Key));
        Assert.All(GameSettings.Schema.Where(setting => keys.Any(prefix => setting.Key.StartsWith(prefix, StringComparison.Ordinal))),
            setting => Assert.False(setting.OwnerOnly, setting.Key));
    }

    [Fact]
    public void Defaults_AreTheNumbersTheGameHad()
    {
        var defaults = GameSettings.Defaults;

        Assert.Equal(new Dictionary<string, object>
        {
            ["progression.maxPerLife"] = 400L, ["progression.foodsPerXp"] = 2L, ["progression.perKill"] = 15L, ["progression.perFeat"] = 30L,
            ["progression.secondsPerXp"] = 12L, ["progression.perAchievement"] = 100L, ["progression.daily"] = 100L, ["progression.maxLevel"] = 30L,
            ["progression.xpPerLevelStep"] = 100L, ["progression.xpToReachFormula"] = "xpPerLevelStep * level * (level - 1) / 2",
            ["coins.maxPerLife"] = 60L, ["coins.scorePerCoin"] = 10L, ["coins.perKill"] = 2L, ["coins.perFeat"] = 5L, ["coins.foodsPerCoin"] = 20L,
            ["coins.secondsPerCoin"] = 30L, ["coins.perAchievement"] = 25L, ["coins.daily"] = 20L, ["coins.offerPercent"] = 30L,
            ["keptLives.graceSeconds"] = 10L, ["keptLives.pauseCooldownMinutes"] = 3L, ["keptLives.keepMinutes"] = 10L, ["keptLives.pausedHours"] = 24L,
            ["botCareer.enabled"] = true, ["botCareer.maxAchievements"] = 12L, ["botCareer.maxBestScore"] = 600L, ["botCareer.maxGames"] = 300L, ["botCareer.spread"] = 0.4,
            ["cosmeticDrops.enabled"] = false, ["cosmeticDrops.perDay"] = 3L, ["cosmeticDrops.hours"] = 48L, ["cosmeticDrops.unique"] = true,
        }, defaults.Where(pair => pair.Key.Split('.')[0] is "progression" or "coins" or "keptLives" or "botCareer" or "cosmeticDrops").ToDictionary());
    }

    [Fact]
    public void XpFormula_ByDefault_GivesTheOldTable_ForEveryLevel()
    {
        var options = new ProgressionOptions();

        for (var level = 1; level <= 30; level++)
            Assert.Equal(100L * level * (level - 1) / 2, options.XpToReach(level));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, 0)]
    [InlineData(31, 43_500)]
    [InlineData(1000, 43_500)]
    public void XpToReach_KeepsTheLevelWithinTheFirstAndTheHighest(int level, long expected)
        => Assert.Equal(expected, new ProgressionOptions().XpToReach(level));

    [Fact]
    public void XpFormula_Changed_IsUsed_AndTheFirstLevelStillTakesNothing()
    {
        var options = Apply(("progression.xpToReachFormula", "50 * level ^ 2")).Progression;

        Assert.Equal(0, options.XpToReach(1));
        Assert.Equal(200, options.XpToReach(2));
        Assert.Equal(45_000, options.XpToReach(30));
    }

    [Fact]
    public void XpFormula_IsDescribedWithTheLevelAsItsInput()
    {
        var setting = GameSettings.Schema.Single(candidate => candidate.Key == "progression.xpToReachFormula");

        Assert.Equal(SettingTypes.Formula, setting.Type);
        Assert.Equal(["level"], setting.Inputs!.Select(input => input.Name));
        Assert.Contains("xpPerLevelStep", setting.Names!);
        Assert.True(setting.Integer);
    }

    [Fact]
    public void XpFormula_ThatDoesNotGrowWithTheLevel_IsRefused()
    {
        var errors = Check(("progression.xpToReachFormula", "1000"));

        var error = Assert.Single(errors);
        Assert.Equal("progression.xpToReachFormula", error.Key);
        Assert.Contains("must take more experience", error.Message);
    }

    [Fact]
    public void XpFormula_ThatDoesNotParse_IsRefusedWithItsPosition()
    {
        var error = Assert.Single(Check(("progression.xpToReachFormula", "levl * 100")));

        Assert.Equal("progression.xpToReachFormula", error.Key);
        Assert.Equal(0, error.Position);
    }

    [Theory]
    [InlineData("keptLives.graceSeconds", 61)]
    [InlineData("keptLives.keepMinutes", 0)]
    [InlineData("keptLives.pausedHours", 169)]
    [InlineData("coins.offerPercent", 101)]
    [InlineData("coins.foodsPerCoin", 0)]
    [InlineData("progression.maxLevel", 101)]
    [InlineData("botCareer.spread", 1.5)]
    [InlineData("cosmeticDrops.perDay", 13)]
    public void Change_OutOfRange_IsRefused(string key, double value)
        => Assert.Equal(key, Assert.Single(Check((key, value))).Key);

    [Fact]
    public void Change_InRange_IsMade_OnTheGroupsRecord()
    {
        var changed = Apply(("coins.daily", 50), ("keptLives.graceSeconds", 0), ("botCareer.enabled", false), ("cosmeticDrops.perDay", 5),
            ("progression.maxLevel", 40));

        Assert.Equal(50, changed.Coins.Daily);
        Assert.Equal(TimeSpan.Zero, changed.KeptLives.Grace());
        Assert.False(changed.BotCareer.Enabled);
        Assert.Equal(5, changed.CosmeticDrops.PerDay);
        Assert.Equal(40, changed.Progression.MaxLevel);
    }

    [Fact]
    public void WholeConfig_WithAGroupOutOfRange_DoesNotHoldUp()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => (Config with { KeptLives = new LifeKeepingOptions { GraceSeconds = 600 } }).EnsureValid());
        Assert.Throws<ArgumentOutOfRangeException>(() => (Config with { Coins = new CoinOptions { SecondsPerCoin = 0 } }).EnsureValid());
    }

    [Fact]
    public void ConfigWrittenBeforeTheGroups_ReadsWithTheDefaults()
    {
        var config = System.Text.Json.JsonSerializer.Deserialize<GameplayConfig>("{\"perks\":{}}", GameplayConfig.Json)!;

        Assert.Equal(new ProgressionOptions(), config.Progression);
        Assert.Equal(new CoinOptions(), config.Coins);
        Assert.Equal(new LifeKeepingOptions(), config.KeptLives);
        Assert.Equal(new BotCareerOptions(), config.BotCareer);
        Assert.Equal(new CosmeticDropOptions(), config.CosmeticDrops);
    }

    [Fact]
    public void KeptLives_TimesFollowTheSettings()
    {
        var options = new LifeKeepingOptions();

        Assert.Equal(TimeSpan.FromSeconds(10), options.Grace());
        Assert.Equal(TimeSpan.FromMinutes(3), options.PauseCooldown());
        Assert.Equal(TimeSpan.FromSeconds(10), (options with { GraceSeconds = 0 }).StepAwayCountdown());
        Assert.Equal(TimeSpan.FromMinutes(10), options.KeepFor(paused: false));
        Assert.Equal(TimeSpan.FromHours(24), options.KeepFor(paused: true));
    }
}
