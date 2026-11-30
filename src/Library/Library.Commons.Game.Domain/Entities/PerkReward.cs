namespace Library.Commons.Game.Domain.Entities;

/// <summary>
/// What a prize, the turret, a bounty or the maze prize gives besides mass and foods credit. Every field off (the default) gives nothing,
/// so a config written before rewards existed keeps working. The perk that is given by name (<c>GrantsPerk</c>) stays where it was.
/// </summary>
public sealed record PerkReward
{
    /// <summary>Gives a perk the snake does not have yet, picked at random among those that work in the room. Nothing when it has them all.</summary>
    public bool GrantsRandomPerk { get; init; }

    /// <summary>Lives given on top of the ones perks give: the snake is saved this many more times from dying.</summary>
    public int ExtraLives { get; init; }

    /// <summary>Tiers a perk the snake has is lifted by, beyond what its foods give. 0: no surge. The amount is picked between this and <see cref="TierSurgeMax"/>.</summary>
    public int TierSurgeMin { get; init; }

    /// <summary>The most tiers a surge lifts a perk by. Below <see cref="TierSurgeMin"/> counts as equal to it.</summary>
    public int TierSurgeMax { get; init; }

    /// <summary>The perk to lift. Empty: a random one of those the snake has that can still go up.</summary>
    public string? TierSurgePerk { get; init; }

    /// <summary>Mass given at once, apart from the mass of the prize itself.</summary>
    public long BonusMass { get; init; }

    /// <summary>Heals the whole body at once.</summary>
    public bool Mend { get; init; }

    /// <summary>
    /// The effect of a power-up the reward gives for <see cref="PowerUpSeconds"/>, by name: one of <see cref="PowerUpKinds"/>. Empty: no
    /// power-up, and the amount and the seconds are not read.
    /// </summary>
    public string? PowerUpEffect { get; init; }

    /// <summary>How strong the power-up is, read like the amount of a perk of the same effect. A switch does not read it.</summary>
    public double PowerUpAmount { get; init; }

    /// <summary>Seconds the power-up lasts, 1 to <see cref="MaxPowerUpSeconds"/>. It then wears off by itself.</summary>
    public int PowerUpSeconds { get; init; }

    /// <summary>
    /// More rewards given in the same breath, when several catalog rewards were picked and they cannot fold into this one
    /// (two tier surges for different perks, two power-ups). Each is given on its own, in order. Empty for a single reward.
    /// </summary>
    public IReadOnlyList<PerkReward> Alongside { get; init; } = [];

    public bool Equals(PerkReward? other)
        => other is not null && GrantsRandomPerk == other.GrantsRandomPerk && ExtraLives == other.ExtraLives && TierSurgeMin == other.TierSurgeMin
           && TierSurgeMax == other.TierSurgeMax && TierSurgePerk == other.TierSurgePerk && BonusMass == other.BonusMass && Mend == other.Mend
           && PowerUpEffect == other.PowerUpEffect && PowerUpAmount.Equals(other.PowerUpAmount) && PowerUpSeconds == other.PowerUpSeconds
           && Alongside.SequenceEqual(other.Alongside);

    public override int GetHashCode()
        => HashCode.Combine(HashCode.Combine(GrantsRandomPerk, ExtraLives, TierSurgeMin, TierSurgeMax, TierSurgePerk, BonusMass, Mend), PowerUpEffect, PowerUpAmount, PowerUpSeconds);

    public bool HasTierSurge => TierSurgeMin > 0 || TierSurgeMax > 0;

    public bool HasPowerUp => !string.IsNullOrWhiteSpace(PowerUpEffect);

    public bool IsEmpty => !GrantsRandomPerk && ExtraLives <= 0 && !HasTierSurge && BonusMass <= 0 && !Mend && !HasPowerUp && Alongside.All(other => other.IsEmpty);

    /// <summary>
    /// All of these rewards as one, so a prize or an event that picked several gives every one of them. Lives and mass add up (lives
    /// still capped), the flags join, and only one tier surge and one power-up fit in a reward, so a second one goes to <see cref="Alongside"/>.
    /// </summary>
    public static PerkReward Combine(IEnumerable<PerkReward> rewards)
    {
        var combined = new PerkReward();
        var surged = false;
        var poweredUp = false;
        var rest = new List<PerkReward>();
        foreach (var reward in rewards.Where(reward => !reward.IsEmpty))
        {
            combined = combined with
            {
                GrantsRandomPerk = combined.GrantsRandomPerk || reward.GrantsRandomPerk,
                ExtraLives = Math.Min(MaxLives, combined.ExtraLives + reward.ExtraLives),
                BonusMass = Math.Min(MaxBonusMass, combined.BonusMass + reward.BonusMass),
                Mend = combined.Mend || reward.Mend,
            };
            if (reward.HasTierSurge)
            {
                if (!surged) combined = combined with { TierSurgeMin = reward.TierSurgeMin, TierSurgeMax = reward.TierSurgeMax, TierSurgePerk = reward.TierSurgePerk };
                else rest.Add(new PerkReward { TierSurgeMin = reward.TierSurgeMin, TierSurgeMax = reward.TierSurgeMax, TierSurgePerk = reward.TierSurgePerk });
                surged = true;
            }
            if (reward.HasPowerUp)
            {
                if (!poweredUp) combined = combined with { PowerUpEffect = reward.PowerUpEffect, PowerUpAmount = reward.PowerUpAmount, PowerUpSeconds = reward.PowerUpSeconds };
                else rest.Add(new PerkReward { PowerUpEffect = reward.PowerUpEffect, PowerUpAmount = reward.PowerUpAmount, PowerUpSeconds = reward.PowerUpSeconds });
                poweredUp = true;
            }
            rest.AddRange(reward.Alongside);
        }
        return rest.Count == 0 ? combined : combined with { Alongside = rest };
    }

