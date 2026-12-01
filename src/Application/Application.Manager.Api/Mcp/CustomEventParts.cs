using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Domain.Game.Rules;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// The parts of the custom event tools that are not a rule: reading a recipe an assistant wrote (and refusing a field it does not know instead of
/// ignoring it), and saying a recipe, or what changed in one, in plain words. Every rule stays in <see cref="CustomEventRules"/> and
/// <see cref="Application.Manager.Api.Gameplay.CustomEventsAdmin"/>.
/// </summary>
public static class CustomEventParts
{
    private static readonly string[] RecipeFields = FieldsOf(typeof(CustomEventDefinition));
    private static readonly string[] EffectFields = FieldsOf(typeof(CustomEventEffect));

    /// <summary>The names a recipe may have, as the admin page writes them.</summary>
    public static IReadOnlyList<string> RecipeFieldNames => RecipeFields;

    /// <summary>The names an effect may have.</summary>
    public static IReadOnlyList<string> EffectFieldNames => EffectFields;

    private static string[] FieldsOf(Type type)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanWrite && property.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name))
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>The recipe the assistant wrote, or why it cannot be read. A name that is not a field of a recipe (or of an effect) is refused, never dropped.</summary>
    public static (CustomEventDefinition? Recipe, string? Error) Parse(IReadOnlyDictionary<string, JsonElement>? recipe)
    {
        if (recipe is null || recipe.Count == 0) return (null, "No recipe was given. Read custom_event_options for what a recipe is made of.");
        var unknown = recipe.Keys.Where(name => !RecipeFields.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unknown.Count > 0)
            return (null, $"A recipe has no field {string.Join(", ", unknown.Select(name => $"'{Shorten(name)}'"))}. Its fields are: {string.Join(", ", RecipeFields)}.");
        if (recipe.TryGetValue(recipe.Keys.FirstOrDefault(name => string.Equals(name, "effects", StringComparison.OrdinalIgnoreCase)) ?? "", out var effects))
        {
            if (effects.ValueKind != JsonValueKind.Array) return (null, "The effects of a recipe are a list, each one an object with a block.");
            foreach (var effect in effects.EnumerateArray())
            {
                if (effect.ValueKind != JsonValueKind.Object) return (null, "Each effect of a recipe is an object with a block (Strikes, FoodRain or AreaEffect).");
                var wrong = effect.EnumerateObject().Select(property => property.Name).Where(name => !EffectFields.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
                if (wrong.Count > 0)
                    return (null, $"An effect has no field {string.Join(", ", wrong.Select(name => $"'{Shorten(name)}'"))}. Its fields are: {string.Join(", ", EffectFields)}.");
            }
        }
        try
        {
            var read = JsonSerializer.Deserialize<CustomEventDefinition>(JsonSerializer.Serialize(recipe), GameplayConfig.Json);
            return read is null ? (null, "That is not a custom event.") : (read, null);
        }
        catch (JsonException exception)
        {
            var reason = exception.Message;
            var cut = reason.IndexOf(" | ", StringComparison.Ordinal);
            if (cut >= 0) reason = reason[..cut];
            return (null, $"The recipe could not be read: {reason.TrimEnd('.')}. Read custom_event_options for the kinds of values each field takes.");
        }
    }

    /// <summary>The recipe written the same way every time, so the same recipe always binds a confirm token the same.</summary>
    public static string Canonical(CustomEventDefinition recipe) => JsonSerializer.Serialize(recipe, GameplayConfig.Json);

    // A new event

    /// <summary>A recipe that is new, in lines: its name, status, where, when, looks, and each effect.</summary>
    public static List<string> DescribeNew(CustomEventDefinition recipe)
    {
        var lines = new List<string>
        {
            $"New custom event '{recipe.NameEn}' (id {recipe.Id}), status {recipe.Status}: {StatusMeaning(recipe.Status)}.",
            $"Where: {Where(recipe)}.",
            $"When: every {N(recipe.MinIntervalSeconds)} to {N(recipe.MaxIntervalSeconds)} seconds when at least {N(recipe.MinPlayers)} {(recipe.MinPlayers == 1 ? "snake is" : "snakes are")} playing; "
            + $"shown {N(recipe.WarningSeconds)} seconds ahead, then on for {N(recipe.DurationSeconds)} seconds.",
            $"Looks: icon {recipe.Icon}, colour {recipe.Colour}, sound {recipe.Sound}, banner \"{(string.IsNullOrWhiteSpace(recipe.TextEn) ? recipe.NameEn : recipe.TextEn)}\".",
        };
        lines.AddRange((recipe.Effects ?? []).Select((effect, index) => $"Effect {index + 1}: {Effect(effect)}."));
        lines.Add(CostLine(recipe));
        return lines;
    }

    // A changed event

    /// <summary>What differs between two recipes of one id, old to new for each field; empty when they say the same.</summary>
    public static List<string> Differences(CustomEventDefinition before, CustomEventDefinition after)
    {
        var lines = new List<string>();
        var old = (JsonObject)JsonSerializer.SerializeToNode(before, GameplayConfig.Json)!;
        var now = (JsonObject)JsonSerializer.SerializeToNode(after, GameplayConfig.Json)!;
        var names = now.Select(pair => pair.Key).Concat(old.Select(pair => pair.Key)).Distinct().Where(name => name != "effects" && name != "id");
        foreach (var name in names)
        {
            var was = old[name];
            var is_ = now[name];
            if (Text(was) != Text(is_)) lines.Add($"Event '{after.Id}': {name} from {Text(was)} to {Text(is_)}.");
        }
        var oldEffects = before.Effects ?? [];
        var newEffects = after.Effects ?? [];
        for (var index = 0; index < Math.Max(oldEffects.Count, newEffects.Count); index++)
        {
            if (index >= oldEffects.Count) lines.Add($"Event '{after.Id}': effect {index + 1} added: {Effect(newEffects[index])}.");
            else if (index >= newEffects.Count) lines.Add($"Event '{after.Id}': effect {index + 1} removed: {Effect(oldEffects[index])}.");
            else if (JsonSerializer.Serialize(oldEffects[index]) != JsonSerializer.Serialize(newEffects[index]))
                lines.Add($"Event '{after.Id}': effect {index + 1} changed from {Effect(oldEffects[index])} to {Effect(newEffects[index])}.");
        }
        if (lines.Count > 0) lines.Add(CostLine(after));
        return lines;
    }

    public static string StatusMeaning(CustomEventStatus status) => status switch
    {
        CustomEventStatus.Off => "a draft, it runs nowhere",
        CustomEventStatus.Trial => "it runs only in rooms where it is switched on",
        _ => "it runs in every room where world events run",
    };

    public static string CostLine(CustomEventDefinition recipe)
    {
        var cost = CustomEventRules.CostOf(recipe);
        return $"Cost: at most {N(cost.Objects)} strikes alive at once, about {N(cost.SnapshotBytes)} bytes more in each snapshot, danger {N(cost.Danger)} (mass it can take in its worst second).";
    }

    private static string Where(CustomEventDefinition recipe) => recipe.Place switch
    {
        CustomEventPlace.Map => "the whole map",
        CustomEventPlace.AroundSnake => $"a circle of radius {N(recipe.Radius)} around a random living snake's head, taken when it begins",
        _ => $"a circle of radius {N(recipe.Radius)} at a random spot of the room",
    };

    /// <summary>One effect in plain words, without a number in front.</summary>
    public static string Effect(CustomEventEffect effect)
    {
        var span = $"from second {N(effect.FromSecond)} to {(effect.ToSecond is { } to ? "second " + N(to) : "the end of the event")}";
        return effect.Block switch
        {
            CustomEventBlock.FoodRain => $"food rain, {N(effect.PerSecond)} foods a second, each worth {N(effect.ValueFactor)}, {span}",
            CustomEventBlock.AreaEffect => $"area effect, {effect.Effect ?? "no effect"}{(effect.Amount != 0 ? " " + N(effect.Amount) : "")} for snakes inside, {span}",
            _ => $"{N(effect.Count)} {effect.Look.ToString().ToLowerInvariant()} strikes of radius {N(effect.StrikeRadius)}, each marked {N(effect.WarningMilliseconds)} ms ahead, "
                 + $"{N(effect.AimedShare * 100)}% aimed near a head, {(effect.HeadsToo ? "heads too" : "body only")}, {span}",
        };
    }

    private static string Text(JsonNode? node) => node is null ? "nothing" : node is JsonValue value && value.TryGetValue<string>(out var text) ? $"\"{text}\"" : node.ToJsonString();

    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Shorten(string text) => text.Length > 40 ? text[..40] + "..." : text;
}
