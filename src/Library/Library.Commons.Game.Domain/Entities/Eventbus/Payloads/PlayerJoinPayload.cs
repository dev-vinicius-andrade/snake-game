namespace Library.Commons.Game.Domain.Entities.Eventbus.Payloads;

public class PlayerJoinPayload
{
    public string Id { get; set; } = null!;
    public string Nickname { get; set; } = null!;
    public Guid? RoomId { get; set; }
    /// <summary>The account of a signed-in player (the manager checked its token); null for a guest. <see cref="Nickname"/> is then its display name.</summary>
    public Guid? AccountId { get; set; }
    /// <summary>The ids of the skin and the glow the account wears (docs/COSMETICS.md); null for none, and for a guest.</summary>
    public string? Skin { get; set; }
    public string? Glow { get; set; }
    /// <summary>The ids of what else the account wears that others see (eyes, a trail, a burst), separated by commas; null for none.</summary>
    public string? Wears { get; set; }
    /// <summary>
    /// The ranks of the skills of the account (docs/PROGRESSION.md), as <c>aim:2,range:1</c>; null for none, and for a guest. A game server
    /// that does not know it ignores it.
    /// </summary>
    public string? Skills { get; set; }
}