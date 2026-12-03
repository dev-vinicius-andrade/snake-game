namespace Library.Commons.Game.Domain.Entities;

/// <summary>
/// What a room does with one feature of the gameplay. <see cref="Inherit"/> is what the administrator set for every room; the others
/// are what whoever made the room picked: switch it off, or have it on with its default numbers made gentler or harsher.
/// </summary>
public enum FeaturePreset
{
    Inherit = 0,
    Off = 1,
    Calm = 2,
    Normal = 3,
    Wild = 4
}

/// <summary>What a room is played as: the normal game, or survival against a swarm (docs/SURVIVAL_MODE.md).</summary>
public enum GameMode
{
    Normal = 0,
    Survival = 1
}

/// <summary>
/// The gameplay choices of one room, over the default every room inherits. Perks and prizes only know off and on (anything but
/// off); the world events (lightning, meteors, turret, zone, vault) also have calm and wild. On top of the presets, a room can switch single
/// things the administrator made (<see cref="Toggles"/>): a perk, a prize, a reward or a world event, by kind and id.
/// </summary>
public sealed record RoomGameplay
{
    /// <summary>The names of the features, as they are written in the wire form (<see cref="ToMap"/>).</summary>
    public static IReadOnlyList<string> Features { get; } = ["perks", "prizes", "lightning", "meteors", "turret", "zone", "vault"];

    /// <summary>The room that changes nothing.</summary>
    public static RoomGameplay Default { get; } = new();

    public FeaturePreset Perks { get; init; }
    public FeaturePreset Prizes { get; init; }
    public FeaturePreset Lightning { get; init; }
    public FeaturePreset Meteors { get; init; }
    public FeaturePreset Turret { get; init; }
    public FeaturePreset Zone { get; init; }
    public FeaturePreset Vault { get; init; }

    /// <summary>The wire name of <see cref="Bots"/>: the number, as text.</summary>
    public const string BotsKey = "bots";

    /// <summary>The wire name of <see cref="BotDifficulty"/>: <c>easy</c>, <c>normal</c> or <c>hard</c>.</summary>
    public const string BotDifficultyKey = "botDifficulty";

    /// <summary>The most bots a room can ask for; the game server also keeps them under the capacity of the room.</summary>
    public const int MaxBots = 63;

    /// <summary>
    /// How many bots the host of a private room asked for: they play openly as bots, under names that start with <c>BOT_</c>, and are
    /// in that room only (docs/BOTS.md). 0, the default: none, and the room has bots only as the server's settings say.
    /// </summary>
    public int Bots { get => IsSurvival ? 0 : _bots; init => _bots = value; }

    private readonly int _bots;

    /// <summary>The wire name of <see cref="Mode"/>: <c>survival</c>, left out for the normal game.</summary>
    public const string ModeKey = "mode";

    /// <summary>
    /// What the room is played as. A survival room (docs/SURVIVAL_MODE.md) has no bot snakes of any kind: <see cref="Bots"/> is none
    /// there, whatever was asked.
    /// </summary>
    public GameMode Mode { get; init; }

    /// <summary>A room of survival against a swarm.</summary>
    public bool IsSurvival => Mode == GameMode.Survival;

    /// <summary>How good those bots are. Means nothing without <see cref="Bots"/>.</summary>
    public BotDifficulty BotDifficulty { get; init; }

    /// <summary>The wire name of <see cref="Skills"/>: the cap, as text (<c>0.5</c>, or <c>0</c> for a room where skills do not count).</summary>
    public const string SkillsKey = "skills";

    /// <summary>
    /// How much the skills of the accounts count in the room (docs/PROGRESSION.md): 1, the default, in full, in every room, open ones
    /// too; down to 0, not at all, which the host of a private room may choose so everyone plays as a guest does. Everything a skill
    /// gives is scaled by it.
    /// </summary>
    public double Skills { get; init; } = 1;

    /// <summary>The kinds of thing a room can switch, as the first part of a toggle key (<c>perk:magnet</c>); <c>rule</c> is a rule mechanic.</summary>
    public static IReadOnlyList<string> ToggleKinds { get; } = ["perk", "prize", "reward", "event", "rule"];

