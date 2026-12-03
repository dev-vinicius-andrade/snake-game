using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Domain.Game.Tests;

/// <summary>
/// Every settings group holds itself to what its attributes say, read whole (from a stored config, a game server's fetch), not only key by key through
/// <see cref="GameSettings"/>: each number inside the range of its <see cref="SettingAttribute"/>, each formula parsing and, on its sample grid, inside the
/// range of its <see cref="Domain.Game.Settings.Formulas.FormulaAttribute"/>. Driven by the schema, so a group added later cannot forget it.
/// </summary>
public sealed class SettingsGroupChecksTests
{
    private static readonly GameplayConfig Defaults = new();

    private static PropertyInfo GroupProperty(string group)
        => typeof(GameplayConfig).GetProperty(group, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)!;

    private static string GroupOf(string key) => key[..key.IndexOf('.', StringComparison.Ordinal)];

    private static PropertyInfo SettingProperty(Type group, string key)
        => group.GetProperty(key[(key.IndexOf('.', StringComparison.Ordinal) + 1)..], BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)!;

    /// <summary>A copy of the group's default record, to change by reflection.</summary>
    private static ISettingsGroup DefaultRecord(string group)
    {
        var property = GroupProperty(group);
        var json = JsonSerializer.Serialize(property.GetValue(Defaults), property.PropertyType, GameplayConfig.Json);
        return (ISettingsGroup)JsonSerializer.Deserialize(json, property.PropertyType, GameplayConfig.Json)!;
    }

    public static TheoryData<string> Groups()
    {
        var data = new TheoryData<string>();
        foreach (var group in GameSettings.Schema.Select(setting => GroupOf(setting.Key)).Distinct()) data.Add(group);
        return data;
    }

    /// <summary>Every number setting with a bound, with a value past it that its property can hold.</summary>
    public static TheoryData<string, double> OutOfRange()
    {
        var data = new TheoryData<string, double>();
        foreach (var setting in GameSettings.Schema.Where(setting => setting.Type is SettingTypes.Number or SettingTypes.Integer))
        {
            var type = SettingProperty(GroupProperty(GroupOf(setting.Key)).PropertyType, setting.Key).PropertyType;
            var most = type == typeof(int) ? int.MaxValue : type == typeof(long) ? long.MaxValue : double.MaxValue;
            var least = type == typeof(int) ? int.MinValue : type == typeof(long) ? long.MinValue : double.MinValue;
            if (setting.Max is { } max && max + Math.Max(1, Math.Abs(max)) < most) data.Add(setting.Key, max + Math.Max(1, Math.Abs(max)));
            else if (setting.Min is { } min && min - Math.Max(1, Math.Abs(min)) > least) data.Add(setting.Key, min - Math.Max(1, Math.Abs(min)));
        }
        return data;
    }

    public static TheoryData<string> Formulas()
    {
        var data = new TheoryData<string>();
        foreach (var setting in GameSettings.Schema.Where(setting => setting.Type == SettingTypes.Formula)) data.Add(setting.Key);
        return data;
    }

    [Theory]
    [MemberData(nameof(Groups))]
    public void TheDefaults_HoldUp(string group) => DefaultRecord(group).EnsureValid();

    [Fact]
    public void EveryBoundedSetting_IsChecked()
        => Assert.Equal(
            GameSettings.Schema.Count(setting => setting.Type is SettingTypes.Number or SettingTypes.Integer && (setting.Min is not null || setting.Max is not null)),
            OutOfRange().Count());

    [Theory]
    [MemberData(nameof(OutOfRange))]
    public void ANumberOutsideItsRange_IsRefusedByItsGroup(string key, double value)
    {
        var record = DefaultRecord(GroupOf(key));
        var property = SettingProperty(record.GetType(), key);
        property.SetValue(record, Convert.ChangeType(value, property.PropertyType, CultureInfo.InvariantCulture));

        Assert.ThrowsAny<ArgumentException>(record.EnsureValid);
    }

    [Theory]
    [MemberData(nameof(Formulas))]
    public void AFormulaThatLeavesItsRangeOnTheGrid_IsRefusedByItsGroup_OnItsProperty(string key)
    {
        var setting = GameSettings.Schema.Single(entry => entry.Key == key);
        var record = DefaultRecord(GroupOf(key));
        var property = SettingProperty(record.GetType(), key);
        var past = setting.Max!.Value + Math.Max(1, Math.Abs(setting.Max.Value));
        property.SetValue(record, past.ToString("R", CultureInfo.InvariantCulture));

        var refused = Assert.ThrowsAny<ArgumentException>(record.EnsureValid);

        Assert.Equal(property.Name, refused.ParamName);
    }

    [Theory]
    [MemberData(nameof(Formulas))]
    public void AFormulaThatDoesNotParse_IsRefusedByItsGroup_OnItsProperty(string key)
    {
        var record = DefaultRecord(GroupOf(key));
        var property = SettingProperty(record.GetType(), key);
        property.SetValue(record, "1 +");

        var refused = Assert.ThrowsAny<ArgumentException>(record.EnsureValid);

        Assert.Equal(property.Name, refused.ParamName);
    }

    [Fact]
    public void AWholeConfig_WithTheSurvivalCapOrTheFoodRefillOutOfRange_IsRefused()
    {
        Assert.ThrowsAny<ArgumentException>(() => (Defaults with { Survival = new SurvivalOptions { Cap = 1_000_000 } }).EnsureValid());
        Assert.ThrowsAny<ArgumentException>(() => (Defaults with { Food = new FoodOptions { RefillIntervalMilliseconds = 1 } }).EnsureValid());
        GameplayConfig.Defaults.EnsureValid();
    }
}
