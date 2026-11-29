namespace Domain.Game.Rules;

/// <summary>Tunable bot snakes: the computer players that keep a room alive. See docs/BOTS.md. Bound from the <c>BotConfiguration</c> section.</summary>
public sealed record BotOptions
{
    public const string SectionName = "BotConfiguration";

    /// <summary>Turns every bot off with one switch.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Snakes a room is filled up to, people and bots together: each person that joins takes the place of a bot.</summary>
    public int TargetSnakes { get; init; } = 8;

    /// <summary>The most bots a room holds, whatever <see cref="TargetSnakes"/> says.</summary>
    public int MaxBotsPerRoom { get; init; } = 8;

    /// <summary>Whether rooms joined by invite get bots too.</summary>
    public bool InPrivateRooms { get; init; }

    /// <summary>Seconds from one bot coming in to the next, so a room fills little by little and a dead bot is not back at once.</summary>
    public double SpawnIntervalSeconds { get; init; } = 4;

    /// <summary>Seconds the bots stay after the last person left (or died), so a player that comes back finds the room as it was.</summary>
    public double LingerSeconds { get; init; } = 60;

    /// <summary>Mass a bot keeps before it spends any on shots.</summary>
    public long MinScoreToShoot { get; init; } = 6;

    /// <summary>
    /// How likely the most aggressive bot is to shoot each time it decides with another snake lined up, 0 to 1. Calmer bots shoot
    /// less, in proportion. 0: bots never shoot.
    /// </summary>
    public double ShotChance { get; init; } = 0.1;

    /// <summary>Mass a bot keeps before it spends any on boosting.</summary>
    public long MinScoreToBoost { get; init; } = 15;

    /// <summary>The names bots play under. Left empty, the built-in ones are used.</summary>
    public List<string> Names { get; init; } = [];

    /// <summary>The names in force.</summary>
    public IReadOnlyList<string> NamesInForce() => Names.Count > 0 ? Names : BotNames.Default;

    /// <summary>Bots the room should hold with this many people in it.</summary>
    public int BotsWanted(int people) => Math.Clamp(TargetSnakes - people, 0, Math.Max(0, MaxBotsPerRoom));
}

/// <summary>The names bots play under when the settings give none.</summary>
public static class BotNames
{
    public static IReadOnlyList<string> Default { get; } =
    [
        "Noodle", "Sir Hiss", "Pixel", "Slinky", "Mamba Jr", "Wiggles", "Zigzag", "Biscuit", "Captain Coil", "Fang",
        "Pretzel", "Spaghetti", "Nibbler", "Twister", "Boa Bob", "Viper", "Cobra Kai", "Jelly", "Ramen", "Scales",
        "Hissy Fit", "Curly", "Danger Noodle", "Slither Sam", "Python Pete", "Loopy", "Ziggy", "Snek", "Rattle", "Mochi",
        "Udon", "Anaconda Ana", "Squiggle", "Turbo", "Pickle", "Basil", "Toffee", "Comet", "Pepper", "Wasabi"
    ];
}

/// <summary>
/// Tells bots from people. A bot has no connection, so the id a person's connection gives a player is made up for it, with a
/// prefix no connection id has.
/// </summary>
public static class BotIdentity
{
    private const string Prefix = "bot:";

    public static string NewId() => Prefix + Guid.NewGuid().ToString("N");

    public static bool IsBot(string? playerId) => playerId is not null && playerId.StartsWith(Prefix, StringComparison.Ordinal);
}