    /// <summary>
    /// What the room switched on (true) or off (false), by <c>kind:id</c>. A thing that is not here follows the default, so a room can
    /// only choose among what the administrator defined; an id that does not exist does nothing.
    /// </summary>
    public IReadOnlyDictionary<string, bool> Toggles { get; init; } = new Dictionary<string, bool>();

    public static string ToggleKey(string kind, string id) => $"{kind}:{id}";

    /// <summary>The room's own choice for one thing, or null when it follows the default.</summary>
    public bool? ToggleOf(string kind, string id) => Toggles.TryGetValue(ToggleKey(kind, id), out var on) ? on : null;

    /// <summary>The same choices with one thing switched on, off, or (null) back to the default.</summary>
    public RoomGameplay WithToggle(string kind, string id, bool? on)
    {
        var next = new Dictionary<string, bool>(Toggles);
        if (on is { } value) next[ToggleKey(kind, id)] = value;
        else next.Remove(ToggleKey(kind, id));
        return this with { Toggles = next };
    }

    /// <summary>True when the room changes nothing: it is just the default.</summary>
    public bool IsDefault => Mode == GameMode.Normal && Toggles.Count == 0 && Bots <= 0 && SkillCap >= 1 && Features.All(feature => PresetOf(feature) == FeaturePreset.Inherit);

    /// <summary>The difficulty that counts: none without bots.</summary>
    private BotDifficulty DifficultyInForce => Bots > 0 ? BotDifficulty : BotDifficulty.Normal;

    /// <summary>The cap that counts: 0 to 1, in hundredths.</summary>
    private double SkillCap => CapOf(Skills);

    private static double CapOf(double value) => double.IsNaN(value) ? 1 : Math.Round(Math.Clamp(value, 0, 1), 2);

    public bool Equals(RoomGameplay? other)
        => other is not null && Mode == other.Mode && Perks == other.Perks && Prizes == other.Prizes && Lightning == other.Lightning && Meteors == other.Meteors
           && Turret == other.Turret && Zone == other.Zone && Vault == other.Vault && Math.Max(0, Bots) == Math.Max(0, other.Bots)
           && DifficultyInForce == other.DifficultyInForce && SkillCap == other.SkillCap && Toggles.Count == other.Toggles.Count
           && Toggles.All(pair => other.Toggles.TryGetValue(pair.Key, out var on) && on == pair.Value);

    public override int GetHashCode()
        => HashCode.Combine(HashCode.Combine(Perks, Prizes, Lightning, Meteors, Turret, Zone, Vault, Toggles.Count), Math.Max(0, Bots), DifficultyInForce, SkillCap, Mode);

    public bool PerksOff => Perks == FeaturePreset.Off;

    public bool PrizesOff => Prizes == FeaturePreset.Off;

    public FeaturePreset PresetOf(string feature) => feature switch
    {
        "perks" => Perks,
        "prizes" => Prizes,
        "lightning" => Lightning,
        "meteors" => Meteors,
        "turret" => Turret,
        "zone" => Zone,
        "vault" => Vault,
        _ => FeaturePreset.Inherit
    };

    /// <summary>
    /// The wire form: every feature, with its preset in lower case, then each toggle as <c>kind:id</c> to <c>on</c> or <c>off</c>, and the
    /// bots (<see cref="BotsKey"/>, <see cref="BotDifficultyKey"/>) when there are any, and how much skills count (<see cref="SkillsKey"/>) when it is less than in full.
    /// </summary>
    public IReadOnlyDictionary<string, string> ToMap()
    {
        var map = Features.ToDictionary(feature => feature, feature => PresetOf(feature).ToString().ToLowerInvariant());
        foreach (var (key, on) in Toggles) map[key] = on ? "on" : "off";
        if (IsSurvival) map[ModeKey] = "survival";
        if (SkillCap < 1) map[SkillsKey] = SkillCap.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (Bots <= 0) return map;
        map[BotsKey] = Bots.ToString(System.Globalization.CultureInfo.InvariantCulture);
        map[BotDifficultyKey] = BotDifficulty.ToString().ToLowerInvariant();
        return map;
    }

