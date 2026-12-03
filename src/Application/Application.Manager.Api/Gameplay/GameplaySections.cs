using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Application.Manager.Api.Gameplay;

/// <summary>
/// The settings groups of <see cref="GameplayConfig"/> that <see cref="GameSettings"/> describes (<c>snakeRules</c>, <c>massDamage</c>, ...), each with the
/// property that holds it. Found from the schema's keys, so a group registered in the domain is stored and kept here with no code of its own
/// (docs/research/CONFIG_ENGINE.md, 2.2).
/// </summary>
public static class GameplaySections
{
    /// <summary>One group: its name (the prefix of its keys) and the property of <see cref="GameplayConfig"/> that holds its record.</summary>
    public sealed record Section(string Name, PropertyInfo Property)
    {
        /// <summary>The group's record in <paramref name="config"/>, or a new one (the defaults) when it has none.</summary>
        public object ValueIn(GameplayConfig config) => Property.GetValue(config) ?? Activator.CreateInstance(Property.PropertyType)!;

        /// <summary>The group's record in <paramref name="config"/> as JSON, the way the config is written.</summary>
        public string Serialize(GameplayConfig config) => JsonSerializer.Serialize(ValueIn(config), Property.PropertyType, Compact);

        /// <summary>A group's record read from JSON; null when the text is not one.</summary>
        public object? Deserialize(string json)
        {
            try
            {
                return JsonSerializer.Deserialize(json, Property.PropertyType, Compact);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>A copy of <paramref name="config"/> with <paramref name="value"/> as this group.</summary>
        public GameplayConfig With(GameplayConfig config, object value)
        {
            var copy = config with { };
            Property.SetValue(copy, value);
            return copy;
        }
    }

    private static readonly JsonSerializerOptions Compact = new(GameplayConfig.Json) { WriteIndented = false };

    /// <summary>Every group, in the order the schema lists them.</summary>
    public static IReadOnlyList<Section> All { get; } = GameSettings.Schema
        .Select(setting => setting.Key[..setting.Key.IndexOf('.', StringComparison.Ordinal)])
        .Distinct(StringComparer.Ordinal)
        .Select(name => new Section(name, typeof(GameplayConfig).GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                                          ?? throw new InvalidOperationException($"GameplayConfig has no property for the settings group {name}.")))
        .ToArray();

    /// <summary>
    /// The groups with a setting only the owner may see (<c>botCareer</c>): left out, whole, of every config handed to anyone else (the admin page of a
    /// plain admin, the game servers), and never changed by a whole-config save of anyone else.
    /// </summary>
    public static IReadOnlyList<Section> OwnerOnly { get; } = All
        .Where(section => GameSettings.Schema.Any(setting => setting.OwnerOnly && setting.Key.StartsWith(section.Name + ".", StringComparison.Ordinal)))
        .ToArray();

    /// <summary><paramref name="document"/> as JSON, the way the config is written, with the <see cref="OwnerOnly"/> groups left out of its config.</summary>
    public static JsonNode WithoutOwnerOnly(GameplayDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var node = JsonSerializer.SerializeToNode(document, GameplayConfig.Json)!;
        if (node["config"] is JsonObject config) Strip(config);
        return node;
    }

    /// <summary><paramref name="config"/> as JSON, the way it is written, with the <see cref="OwnerOnly"/> groups left out.</summary>
    public static JsonNode WithoutOwnerOnly(GameplayConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var node = JsonSerializer.SerializeToNode(config, GameplayConfig.Json)!;
        if (node is JsonObject json) Strip(json);
        return node;
    }

    private static void Strip(JsonObject config)
    {
        foreach (var section in OwnerOnly)
        {
            var name = config.Select(property => property.Key).FirstOrDefault(key => string.Equals(key, section.Name, StringComparison.OrdinalIgnoreCase));
            if (name is not null) config.Remove(name);
        }
    }

    /// <summary><paramref name="config"/> with each group in <paramref name="keep"/> taken from <paramref name="from"/>.</summary>
    public static GameplayConfig Keep(GameplayConfig config, GameplayConfig from, IEnumerable<Section> keep)
        => keep.Aggregate(config, (changed, section) => section.With(changed, section.ValueIn(from)));
}
