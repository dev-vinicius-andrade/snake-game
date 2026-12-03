using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Domain.Game.Rules;

namespace Application.Manager.Api.Gameplay;

/// <summary>
/// Rule mechanics in plain words (docs/RULE_MECHANICS.md): a new rule, what changed in one, a status, an effect, and the reasons one is refused as
/// <c>path: message</c>. The change log, the MCP summaries and the routes all say it so. No rule lives here: those are in <see cref="RuleMechanicRules"/>.
/// </summary>
public static class RuleMechanicWords
{
    /// <summary>The reasons the rules would be refused, as <c>path: message</c> (<c>when: ...</c>, <c>effects[0].seconds: ...</c>); a reason about the list is the message alone.</summary>
    public static IReadOnlyList<string> Problems(IEnumerable<RuleMechanicError> errors, string? id)
        => errors.Select(error =>
            {
                var own = string.IsNullOrEmpty(error.RuleId) || string.Equals(error.RuleId, id, StringComparison.OrdinalIgnoreCase);
                if (!own) return error.Describe();
                return string.IsNullOrEmpty(error.Field) ? error.Message : $"{error.Field}: {error.Message}";
            })
            .Distinct()
            .ToList();

    public static string StatusMeaning(RuleMechanicStatus status, string id) => status switch
    {
        RuleMechanicStatus.Off => "a draft, it runs nowhere",
        RuleMechanicStatus.Trial => $"it runs only in rooms where it is switched on (rule:{id})",
        _ => "it runs in every room unless a room switches it off",
    };

    /// <summary>A rule that is new, in lines: its name and status, its trigger and condition, its pace, and each effect.</summary>
    public static List<string> DescribeNew(RuleMechanicDefinition rule)
    {
        var lines = new List<string>
        {
            $"New rule mechanic '{rule.NameIn("en")}' (id {rule.Id}), status {rule.Status}: {StatusMeaning(rule.Status, rule.Id)}.",
            $"When: {Trigger(rule)}, {(string.IsNullOrWhiteSpace(rule.When) ? "always" : $"if {rule.When}")}; chance {N(rule.Chance)}, cooldown {N(rule.CooldownSeconds)} s, "
            + $"at most {rule.MostPerLife} a life.",
        };
        lines.AddRange((rule.Effects ?? []).Select((effect, index) => $"Effect {index + 1}: {Effect(effect)}."));
        return lines;
    }

    /// <summary>What differs between two versions of one rule, old to new for each field; empty when they say the same. The version is not a change.</summary>
    public static List<string> Differences(RuleMechanicDefinition before, RuleMechanicDefinition after)
    {
        var lines = new List<string>();
        var old = (JsonObject)JsonSerializer.SerializeToNode(before, GameplayConfig.Json)!;
        var now = (JsonObject)JsonSerializer.SerializeToNode(after, GameplayConfig.Json)!;
        var names = now.Select(pair => pair.Key).Concat(old.Select(pair => pair.Key)).Distinct().Where(name => name is not ("effects" or "id" or "version"));
        foreach (var name in names)
        {
            var was = Text(old[name]);
            var is_ = Text(now[name]);
            if (was != is_) lines.Add($"Rule '{after.Id}': {name} from {was} to {is_}.");
        }
        var oldEffects = before.Effects ?? [];
        var newEffects = after.Effects ?? [];
        for (var index = 0; index < Math.Max(oldEffects.Count, newEffects.Count); index++)
        {
            if (index >= oldEffects.Count) lines.Add($"Rule '{after.Id}': effect {index + 1} added: {Effect(newEffects[index])}.");
            else if (index >= newEffects.Count) lines.Add($"Rule '{after.Id}': effect {index + 1} removed: {Effect(oldEffects[index])}.");
            else if (Effect(oldEffects[index]) != Effect(newEffects[index]))
                lines.Add($"Rule '{after.Id}': effect {index + 1} from {Effect(oldEffects[index])} to {Effect(newEffects[index])}.");
        }
        return lines;
    }

    /// <summary>A change of status, in lines.</summary>
    public static List<string> StatusChange(RuleMechanicDefinition rule, RuleMechanicStatus status)
    {
        var meaning = StatusMeaning(status, rule.Id);
        var lines = new List<string> { $"Rule '{rule.Id}': status from {rule.Status} to {status}.", $"{char.ToUpperInvariant(meaning[0])}{meaning[1..]}." };
        if (rule.Status == RuleMechanicStatus.Live && status != RuleMechanicStatus.Live) lines.Add("It stops at once in the rooms where it ran for everyone.");
        return lines;
    }

    /// <summary>A deletion, in lines.</summary>
    public static List<string> Deletion(RuleMechanicDefinition rule) =>
    [
        $"Delete rule mechanic '{rule.NameIn("en")}' (id {rule.Id}), status {rule.Status}, trigger {rule.Trigger}, with its {(rule.Effects ?? []).Count} effect(s).",
        rule.Enabled ? "It stops at once where it runs. This cannot be undone: the rule is gone." : "This cannot be undone: the rule is gone.",
    ];

    /// <summary>One effect in plain words, without a number in front: what, on whom, and each field it reads.</summary>
    public static string Effect(RuleMechanicEffect effect)
    {
        var parts = new List<string>();
        if (effect.Effect == RuleEffectKind.PowerUp) parts.Add($"kind {effect.Kind ?? "none"}");
        parts.AddRange(RuleMechanicRules.FieldsOf(effect.Effect)
            .Select(field => (field.Name, Text: RuleMechanicRules.TextOf(effect, field.Name)))
            .Where(field => field.Text is not null)
            .Select(field => $"{field.Name} {field.Text}"));
        if (effect.Effect == RuleEffectKind.TakeMass) parts.Add(effect.CanKill ? "can kill" : "never kills");
        if (effect.Effect == RuleEffectKind.Strike) parts.Add(effect.HeadsToo ? "heads too" : "body only");
        return $"{effect.Effect} on {effect.Target}{(parts.Count > 0 ? ", " + string.Join(", ", parts) : "")}";
    }

    private static string Trigger(RuleMechanicDefinition rule)
        => rule.Trigger == RuleTrigger.Tick && rule.EverySeconds is { } every ? $"Tick every {N(every)} s" : rule.Trigger.ToString();

    private static string Text(JsonNode? node) => node is null ? "nothing" : node is JsonValue value && value.TryGetValue<string>(out var text) ? $"\"{text}\"" : node.ToJsonString();

    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