    /// <summary>Most lives, tiers or mass one reward may give, so a typo cannot make a snake immortal.</summary>
    public const int MaxLives = 5;
    public const int MaxSurge = 10;
    public const long MaxBonusMass = 10_000;

    /// <summary>The longest a power-up lasts, in seconds.</summary>
    public const int MaxPowerUpSeconds = 120;

    /// <summary>
    /// The effects a power-up can have, by the name of the perk effect it works like, and the most its amount may be. A share (reload,
    /// armor, precision) is above 0 and below 1; a switch (auto fire, piercing, invulnerable) does not read its amount.
    /// </summary>
    public static IReadOnlyList<PowerUpKind> PowerUpKinds { get; } =
    [
        new("ShotSpeed", 10),
        new("BoostSpeed", 10),
        new("FasterReload", 1, IsShare: true),
        new("ExtraShots", 10),
        new("Armor", 1, IsShare: true),
        new("Regeneration", 1000),
        new("Magnet", 1000),
        new("PiercingShot", 0, IsSwitch: true),
        new("AutoFire", 0, IsSwitch: true),
        new("Precision", 1, IsShare: true),
        new(PowerUpKind.Invulnerable, 0, IsSwitch: true),
    ];

    /// <summary>The kind of power-up an effect name is, whatever its case; null for an effect a power-up cannot have.</summary>
    public static PowerUpKind? PowerUpKindOf(string? effect)
        => string.IsNullOrWhiteSpace(effect) ? null : PowerUpKinds.FirstOrDefault(kind => string.Equals(kind.Effect, effect.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The reason the reward cannot be used, or null.</summary>
    public string? Problem()
    {
        if (ExtraLives is < 0 or > MaxLives) return $"extra lives must be 0 to {MaxLives}";
        if (TierSurgeMin is < 0 or > MaxSurge || TierSurgeMax is < 0 or > MaxSurge) return $"a tier surge must be 0 to {MaxSurge} tiers";
        if (BonusMass is < 0 or > MaxBonusMass) return $"bonus mass must be 0 to {MaxBonusMass}";
        if (PowerUpProblem() is { } powerUp) return powerUp;
        return Alongside.Select(other => other.Problem()).FirstOrDefault(problem => problem is not null);
    }

    private string? PowerUpProblem()
    {
        if (!HasPowerUp) return null;
        if (PowerUpKindOf(PowerUpEffect) is not { } kind)
            return $"a power-up is one of {string.Join(", ", PowerUpKinds.Select(known => known.Effect))}, not '{PowerUpEffect}'";
        if (PowerUpSeconds is < 1 or > MaxPowerUpSeconds) return $"a power-up lasts 1 to {MaxPowerUpSeconds} seconds";
        if (kind.IsSwitch) return null;
        if (kind.IsShare && !(PowerUpAmount > 0 && PowerUpAmount < 1)) return $"a {kind.Effect} power-up needs an amount above 0 and below 1";
        if (!kind.IsShare && !(PowerUpAmount > 0 && PowerUpAmount <= kind.MaxAmount)) return $"a {kind.Effect} power-up needs an amount above 0 and at most {kind.MaxAmount}";
        return null;
    }
}

/// <summary>
/// An effect a power-up can have: the name of the perk effect it works like (or <see cref="Invulnerable"/>), and the most its amount may
/// be. A share is above 0 and below 1; a switch does not read its amount.
/// </summary>
public sealed record PowerUpKind(string Effect, double MaxAmount, bool IsShare = false, bool IsSwitch = false)
{
    /// <summary>The power-up that no perk has: nothing can hurt the snake, as under a shield burst.</summary>
    public const string Invulnerable = "Invulnerable";
}

/// <summary>A power-up a snake has: its effect (a <see cref="PowerUpKind.Effect"/>), how strong, and when it wears off (server clock).</summary>
public readonly record struct ActivePowerUp(string Effect, double Amount, DateTimeOffset EndsAt);

/// <summary>A reward kept in the catalog under a name, for prizes, bosses and events to pick. <see cref="Id"/> is what they point at.</summary>
public sealed record RewardDefinition
{
    public string Id { get; init; } = "";

    public string Name { get; init; } = "";

    public PerkReward Reward { get; init; } = new();
}

/// <summary>When a cooldown perk can be used again, and until when its effect lasts. Both are server clock times.</summary>
public readonly record struct AbilityTimer(DateTimeOffset ReadyAt, DateTimeOffset ActiveUntil);
