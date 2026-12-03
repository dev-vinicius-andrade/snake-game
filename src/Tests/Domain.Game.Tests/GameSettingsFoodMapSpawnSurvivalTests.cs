using System.Reflection;
using System.Text.Json;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Domain.Game.Settings.Formulas;

namespace Domain.Game.Tests;

/// <summary>The groups of phase 4 in the settings engine: food, rooms and map, spawn and survival (docs/research/CONFIG_ENGINE.md, phase 4).</summary>
public sealed class GameSettingsFoodMapSpawnSurvivalTests
{
    private static GameplayConfig Apply(params (string Key, object? Value)[] changes)
        => GameSettings.Apply(new GameplayConfig(), changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    private static IReadOnlyList<SettingError> Check(params (string Key, object? Value)[] changes)
        => GameSettings.Check(new GameplayConfig(), changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    [Theory]
    [InlineData(typeof(FoodOptions), "food", SettingCategories.Food)]
    [InlineData(typeof(RoomMapOptions), "roomMap", SettingCategories.RoomsAndMap)]
    [InlineData(typeof(SpawnOptions), "spawn", SettingCategories.Spawn)]
    [InlineData(typeof(SurvivalOptions), "survival", SettingCategories.Survival)]
    public void Schema_ListsEveryNumberOfTheGroup_InItsCategory_WithARange(Type group, string prefix, string category)
    {
        var properties = group.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.PropertyType != typeof(string) || property.GetCustomAttribute<FormulaAttribute>() is not null)
            .OrderBy(property => property.MetadataToken).ToArray();

        var settings = GameSettings.Schema.Where(setting => setting.Key.StartsWith(prefix + ".", StringComparison.Ordinal)).ToArray();

        Assert.Equal(properties.Select(property => $"{prefix}.{char.ToLowerInvariant(property.Name[0])}{property.Name[1..]}"), settings.Select(setting => setting.Key));
        Assert.All(settings, setting =>
        {
            Assert.Equal(category, setting.Category);
            Assert.False(string.IsNullOrWhiteSpace(setting.Label));
            Assert.False(string.IsNullOrWhiteSpace(setting.Description));
            Assert.NotNull(setting.Min);
            Assert.NotNull(setting.Max);
            Assert.True(setting.Min <= setting.Max, setting.Key);
            Assert.False(setting.OwnerOnly, setting.Key);
            if (setting.Default is double or long)
                Assert.InRange(Convert.ToDouble(setting.Default), setting.Min!.Value, setting.Max!.Value);
        });
    }

    [Fact]
    public void Schema_SurvivalLeavesItsColourOut_ALookNotARule()
        => Assert.DoesNotContain(GameSettings.Schema, setting => setting.Key == "survival.dropColor");

    [Fact]
    public void Categories_IncludeTheNewOnes()
    {
        Assert.Contains(SettingCategories.Food, GameSettings.Categories);
        Assert.Contains(SettingCategories.RoomsAndMap, GameSettings.Categories);
        Assert.Contains(SettingCategories.Spawn, GameSettings.Categories);
        Assert.Contains(SettingCategories.Survival, GameSettings.Categories);
    }

    [Theory]
    [InlineData("food.foodValue", 1L)]
    [InlineData("food.refillIntervalMilliseconds", 1000L)]
    [InlineData("food.foodsHeldPerFoodAPass", 50L)]
    [InlineData("food.refillFormula", "max(1, ceil(maxFoods / foodsHeldPerFoodAPass))")]
    [InlineData("roomMap.minShare", 0.4)]
    [InlineData("roomMap.unit", 120L)]
    [InlineData("roomMap.shotRangeShare", 0.4)]
    [InlineData("roomMap.snakeLengthShare", 0.5)]
    [InlineData("spawn.candidateCount", 32L)]
    [InlineData("spawn.zoneCandidateCount", 8L)]
    [InlineData("spawn.idealSnakeClearanceHeads", 20.0)]
    [InlineData("spawn.leastSnakeClearanceHeads", 4.0)]
    [InlineData("spawn.zoneMarginHeads", 10.0)]
    [InlineData("spawn.hazardMarginExtraHeads", 2L)]
    [InlineData("spawn.lookAheadHeads", 24.0)]
    [InlineData("survival.cap", 300L)]
    [InlineData("survival.targetStart", 12.0)]
    [InlineData("survival.targetPerMinute", 6.0)]
    [InlineData("survival.targetPerMinuteSquared", 0.9)]
    [InlineData("survival.spawnsPerSecondStart", 1.5)]
    [InlineData("survival.spawnsPerSecondPerMinute", 0.4)]
    [InlineData("survival.partyShare", 0.6)]
    [InlineData("survival.viewHalfWidth", 540.0)]
    [InlineData("survival.viewHalfHeight", 300.0)]
    [InlineData("survival.viewMargin", 250.0)]
    [InlineData("survival.minSpawnDistance", 200.0)]
    [InlineData("survival.recycleDistance", 1500.0)]
    [InlineData("survival.spawnTries", 8L)]
    [InlineData("survival.miteSpeed", 180.0)]
    [InlineData("survival.miteRadius", 8.0)]
    [InlineData("survival.miteHitPoints", 1L)]
    [InlineData("survival.miteDrop", 2L)]
    [InlineData("survival.miteBiteBody", 2L)]
    [InlineData("survival.miteBiteHead", 4L)]
    [InlineData("survival.turnRate", 8.0)]
    [InlineData("survival.separationWeight", 1.0)]
    [InlineData("survival.biteCooldownSeconds", 0.15)]
    [InlineData("survival.ramDamage", 1L)]
    [InlineData("survival.boostRamDamage", 3L)]
    [InlineData("survival.gridCell", 48.0)]
    [InlineData("survival.startMass", 60L)]
    public void Defaults_AreTheNumbersTheGameAlwaysHad(string key, object expected)
    {
        Assert.Equal(expected, GameSettings.Defaults[key]);
        Assert.Equal(expected, GameSettings.Schema.Single(setting => setting.Key == key).Default);
    }

    [Theory]
    [InlineData("roomMap.minShare")]
    [InlineData("roomMap.unit")]
    [InlineData("survival.cap")]
    [InlineData("survival.gridCell")]
    public void Applies_ToNewRooms_WhereOnlyANewRoomCanTakeIt(string key)
        => Assert.Equal(SettingApplies.NewRooms, GameSettings.Schema.Single(setting => setting.Key == key).Applies);

    [Fact]
    public void Applies_TheStartMass_FromTheNextLife()
        => Assert.Equal(SettingApplies.NextLife, GameSettings.Schema.Single(setting => setting.Key == "survival.startMass").Applies);

    [Theory]
    [InlineData("food.foodValue")]
    [InlineData("food.refillIntervalMilliseconds")]
    [InlineData("roomMap.shotRangeShare")]
    [InlineData("spawn.idealSnakeClearanceHeads")]
    [InlineData("survival.miteSpeed")]
    public void Applies_LiveForTheRest(string key)
        => Assert.Equal(SettingApplies.Live, GameSettings.Schema.Single(setting => setting.Key == key).Applies);

    [Fact]
    public void TheRefillFormula_IsInTheSchemaWithItsInputs()
    {
        var formula = GameSettings.Schema.Single(setting => setting.Key == "food.refillFormula");

        Assert.Equal(SettingTypes.Formula, formula.Type);
        Assert.True(formula.Integer);
        Assert.Equal(["maxFoods", "inRoom"], formula.Inputs!.Select(input => input.Name));
        Assert.Contains("foodsHeldPerFoodAPass", formula.Names!);
    }

    [Fact]
    public void Apply_ChangesEachGroup_AndKeepsTheOthers()
    {
        var config = Apply(("food.foodValue", 3), ("roomMap.minShare", 0.5), ("spawn.lookAheadHeads", 30), ("survival.startMass", 80));

        Assert.Equal(3, config.Food.FoodValue);
        Assert.Equal(0.5, config.RoomMap.MinShare);
        Assert.Equal(30, config.Spawn.LookAheadHeads);
        Assert.Equal(80, config.Survival.StartMass);
        Assert.Equal(new SnakeRulesOptions(), config.SnakeRules);
        Assert.Equal("#b6e36b", config.Survival.DropColor);
    }

    [Theory]
    [InlineData("food.foodValue", 0)]
    [InlineData("food.refillIntervalMilliseconds", 50)]
    [InlineData("roomMap.minShare", 1.5)]
    [InlineData("spawn.candidateCount", 0)]
    [InlineData("survival.cap", 0)]
    [InlineData("survival.miteSpeed", 0)]
    public void Check_OutOfRange_IsRefusedOnItsKey(string key, double value)
        => Assert.Equal(key, Assert.Single(Check((key, value))).Key);

    [Fact]
    public void Check_TheGroupsOwnRules_AreRefusedOnTheKeyTheyName()
    {
        Assert.Equal("spawn.leastSnakeClearanceHeads", Assert.Single(Check(("spawn.leastSnakeClearanceHeads", 30))).Key);
        Assert.Equal("survival.boostRamDamage", Assert.Single(Check(("survival.ramDamage", 5))).Key);
        Assert.Equal("survival.gridCell", Assert.Single(Check(("survival.miteRadius", 30))).Key);
    }

    [Fact]
    public void Check_ARefillFormulaThatGoesBelowOne_IsRefused()
    {
        var error = Assert.Single(Check(("food.refillFormula", "ceil(maxFoods / foodsHeldPerFoodAPass)")));

        Assert.Equal("food.refillFormula", error.Key);
    }

    [Fact]
    public void Check_AFoodsHeldPerPassThatTheFormulaStillTakes_IsFine()
        => Assert.Empty(Check(("food.foodsHeldPerFoodAPass", 1)));

    [Fact]
    public void Json_AConfigWrittenBeforeTheGroups_ReadsWithTheDefaults()
    {
        var config = JsonSerializer.Deserialize<GameplayConfig>("{\"perks\":{}}", GameplayConfig.Json)!;

        Assert.Equal(new FoodOptions(), config.Food);
        Assert.Equal(new RoomMapOptions(), config.RoomMap);
        Assert.Equal(new SpawnOptions(), config.Spawn);
        Assert.Equal(new SurvivalOptions(), config.Survival);
        config.EnsureValid();
    }

    [Fact]
    public void Json_TheGroupsGoThereAndBack()
    {
        var config = Apply(("food.refillFormula", "max(1, maxFoods - inRoom)"), ("survival.miteDrop", 5));

        var read = JsonSerializer.Deserialize<GameplayConfig>(JsonSerializer.Serialize(config, GameplayConfig.Json), GameplayConfig.Json)!;

        Assert.Equal(config.Food, read.Food);
        Assert.Equal(config.Survival, read.Survival);
    }

    [Fact]
    public void EnsureValid_RefusesAMissingGroup()
    {
        Assert.ThrowsAny<ArgumentException>(() => (new GameplayConfig() with { Food = null! }).EnsureValid());
        Assert.ThrowsAny<ArgumentException>(() => (new GameplayConfig() with { RoomMap = null! }).EnsureValid());
        Assert.ThrowsAny<ArgumentException>(() => (new GameplayConfig() with { Spawn = null! }).EnsureValid());
        Assert.ThrowsAny<ArgumentException>(() => (new GameplayConfig() with { Survival = null! }).EnsureValid());
    }
}