    /// <summary>Reads the wire form. Names and presets it does not know are ignored, so a newer client never breaks an older server.</summary>
    public static RoomGameplay FromMap(IReadOnlyDictionary<string, string>? map)
    {
        if (map is null) return new RoomGameplay();
        FeaturePreset Read(string feature)
        {
            var entry = map.FirstOrDefault(pair => string.Equals(pair.Key, feature, StringComparison.OrdinalIgnoreCase));
            return entry.Value is not null && Enum.TryParse<FeaturePreset>(entry.Value, ignoreCase: true, out var preset) && Enum.IsDefined(preset)
                ? preset
                : FeaturePreset.Inherit;
        }
        var mode = ReadMode(map);
        var bots = mode == GameMode.Survival ? 0 : ReadBots(map);
        return new RoomGameplay
        {
            Mode = mode,
            Perks = Read("perks"), Prizes = Read("prizes"), Lightning = Read("lightning"),
            Meteors = Read("meteors"), Turret = Read("turret"), Zone = Read("zone"), Vault = Read("vault"),
            Toggles = ReadToggles(map),
            Bots = bots,
            Skills = ReadSkills(map),
            BotDifficulty = bots > 0 ? ReadDifficulty(map) : BotDifficulty.Normal
        };
    }

    private static string? ValueOf(IReadOnlyDictionary<string, string> map, string key)
        => map.FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>Survival by its name, any case; anything else, or nothing, is the normal game.</summary>
    private static GameMode ReadMode(IReadOnlyDictionary<string, string> map)
        => string.Equals(ValueOf(map, ModeKey)?.Trim(), "survival", StringComparison.OrdinalIgnoreCase) ? GameMode.Survival : GameMode.Normal;

    /// <summary>A whole number from 0 to <see cref="MaxBots"/>; anything else is none.</summary>
    private static int ReadBots(IReadOnlyDictionary<string, string> map)
        => int.TryParse(ValueOf(map, BotsKey)?.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var bots)
            ? Math.Clamp(bots, 0, MaxBots)
            : 0;

    /// <summary>A number from 0 to 1, in hundredths; a room that says nothing, or nothing that can be read, counts skills in full.</summary>
    private static double ReadSkills(IReadOnlyDictionary<string, string> map)
        => double.TryParse(ValueOf(map, SkillsKey)?.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cap)
            ? CapOf(cap)
            : 1;

    /// <summary>The difficulty by its name, any case; anything else is <see cref="BotDifficulty.Normal"/>.</summary>
    private static BotDifficulty ReadDifficulty(IReadOnlyDictionary<string, string> map)
    {
        var value = ValueOf(map, BotDifficultyKey)?.Trim();
        return Enum.GetValues<BotDifficulty>().FirstOrDefault(difficulty => string.Equals(difficulty.ToString(), value, StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, bool> ReadToggles(IReadOnlyDictionary<string, string> map)
    {
        var toggles = new Dictionary<string, bool>();
        foreach (var (key, value) in map)
        {
            var split = key.IndexOf(':');
            if (split <= 0 || split == key.Length - 1) continue;
            var kind = ToggleKinds.FirstOrDefault(known => string.Equals(known, key[..split], StringComparison.OrdinalIgnoreCase));
            var on = value?.Trim().ToLowerInvariant() switch { "on" => true, "off" => false, _ => (bool?)null };
            if (kind is not null && on is { } choice) toggles[ToggleKey(kind, key[(split + 1)..])] = choice;
        }
        return toggles;
    }
}

public static class RoomGameplayExtensions
{
    /// <summary>The gameplay of a room, the default when there is no room or it has none set.</summary>
    public static RoomGameplay GameplayOf(this Library.Commons.Game.Domain.Interfaces.Entities.IRoom? room) => room?.Gameplay ?? RoomGameplay.Default;
}
