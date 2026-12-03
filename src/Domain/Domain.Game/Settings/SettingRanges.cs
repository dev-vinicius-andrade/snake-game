using System.Globalization;
using System.Reflection;
using Domain.Game.Settings.Formulas;

namespace Domain.Game.Settings;

/// <summary>
/// Checks every number of a settings record against the range its <see cref="SettingAttribute"/> gives, so a record read from a config
/// (not only one changed key by key through <see cref="GameSettings"/>) holds up the same way.
/// </summary>
public static class SettingRanges
{
    /// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> naming the first number property outside its range, or not a number.</summary>
    public static void EnsureInRange<T>(T record) where T : class, ISettingsGroup
    {
        ArgumentNullException.ThrowIfNull(record);
        foreach (var (property, attribute) in Ranged<T>.Properties)
        {
            var value = Convert.ToDouble(property.GetValue(record), CultureInfo.InvariantCulture);
            if (double.IsNaN(value) || value < attribute.Min || value > attribute.Max)
                throw new ArgumentOutOfRangeException(property.Name, value, $"Must be {Text(attribute.Min)} to {Text(attribute.Max)}.");
        }
    }

    /// <summary>
    /// What every group's <see cref="ISettingsGroup.EnsureValid"/> checks, driven by its attributes so none can forget a part: each number inside the range of
    /// its <see cref="SettingAttribute"/> (<see cref="EnsureInRange{T}"/>), then each formula (<see cref="FormulaAttribute"/>) parsing and, on its sample grid
    /// with the group's numbers as they are, finite and inside its range. Throws an <see cref="ArgumentException"/> naming the property.
    /// </summary>
    public static void EnsureHolds<T>(T record) where T : class, ISettingsGroup, new()
    {
        EnsureInRange(record);
        FormulaDefinitions<T>.EnsureHold(record);
    }

    private static string Text(double value) => double.IsNaN(value) ? "any" : value.ToString(CultureInfo.InvariantCulture);

    private static class Ranged<T>
    {
        public static readonly IReadOnlyList<(PropertyInfo Property, SettingAttribute Attribute)> Properties = typeof(T)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.PropertyType == typeof(int) || property.PropertyType == typeof(long) || property.PropertyType == typeof(double))
            .Select(property => (Property: property, Attribute: property.GetCustomAttribute<SettingAttribute>()))
            .Where(pair => pair.Attribute is not null)
            .OrderBy(pair => pair.Property.MetadataToken)
            .Select(pair => (pair.Property, pair.Attribute!))
            .ToArray();
    }
}
