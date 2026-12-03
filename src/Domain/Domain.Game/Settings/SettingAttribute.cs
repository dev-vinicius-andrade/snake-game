namespace Domain.Game.Settings;

/// <summary>When a changed setting takes effect (docs/research/CONFIG_ENGINE.md, 2.1).</summary>
public enum SettingApplies
{
    /// <summary>On the next tick of every running room.</summary>
    Live,

    /// <summary>For each snake from its next life.</summary>
    NextLife,

    /// <summary>For rooms opened after the change.</summary>
    NewRooms,

    /// <summary>When the game servers restart.</summary>
    Restart
}

/// <summary>
/// Describes one tunable property of a settings record: the schema the admin page and the MCP read is built from these
/// (<see cref="GameSettings.Schema"/>). Ranges are checked on every change; <see cref="double.NaN"/> means not set.
/// </summary>
/// <param name="label">A short English name for the setting.</param>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class SettingAttribute(string label) : Attribute
{
    /// <summary>A short English name for the setting.</summary>
    public string Label { get; } = label;

    /// <summary>Where the setting is listed: one of <see cref="SettingCategories.All"/>. Required.</summary>
    public string Category { get; set; } = "";

    /// <summary>A sentence or two on what the setting does.</summary>
    public string Description { get; set; } = "";

    /// <summary>The least value allowed; NaN when there is none.</summary>
    public double Min { get; set; } = double.NaN;

    /// <summary>The largest value allowed; NaN when there is none.</summary>
    public double Max { get; set; } = double.NaN;

    /// <summary>How finely an editor moves the value; NaN when not set. Not enforced.</summary>
    public double Step { get; set; } = double.NaN;

    /// <summary>One of <see cref="SettingUnits"/>, or empty.</summary>
    public string Unit { get; set; } = "";

    /// <summary>When a change takes effect.</summary>
    public SettingApplies Applies { get; set; } = SettingApplies.Live;

    /// <summary>Shown in a collapsed Advanced group.</summary>
    public bool Advanced { get; set; }

    /// <summary>Shown to and changed by the owner only.</summary>
    public bool OwnerOnly { get; set; }
}

/// <summary>The categories settings are listed under, in the order they are shown.</summary>
public static class SettingCategories
{
    public const string Movement = "Movement";
    public const string Size = "Size";
    public const string Boost = "Boost";
    public const string Shots = "Shots";
    public const string Damage = "Damage";
    public const string Healing = "Healing";
    public const string Food = "Food";
    public const string RoomsAndMap = "Rooms and map";
    public const string Spawn = "Spawn";
    public const string WorldEvents = "World events";
    public const string Perks = "Perks";
    public const string Bots = "Bots";
    public const string Survival = "Survival";
    public const string Progression = "Progression";
    public const string Coins = "Coins";
    public const string KeptLives = "Kept lives";

    /// <summary>Every category, in the order they are shown.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Movement, Size, Boost, Shots, Damage, Healing, Food, RoomsAndMap, Spawn, WorldEvents, Perks, Bots, Survival, Progression, Coins, KeptLives
    ];
}

/// <summary>The units a setting's value can be in.</summary>
public static class SettingUnits
{
    public const string Mass = "mass";
    public const string Share = "share";
    public const string Milliseconds = "ms";
    public const string Seconds = "s";
    public const string DegreesPerSecond = "deg/s";
    public const string WorldUnits = "units";
    public const string Times = "x";
    public const string Count = "count";
    public const string Minutes = "min";
    public const string Hours = "h";
    public const string Percent = "%";
    public const string Experience = "xp";
    public const string Coins = "coins";
    public const string Degrees = "deg";
    public const string Radians = "rad";
}
