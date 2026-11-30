using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Rules;

/// <summary>
/// The bots the host of a private room asked for (docs/BOTS.md). Unlike the bots that fill a public room, which pass for people, these
/// play openly as bots: their name is <see cref="NamePrefix"/> and a name of the pool (<c>BOT_luca_07</c>), and that name is all that
/// tells them. They have no account, so no stats, achievements, coins or experience, and they are on no score board. Nobody else may
/// play under a name that starts with the prefix (<see cref="PersonName"/>), so it cannot be faked.
/// </summary>
public static class OpenBots
{
    /// <summary>What the name of an open bot starts with, and the name of nobody else.</summary>
    public const string NamePrefix = "BOT_";

    /// <summary>The name an open bot plays under, from a name of the pool.</summary>
    public static string NameFor(string name) => NamePrefix + name;

    /// <summary>Whether the name is one of an open bot: it starts with <see cref="NamePrefix"/>, whatever its case.</summary>
    public static bool HasName(string? name) => name is not null && name.TrimStart().StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The name a person plays under: the nickname it gave, with any <see cref="NamePrefix"/> taken off the front, so no person passes for an
    /// open bot; <c>player</c> when nothing is left.
    /// </summary>
    public static string PersonName(string nickname)
    {
        if (!HasName(nickname)) return nickname;
        var name = nickname.Trim();
        while (HasName(name)) name = name.TrimStart()[NamePrefix.Length..].Trim();
        return name.Length > 0 ? name : "player";
    }

    /// <summary>A bot that plays openly as one: a bot (<see cref="BotIdentity"/>) under an open bot's name.</summary>
    public static bool IsOpenBot(IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return BotIdentity.IsBot(player.Id) && HasName(player.Name);
    }

    /// <summary>The bots the host of the room asked for: none in a public room, whatever its gameplay says.</summary>
    public static int Asked(IRoom room)
    {
        ArgumentNullException.ThrowIfNull(room);
        return room.IsPrivate ? Math.Max(0, room.GameplayOf().Bots) : 0;
    }

    /// <summary>
    /// How many open bots the room holds with this many people in it: as many as asked, but never so many that the room holds more snakes
    /// than its <paramref name="capacity"/>, the host counted even while away. A person that comes in takes the place of a bot only then.
    /// </summary>
    /// <param name="capacity">The most people the room takes; zero or less when it has no limit.</param>
    public static int Wanted(int asked, int people, int capacity)
        => capacity <= 0 ? Math.Max(0, asked) : Math.Clamp(capacity - Math.Max(1, people), 0, Math.Max(0, asked));
}
