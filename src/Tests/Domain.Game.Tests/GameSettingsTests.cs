using System.Reflection;
using System.Text.Json;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Domain.Game.Tests;

public sealed class GameSettingsTests
{
    private static readonly GameplayConfig Config = new();

    private static IReadOnlyList<SettingError> Check(params (string Key, object? Value)[] changes)
        => GameSettings.Check(Config, changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    private static GameplayConfig Apply(params (string Key, object? Value)[] changes)
        => GameSettings.Apply(Config, changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Theory]
    [InlineData(typeof(SnakeRulesOptions), "snakeRules")]
    [InlineData(typeof(MassDamageOptions), "massDamage")]
    [InlineData(typeof(PerkTuningOptions), "perkTuning")]
    [InlineData(typeof(WorldEventTuningOptions), "worldEventTuning")]
    [InlineData(typeof(SkillTreeSettings), "skillTree")]
    public void Schema_ListsEveryPropertyOfTheGroup_WithACategoryAndARange(Type group, string prefix)
    {
        var properties = group.GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(property => property.MetadataToken).ToArray();

        var settings = GameSettings.Schema.Where(setting => setting.Key.StartsWith(prefix + ".", StringComparison.Ordinal)).ToArray();

        Assert.Equal(properties.Select(property => $"{prefix}.{char.ToLowerInvariant(property.Name[0])}{property.Name[1..]}"), settings.Select(setting => setting.Key));
        Assert.All(settings, setting =>
        {
            Assert.Contains(setting.Category, SettingCategories.All);
            Assert.False(string.IsNullOrWhiteSpace(setting.Label));
            Assert.False(string.IsNullOrWhiteSpace(setting.Description));
            Assert.NotNull(setting.Min);
            Assert.NotNull(setting.Max);
            Assert.True(setting.Min <= setting.Max, setting.Key);
            Assert.Equal(SettingApplies.Live, setting.Applies);
        });
    }

    [Fact]
    public void Schema_KeysAreGroupDotPropertyInCamelCase()
    {
        Assert.Contains(GameSettings.Schema, setting => setting.Key == "snakeRules.shotCostMass");
        Assert.Contains(GameSettings.Schema, setting => setting.Key == "massDamage.bodyShare");
        Assert.All(GameSettings.Schema, setting => Assert.Matches("^[a-z][A-Za-z]*\\.[a-z][A-Za-z]*$", setting.Key));
    }

    [Theory]
    [InlineData("snakeRules.shotCostMass", "integer")]
    [InlineData("snakeRules.maxLength", "integer")]
    [InlineData("snakeRules.shotCostShare", "number")]
    [InlineData("massDamage.bodyMinimum", "integer")]
    [InlineData("massDamage.headShare", "number")]
    public void Schema_TypeFollowsTheProperty(string key, string type)
        => Assert.Equal(type, GameSettings.Schema.Single(setting => setting.Key == key).Type);

    [Fact]
    public void Schema_DefaultsAreTodaysNumbers()
    {
        var byKey = GameSettings.Schema.ToDictionary(setting => setting.Key);

        Assert.Equal(1L, byKey["snakeRules.shotCostMass"].Default);
        Assert.Equal(0.005, byKey["snakeRules.shotCostShare"].Default);
        Assert.Equal(1.8, byKey["snakeRules.boostSpeedMultiplier"].Default);
        Assert.Equal(192L, byKey["snakeRules.maxLength"].Default);
        Assert.Equal(0.08, byKey["massDamage.bodyShare"].Default);
        Assert.Equal(10L, byKey["massDamage.headMinimum"].Default);
    }

    [Fact]
    public void Categories_AreTheUsedOnesInTheirOrder()
    {
        var used = GameSettings.Schema.Select(setting => setting.Category).ToHashSet();

        Assert.Equal(SettingCategories.All.Where(used.Contains), GameSettings.Categories);
    }

    [Fact]
    public void Read_GivesEveryKeyWithItsValue()
    {
        var config = Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 4 }, MassDamage = new MassDamageOptions { BodyShare = 0.1 } };

        var values = GameSettings.Read(config);

