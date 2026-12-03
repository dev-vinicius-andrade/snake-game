using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Domain.Game.Settings;

/// <summary>Reads the value of a change into the type of its property, and names the schema type of a property.</summary>
internal static class SettingValues
{
    /// <summary>The schema type of a setting's property: integer for int and long, number for double, boolean for bool. Formulas are typed by their attribute.</summary>
    public static string TypeOf(PropertyInfo property) => property.PropertyType switch
    {
        var type when type == typeof(int) || type == typeof(long) => SettingTypes.Integer,
        var type when type == typeof(double) => SettingTypes.Number,
        var type when type == typeof(bool) => SettingTypes.Boolean,
        var type => throw new InvalidOperationException($"{property.DeclaringType?.Name}.{property.Name}: a setting cannot be a {type.Name}.")
    };

    /// <summary>An int, long, double, bool or formula text as the schema gives it: long, double, bool or string.</summary>
    public static object Normalized(object value) => value switch
    {
        int number => (long)number,
        _ => value
    };

    /// <summary>
    /// The value <paramref name="raw"/> asks for, in the type of the setting's property and inside its range; null when it is fine,
    /// else why it is refused.
    /// </summary>
    public static string? TryRead(GameSettings.BoundSetting setting, object? raw, out object value)
    {
        value = 0;
        var descriptor = setting.Descriptor;
        if (descriptor.Type == SettingTypes.Formula)
        {
            if (!TryText(raw, out var text)) return "Must be a formula, written as text.";
            value = text;
            return null;
        }
        if (descriptor.Type == SettingTypes.Boolean)
        {
            if (!TryBoolean(raw, out var flag)) return "Must be true or false.";
            value = flag;
            return null;
        }
        if (!TryNumber(raw, out var number) || !double.IsFinite(number)) return "Must be a number.";
        if (descriptor.Type == SettingTypes.Integer && Math.Floor(number) != number) return "Must be a whole number.";
        if (number < descriptor.Min || number > descriptor.Max) return $"Must be {Text(descriptor.Min)} to {Text(descriptor.Max)}.";
        return ToPropertyType(setting.Property.PropertyType, number, out value);
    }

    private static string? ToPropertyType(Type type, double number, out object value)
    {
        value = number;
        if (type == typeof(double)) return null;
        var (least, most) = type == typeof(int) ? ((double)int.MinValue, (double)int.MaxValue) : (long.MinValue, long.MaxValue);
        if (number < least || number > most) return "Too large.";
        value = type == typeof(int) ? (object)(int)number : (long)number;
        return null;
    }

    private static bool TryBoolean(object? raw, out bool flag)
    {
        switch (raw)
        {
            case bool plain:
                flag = plain;
                return true;
            case JsonElement { ValueKind: JsonValueKind.True or JsonValueKind.False } element:
                flag = element.GetBoolean();
                return true;
            default:
                flag = false;
                return false;
        }
    }

    private static bool TryText(object? raw, out string text)
    {
        switch (raw)
        {
            case string plain:
                text = plain;
                return true;
            case JsonElement { ValueKind: JsonValueKind.String } element:
                text = element.GetString()!;
                return true;
            default:
                text = "";
                return false;
        }
    }

    private static bool TryNumber(object? raw, out double number)
    {
        switch (raw)
        {
            case JsonElement { ValueKind: JsonValueKind.Number } element:
                return element.TryGetDouble(out number);
            case int or long or double or float or decimal or short or byte:
                number = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                return true;
            default:
                number = double.NaN;
                return false;
        }
    }

    private static string Text(double? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "any";
}
