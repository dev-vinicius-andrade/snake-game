using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Domain.Game.Rules;

namespace Application.Manager.Api.Mcp;

/// <summary>One setting that a write would change, written as the gameplay config writes it.</summary>
public sealed record SettingChange(string Field, string Old, string New)
{
    public override string ToString() => $"{Field} from {Old} to {New}";
}

/// <summary>The settings object with the changes in, and what changed; or, when the changes cannot be made, why in plain words.</summary>
public sealed record PatchResult<T>(T? Value, IReadOnlyList<SettingChange> Changes, string? Error) where T : class;

/// <summary>
/// Reads and changes the plain settings of one part of the gameplay config (an event, a perk, a prize, a reward): the numbers, switches, short texts and
/// lists of room names, by the names the gameplay config is written with (camel case). Nested parts (a perk's effects, the reward a holder works out) and
/// <see cref="JsonIgnoreAttribute"/> ones are never touched here. A field added to an options record later is picked up by itself. This only builds the
/// new object: whether it holds up is for the manager's own validation (<c>GameplayConfig.EnsureValid</c>) to say.
/// </summary>
public static class SettingsPatch
{
    private const int MaxTextLength = 200;
    private const int MaxListLength = 64;

    /// <summary>The plain settings of <paramref name="value"/> by name, as the gameplay config writes them.</summary>
    public static IReadOnlyDictionary<string, object?> Describe(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return FieldsOf(value.GetType()).ToDictionary(field => field.Name, field => field.Property.GetValue(value));
    }

    /// <summary>The names of the plain settings of <paramref name="type"/>, but the <paramref name="excluded"/> ones.</summary>
    public static IReadOnlyList<string> NamesOf(Type type, IReadOnlySet<string>? excluded = null)
        => FieldsOf(type).Where(field => excluded is null || !excluded.Contains(field.Name)).Select(field => field.Name).ToList();

    /// <summary>
    /// <paramref name="current"/> with <paramref name="changes"/> made (setting name to new value). Unknown names, names in <paramref name="excluded"/> and
    /// values of the wrong kind are refused with plain words naming what is accepted. <paramref name="label"/> names the part in those words.
    /// </summary>
    public static PatchResult<T> Apply<T>(T current, IReadOnlyDictionary<string, JsonElement>? changes, string label, IReadOnlySet<string>? excluded = null)
        where T : class
    {
        var result = ApplyTo(current, changes, label, excluded);
        return new PatchResult<T>((T?)result.Value, result.Changes, result.Error);
    }

    /// <summary><see cref="Apply{T}"/> for a settings object whose type is only known when it runs (the world events are of different types).</summary>
    public static PatchResult<object> ApplyTo(object current, IReadOnlyDictionary<string, JsonElement>? changes, string label, IReadOnlySet<string>? excluded = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (changes is null || changes.Count == 0) return new PatchResult<object>(current, [], null);
        var fields = FieldsOf(current.GetType()).Where(field => excluded is null || !excluded.Contains(field.Name)).ToList();
        var copy = Clone(current);
        var made = new List<SettingChange>();
        foreach (var (name, element) in changes.OrderBy(change => change.Key, StringComparer.Ordinal))
        {
            var field = fields.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
            if (field is null)
                return Refused($"{label} has no setting '{Shorten(name)}' that can be changed here. It has: {string.Join(", ", fields.Select(candidate => candidate.Name))}.");
            if (!TryRead(element, field.Property.PropertyType, out var value, out var problem))
                return Refused($"{label}: '{field.Name}' needs {problem}.");
            var old = Write(field.Property.GetValue(current), field.Property.PropertyType);
            var next = Write(value, field.Property.PropertyType);
            field.Property.SetValue(copy, value);
            if (old != next) made.Add(new SettingChange(field.Name, old, next));
        }
        return new PatchResult<object>(copy, made, null);
    }

    private static PatchResult<object> Refused(string error) => new(null, [], error);

    private sealed record Field(string Name, PropertyInfo Property);

    private static IEnumerable<Field> FieldsOf(Type type)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.SetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0)
            .Where(property => property.GetCustomAttribute<JsonIgnoreAttribute>() is null && IsPlain(property.PropertyType))
            .Select(property => new Field(GameplayConfig.Json.PropertyNamingPolicy?.ConvertName(property.Name) ?? property.Name, property));

    private static bool IsPlain(Type type)
    {
        var bare = Nullable.GetUnderlyingType(type) ?? type;
        return bare == typeof(int) || bare == typeof(long) || bare == typeof(double) || bare == typeof(bool) || bare == typeof(string) || bare.IsEnum
               || type == typeof(List<string>);
    }

    private static bool TryRead(JsonElement element, Type type, out object? value, out string problem)
    {
        problem = Describe(type);
        value = null;
        try
        {
            value = element.Deserialize(type, GameplayConfig.Json);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or NotSupportedException or FormatException)
        {
            return false;
        }
        if (value is null && type.IsValueType && Nullable.GetUnderlyingType(type) is null) return false;
        if (value is null && type == typeof(List<string>)) return false;
        if (value is string text && text.Length > MaxTextLength)
        {
            problem = $"a text of at most {MaxTextLength} characters";
            return false;
        }
        if (value is List<string> list && (list.Count > MaxListLength || list.Any(item => item is null || item.Length > MaxTextLength)))
        {
            problem = $"a list of at most {MaxListLength} names";
            return false;
        }
        if (value is double number && (double.IsNaN(number) || double.IsInfinity(number))) return false;
        return true;
    }

    private static string Describe(Type type)
    {
        var bare = Nullable.GetUnderlyingType(type) ?? type;
        var nullable = Nullable.GetUnderlyingType(type) is not null || type == typeof(string) ? " (or null)" : "";
        if (bare == typeof(int) || bare == typeof(long)) return "a whole number" + nullable;
        if (bare == typeof(double)) return "a number" + nullable;
        if (bare == typeof(bool)) return "true or false";
        if (bare == typeof(string)) return "a text" + nullable;
        if (bare.IsEnum) return "one of " + string.Join(", ", Enum.GetNames(bare)) + nullable;
        return "a list of names, such as [\"ABC234\"]";
    }

    private static string Write(object? value, Type type) => JsonSerializer.Serialize(value, type, Compact);

    private static readonly JsonSerializerOptions Compact = new(GameplayConfig.Json) { WriteIndented = false };

    private static string Shorten(string text) => text.Length > 64 ? text[..64] + "..." : text;

    /// <summary>A copy of a record, made the way <c>with</c> makes one.</summary>
    private static object Clone(object value)
    {
        var clone = value.GetType().GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance)
                    ?? throw new InvalidOperationException($"{value.GetType().Name} is not a record.");
        return clone.Invoke(value, null)!;
    }
}
