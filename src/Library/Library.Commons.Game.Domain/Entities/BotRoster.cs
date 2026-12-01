namespace Library.Commons.Game.Domain.Entities;

/// <summary>The bot snakes the manager knows (docs/BOTS.md), for a list of names a game server asked about.</summary>
/// <param name="Accounts">The account each name plays on, for the bots still playing. Case of the names does not matter.</param>
/// <param name="Retired">The names of bots whose career is over: no bot plays under one again.</param>
/// <param name="Looks">What the bots that wear something wear, by name (docs/COSMETICS.md).</param>
/// <param name="Skills">The ranks of the skills of the bots that have any, by name, as they travel (<c>aim:2,range:1</c>, docs/PROGRESSION.md).</param>
public sealed record BotRoster(IReadOnlyDictionary<string, Guid> Accounts, IReadOnlyCollection<string> Retired,
    IReadOnlyDictionary<string, PlayerLook>? Looks = null, IReadOnlyDictionary<string, string>? Skills = null);

/// <summary>
/// The cosmetics other players see on a snake: the ids of its skin and its glow, and in <see cref="Wears"/> the ids of what else it wears
/// (eyes, a trail, a burst), separated by commas; null for none (docs/COSMETICS.md). They change how the snake is drawn and nothing else:
/// no rule of the game reads them.
/// </summary>
public sealed record PlayerLook(string? Skin, string? Glow, string? Wears = null)
{
    /// <summary>The longest id taken; a longer one is dropped.</summary>
    public const int MaxIdLength = 64;

    /// <summary>The longest list of other ids taken; a longer one is dropped.</summary>
    public const int MaxWearsLength = 256;

    /// <summary>The look with what is not a usable id left out; null when nothing is left.</summary>
    public static PlayerLook? Of(string? skin, string? glow, string? wears = null)
    {
        static string? Usable(string? id, int longest) => string.IsNullOrWhiteSpace(id) || id.Length > longest ? null : id;
        var look = new PlayerLook(Usable(skin, MaxIdLength), Usable(glow, MaxIdLength), Usable(wears, MaxWearsLength));
        return look.Skin is null && look.Glow is null && look.Wears is null ? null : look;
    }
}
