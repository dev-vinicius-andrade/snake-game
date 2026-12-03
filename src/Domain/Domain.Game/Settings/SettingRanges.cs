using System.Globalization;
using System.Reflection;

namespace Domain.Game.Settings;

/// <summary>
/// Checks that every number setting of a group is inside the range its <see cref="SettingAttribute"/> gives, for groups whose only rule is their ranges:
/// a config saved whole (the old admin save, a file, an import) is held to the same ranges as a change by key.
/// </summary>
public static class SettingRanges
{
    /// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> naming the first property of <paramref name="group"/> outside its range.</summary>
    public static void EnsureWithin<T>(T group) where T : class, ISettingsGroup
    {
        ArgumentNullException.ThrowIfNull(group);
        foreach (var (property, attribute) in Ranged<T>.Properties)
        {
            var value = Convert.ToDouble(property.GetValue(group), CultureInfo.InvariantCulture);
            if (value < attribute.Min || value > attribute.Max)
                throw new ArgumentOutOfRangeException(property.Name, value, $"Must be {Text(attribute.Min)} to {Text(attribute.Max)}.");
        }
    }

    private static string Text(double value) => double.IsNaN(value) ? "any" : value.ToString(CultureInfo.InvariantCulture);

    private static class Ranged<T>
    {
        public static readonly (PropertyInfo Property, SettingAttribute Attribute)[] Properties = typeof(T)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.PropertyType == typeof(int) || property.PropertyType == typeof(long) || property.PropertyType == typeof(double))
            .Select(property => (property, property.GetCustomAttribute<SettingAttribute>()!))
            .Where(pair => pair.Item2 is not null)
            .OrderBy(pair => pair.property.MetadataToken)
            .ToArray();
    }
}
