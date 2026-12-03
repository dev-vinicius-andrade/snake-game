using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Domain.Game.Rules;

namespace Application.Manager.Api.Mcp;

/// <summary>A rule an assistant wrote, read: the rule, whether it said its version, or why it could not be read.</summary>
public sealed record RuleMechanicRead(RuleMechanicDefinition? Rule, bool HasVersion, string? Error);

/// <summary>
/// The parts of the rule mechanic tools that are not a rule: reading a rule an assistant wrote (a field it does not know is refused, never dropped) and
/// writing one the same way every time. Every rule stays in <see cref="RuleMechanicRules"/> and <see cref="Gameplay.RuleMechanicsAdmin"/>.
/// </summary>
public static class RuleMechanicParts
{
    private static readonly string[] RuleFields = FieldsOf(typeof(RuleMechanicDefinition));
    private static readonly string[] EffectFields = FieldsOf(typeof(RuleMechanicEffect));

    /// <summary>The names a rule may have.</summary>
    public static IReadOnlyList<string> RuleFieldNames => RuleFields;

    /// <summary>The names an effect may have.</summary>
    public static IReadOnlyList<string> EffectFieldNames => EffectFields;

    private static string[] FieldsOf(Type type)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanWrite && property.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name))
            .ToArray();

    /// <summary>The rule the assistant wrote, or why it cannot be read.</summary>
    public static RuleMechanicRead Parse(IReadOnlyDictionary<string, JsonElement>? rule)
    {
        if (rule is null || rule.Count == 0) return new(null, false, "No rule was given. Read rule_mechanic_options for what a rule is made of.");
        var unknown = rule.Keys.Where(name => !RuleFields.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unknown.Count > 0)
            return new(null, false, $"A rule has no field {string.Join(", ", unknown.Select(name => $"'{Shorten(name)}'"))}. Its fields are: {string.Join(", ", RuleFields)}.");
        var effectsName = rule.Keys.FirstOrDefault(name => string.Equals(name, "effects", StringComparison.OrdinalIgnoreCase));
        if (effectsName is not null)
        {
            var effects = rule[effectsName];
            if (effects.ValueKind != JsonValueKind.Array) return new(null, false, "The effects of a rule are a list, each one an object with an effect.");
            // Refused for the size before anything of it is read or checked.
            if (effects.GetArrayLength() > RuleMechanicLimits.MaxEffects)
                return new(null, false, $"A rule has {RuleMechanicLimits.MinEffects} to {RuleMechanicLimits.MaxEffects} effects.");
            foreach (var effect in effects.EnumerateArray())
            {
                if (effect.ValueKind != JsonValueKind.Object) return new(null, false, "Each effect of a rule is an object with an effect (GiveMass, TakeMass, PowerUp, ...).");
                var wrong = effect.EnumerateObject().Select(property => property.Name).Where(name => !EffectFields.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
                if (wrong.Count > 0)
                    return new(null, false, $"An effect has no field {string.Join(", ", wrong.Select(name => $"'{Shorten(name)}'"))}. Its fields are: {string.Join(", ", EffectFields)}.");
            }
        }
        var hasVersion = rule.Keys.Any(name => string.Equals(name, "version", StringComparison.OrdinalIgnoreCase));
        try
        {
            var read = JsonSerializer.Deserialize<RuleMechanicDefinition>(JsonSerializer.Serialize(rule), GameplayConfig.Json);
            return read is null ? new(null, false, "That is not a rule mechanic.") : new(read, hasVersion, null);
        }
        catch (JsonException exception)
        {
            var path = exception.Path is { Length: > 2 } at && at.StartsWith("$.", StringComparison.Ordinal) ? at[2..] : "a field";
            return new(null, false, $"The rule could not be read: {path} has a value of the wrong kind. Read rule_mechanic_options for the kinds of values each field takes.");
        }
    }

    /// <summary>The rule written the same way every time, so the same rule always binds a confirmation the same.</summary>
    public static string Canonical(RuleMechanicDefinition rule) => JsonSerializer.Serialize(rule, GameplayConfig.Json);

    /// <summary>The name of a generated tool's rule in the tool's name: dashes as underscores (<c>giant-slayer</c> to <c>giant_slayer</c>).</summary>
    public static string ToolPart(string id) => (id ?? "").Replace('-', '_');

    public static string Shorten(string? text) => text is null ? "" : text.Length > 64 ? text[..64] + "..." : text;
}
