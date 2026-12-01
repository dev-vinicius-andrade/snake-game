namespace Library.Commons.Game.Domain.Entities;

/// <summary>
/// A vault standing in a room, in the open: it does not move or fire. Snakes shoot it open; the one that lands the last shot gets the
/// prize, and every one that damaged it a share of its pot. Only one at a time. Changed only by the game loop of its room.
/// </summary>
public sealed class WorldVault
{
    public Guid Id { get; init; }

    /// <summary>The middle of it, in world units.</summary>
    public double X { get; init; }
    public double Y { get; init; }

    /// <summary>Side of its square, in world units.</summary>
    public double Size { get; init; }

    /// <summary>Hit points left: every shot takes one.</summary>
    public int Hp { get; set; }
    public int MaxHp { get; init; }

    /// <summary>When it goes if nobody opens it.</summary>
    public DateTimeOffset EndsAt { get; init; }

    /// <summary>Mass shared, when it opens, among the snakes that damaged it, in proportion to the damage each did.</summary>
    public long PotMass { get; init; }

    /// <summary>How many foods opening it counts for toward the perks of the snake that lands the last shot.</summary>
    public int FoodsCredit { get; init; }

    /// <summary>The perk the snake that opens it gets, if any.</summary>
    public string? GrantsPerk { get; init; }

    /// <summary>What else the snake that opens it gets: a random perk, lives, a tier surge, mass, a mend, a power-up.</summary>
    public PerkReward? Reward { get; init; }

    /// <summary>The hit points each snake took off it, by the snake, in the order of their first hit.</summary>
    public Dictionary<Guid, int> Damage { get; } = new();
}
