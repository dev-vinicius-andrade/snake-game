using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Domain.Game.Tests;

/// <summary>
/// The rules that hid in the services as constants and became settings (docs/GAME_SETTINGS.md, "Magic numbers"): the maze's wall cost cadence and where it
/// may rise (<c>worldEventTuning</c>), the pellets of a whole snake (<c>snakeRules</c>) and the most people of a survival run (<c>survival</c>). Each default
/// is the constant it replaces.
/// </summary>
public sealed class GameSettingsLeftoverRulesTests
{
    private static IReadOnlyList<SettingError> Check(params (string Key, object? Value)[] changes)
        => GameSettings.Check(new GameplayConfig(), changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    private static SettingDescriptor Setting(string key) => GameSettings.Schema.Single(setting => setting.Key == key);

    [Theory]
    [InlineData("worldEventTuning.mazeWallHitCooldownMilliseconds", 500L, SettingCategories.WorldEvents)]
    [InlineData("worldEventTuning.mazeEdgeMarginHeads", 4L, SettingCategories.WorldEvents)]
    [InlineData("worldEventTuning.mazeHeadClearanceHeads", 2L, SettingCategories.WorldEvents)]
    [InlineData("snakeRules.wholeSnakeLeastPellets", 3L, SettingCategories.Food)]
    [InlineData("survival.maxPlayers", 4L, SettingCategories.Survival)]
    public void Defaults_AreTheConstantsTheyReplace_InTheirCategory_ForEveryAdmin(string key, object expected, string category)
    {
        var setting = Setting(key);

        Assert.Equal(expected, GameSettings.Defaults[key]);
        Assert.Equal(expected, setting.Default);
        Assert.Equal(category, setting.Category);
        Assert.False(setting.OwnerOnly, key);
        Assert.False(string.IsNullOrWhiteSpace(setting.Label));
        Assert.False(string.IsNullOrWhiteSpace(setting.Description));
        Assert.DoesNotContain("bot", setting.Label + " " + setting.Description, StringComparison.OrdinalIgnoreCase);
        Assert.InRange(Convert.ToDouble(setting.Default), setting.Min!.Value, setting.Max!.Value);
    }

    [Fact]
    public void Defaults_OfTheRecords_AreTheOldConstants()
    {
        Assert.Equal(500, WorldEventTuningOptions.Defaults.MazeWallHitCooldownMilliseconds);
        Assert.Equal(4, WorldEventTuningOptions.Defaults.MazeEdgeMarginHeads);
        Assert.Equal(2, WorldEventTuningOptions.Defaults.MazeHeadClearanceHeads);
        Assert.Equal(3, new SnakeRulesOptions().WholeSnakeLeastPellets);
        Assert.Equal(4, new SurvivalOptions().MaxPlayers);
    }

    [Fact]
    public void Applies_TheMostPeopleOfARun_ToNewRooms_AndTheMazeNumbersLive()
    {
        Assert.Equal(SettingApplies.NewRooms, Setting("survival.maxPlayers").Applies);
        Assert.Equal(SettingApplies.Live, Setting("worldEventTuning.mazeWallHitCooldownMilliseconds").Applies);
        Assert.Equal(SettingApplies.Live, Setting("worldEventTuning.mazeEdgeMarginHeads").Applies);
        Assert.Equal(SettingApplies.Live, Setting("worldEventTuning.mazeHeadClearanceHeads").Applies);
        Assert.Equal(SettingApplies.Live, Setting("snakeRules.wholeSnakeLeastPellets").Applies);
    }

    [Theory]
    [InlineData("worldEventTuning.mazeWallHitCooldownMilliseconds", -1)]
    [InlineData("worldEventTuning.mazeWallHitCooldownMilliseconds", 10_001)]
    [InlineData("worldEventTuning.mazeEdgeMarginHeads", 101)]
    [InlineData("worldEventTuning.mazeHeadClearanceHeads", -1)]
    [InlineData("snakeRules.wholeSnakeLeastPellets", 0)]
    [InlineData("survival.maxPlayers", 0)]
    [InlineData("survival.maxPlayers", 101)]
    public void Check_OutOfRange_IsRefusedOnItsKey(string key, double value)
        => Assert.Equal(key, Assert.Single(Check((key, value))).Key);

    [Fact]
    public void Apply_ChangesThem()
    {
        var config = GameSettings.Apply(new GameplayConfig(),
        [
            new SettingChange("worldEventTuning.mazeWallHitCooldownMilliseconds", 1000), new SettingChange("survival.maxPlayers", 6),
            new SettingChange("snakeRules.wholeSnakeLeastPellets", 6), new SettingChange("worldEventTuning.mazeEdgeMarginHeads", 10),
        ]);

        Assert.Equal(1000, config.WorldEventTuning.MazeWallHitCooldownMilliseconds);
        Assert.Equal(6, config.Survival.MaxPlayers);
        Assert.Equal(6, config.SnakeRules.WholeSnakeLeastPellets);
        Assert.Equal(10, config.WorldEventTuning.MazeEdgeMarginHeads);
        config.EnsureValid();
    }
}