        Assert.Equal(GameSettings.Schema.Select(setting => setting.Key), values.Keys);
        Assert.Equal(4L, values["snakeRules.shotCostMass"]);
        Assert.Equal(0.1, values["massDamage.bodyShare"]);
        Assert.Equal(30L, values["snakeRules.boostTicksPerMass"]);
    }

    [Fact]
    public void Defaults_AreWhatANewConfigReads()
        => Assert.Equal(GameSettings.Read(new GameplayConfig()), GameSettings.Defaults);

    [Fact]
    public void Apply_ChangesOneValueAndLeavesTheOthers()
    {
        var changed = Apply(("snakeRules.shotCostMass", 3));

        Assert.Equal(3, changed.SnakeRules.ShotCostMass);
        Assert.Equal(Config.SnakeRules with { ShotCostMass = 3 }, changed.SnakeRules);
        Assert.Equal(Config.MassDamage, changed.MassDamage);
        Assert.Same(Config.Perks, changed.Perks);
        Assert.Equal(1, Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public void Apply_TakesJsonNumbersAndBooleans()
    {
        var changed = Apply(("snakeRules.shotCostShare", Json("0.01")), ("massDamage.headMinimum", Json("12")), ("snakeRules.maxLength", Json("150.0")));

        Assert.Equal(0.01, changed.SnakeRules.ShotCostShare);
        Assert.Equal(12, changed.MassDamage.HeadMinimum);
        Assert.Equal(150, changed.SnakeRules.MaxLength);
    }

    [Fact]
    public void Apply_SeveralGroupsAtOnce()
    {
        var changed = Apply(("snakeRules.turnRateDegreesPerSecond", 400.0), ("massDamage.headShare", 0.3));

        Assert.Equal(400, changed.SnakeRules.TurnRateDegreesPerSecond);
        Assert.Equal(0.3, changed.MassDamage.HeadShare);
    }

    [Fact]
    public void Apply_RefusesAnUnknownKey()
    {
        var exception = Assert.Throws<GameSettingsException>(() => Apply(("snakeRules.nope", 1), ("snakeRules.shotCostMass", 2)));

        Assert.Equal("snakeRules.nope", Assert.Single(exception.Errors).Key);
    }

    [Theory]
    [InlineData("\"3\"")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[1]")]
    public void Check_RefusesAWrongType_ForANumber(string json)
        => Assert.Equal("snakeRules.shotCostShare", Assert.Single(Check(("snakeRules.shotCostShare", Json(json)))).Key);

    [Fact]
    public void Check_RefusesAWrongType_ForPlainValues()
    {
        Assert.Single(Check(("snakeRules.shotCostMass", "3")));
        Assert.Single(Check(("snakeRules.shotCostMass", null)));
        Assert.Single(Check(("snakeRules.shotCostShare", double.NaN)));
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(0.1)]
    public void Check_RefusesAFractionForAnInteger(double value)
    {
        var error = Assert.Single(Check(("snakeRules.shotCostMass", value)));

        Assert.Equal("snakeRules.shotCostMass", error.Key);
        Assert.Single(Check(("massDamage.headMinimum", Json(value.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
    }

    [Theory]
    [InlineData("snakeRules.shotCostMass", 1001)]
    [InlineData("snakeRules.shotCostMass", -1)]
    [InlineData("snakeRules.shotCostShare", 0.2)]
    [InlineData("snakeRules.spawnProtectionSeconds", 31)]
    [InlineData("snakeRules.maxLength", 1)]
    [InlineData("massDamage.bodyShare", 1.5)]
    public void Check_RefusesAValueOutOfRange(string key, double value)
        => Assert.Equal(key, Assert.Single(Check((key, value))).Key);

    [Fact]
    public void Apply_RefusesACrossFieldBreak_OnTheKeyTheGroupNames_AndChangesNothing()
    {
        var exception = Assert.Throws<GameSettingsException>(() => Apply(("snakeRules.shotCostMass", 0), ("snakeRules.shotCostShare", 0.0)));

        var error = Assert.Single(exception.Errors);
        Assert.Equal("snakeRules.shotCostMass", error.Key);
        Assert.DoesNotContain("Parameter", error.Message);
        Assert.Equal(1, Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public void Check_ACrossFieldBreakInAnotherGroup_LandsOnTheKeyItNames()
    {
        var error = Assert.Single(Check(("massDamage.bodyShare", 0.5)));

        Assert.Equal("massDamage.bodyMaxShare", error.Key);
    }

    [Fact]
    public void Check_GivesOneErrorPerBadKey()
    {
        var errors = Check(("snakeRules.shotCostMass", 1.5), ("massDamage.bodyShare", "x"), ("unknown.key", 1), ("snakeRules.maxLength", 200));

        Assert.Equal(["snakeRules.shotCostMass", "massDamage.bodyShare", "unknown.key"], errors.Select(error => error.Key));
    }

    [Fact]
    public void Check_RefusesTheSameKeyTwice()
        => Assert.Equal("snakeRules.maxLength", Assert.Single(Check(("snakeRules.maxLength", 100), ("snakeRules.maxLength", 120))).Key);

    [Fact]
    public void Check_IsEmptyWhenFine()
        => Assert.Empty(Check(("snakeRules.shotCostMass", 0), ("snakeRules.shotCostShare", 0.01)));

    [Fact]
    public void Apply_NoChanges_GivesTheSameValues()
        => Assert.Equal(GameSettings.Read(Config), GameSettings.Read(Apply()));

    [Fact]
    public void Applied_RoundTripsThroughJson()
    {
        var changed = Apply(("snakeRules.shotCostMass", 5), ("massDamage.sizeRatioExponent", 0.75));

        var json = JsonSerializer.Serialize(changed, GameplayConfig.Json);
        var back = JsonSerializer.Deserialize<GameplayConfig>(json, GameplayConfig.Json)!;

        Assert.Equal(GameSettings.Read(changed), GameSettings.Read(back));
        Assert.Contains("\"shotCostMass\": 5", json);
    }
}
