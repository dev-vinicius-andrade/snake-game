namespace Domain.Game.Rules;

/// <summary>
/// The numbers of the damage model, where a snake's mass is its life (<see cref="MassDamageRules"/>, docs/GAME_DESIGN.md). Shares are of
/// the target's mass; minimums and gains are in mass.
/// </summary>
public sealed record MassDamageOptions
{
    /// <summary>The share of its mass a hit on the body takes between snakes of the same size.</summary>
    public double BodyShare { get; init; } = 0.08;

    /// <summary>The least mass a hit on the body takes.</summary>
    public long BodyMinimum { get; init; } = 3;

    /// <summary>The largest share of its mass a hit on the body takes, however much bigger the shooter is.</summary>
    public double BodyMaxShare { get; init; } = 0.20;

    /// <summary>The share of its mass a hit on the head takes between snakes of the same size.</summary>
    public double HeadShare { get; init; } = 0.25;

    /// <summary>The least mass a hit on the head takes.</summary>
    public long HeadMinimum { get; init; } = 10;

    /// <summary>The largest share of its mass a hit on the head takes, however much bigger the shooter is. 1: a big enough shooter kills.</summary>
    public double HeadMaxShare { get; init; } = 0.60;

    /// <summary>How much the sizes count: a share is multiplied by (shooter size / target size) to this power. 0: sizes do not count.</summary>
    public double SizeRatioExponent { get; init; } = 0.5;

    /// <summary>Mass a second that each point of regeneration gives.</summary>
    public double RegenerationMassPerPoint { get; init; } = 0.05;

    /// <summary>The points of a heal (a heal pulse, a script's heal) that give back what one hit on the body by a snake of the same size takes.</summary>
    public double HealPointsPerBodyHit { get; init; } = 40;

    /// <summary>
    /// The most mass one heal gives, whatever the snake's size and the points of the heal: a heal answers a hit, it is not a way to
    /// grow. Without it a snake of 2000 would get 240 from a heal pulse, more than it could eat in the time the pulse takes to be ready.
    /// </summary>
    public long HealMost { get; init; } = 40;

    public void EnsureValid()
    {
        EnsureShare(BodyShare, nameof(BodyShare));
        EnsureShare(BodyMaxShare, nameof(BodyMaxShare));
        EnsureAtLeast(BodyMaxShare, BodyShare, nameof(BodyMaxShare));
        EnsureNotNegative(BodyMinimum, nameof(BodyMinimum));
        EnsureShare(HeadShare, nameof(HeadShare));
        EnsureShare(HeadMaxShare, nameof(HeadMaxShare));
        EnsureAtLeast(HeadMaxShare, HeadShare, nameof(HeadMaxShare));
        EnsureNotNegative(HeadMinimum, nameof(HeadMinimum));
        EnsureNotNegative(SizeRatioExponent, nameof(SizeRatioExponent));
        EnsureNotNegative(RegenerationMassPerPoint, nameof(RegenerationMassPerPoint));
        if (HealMost < 1)
            throw new ArgumentOutOfRangeException(nameof(HealMost), HealMost, "Must be at least 1.");
        if (HealPointsPerBodyHit <= 0)
            throw new ArgumentOutOfRangeException(nameof(HealPointsPerBodyHit), HealPointsPerBodyHit, "Must be greater than zero.");
    }

    private static void EnsureShare(double value, string name)
    {
        if (value is <= 0 or > 1) throw new ArgumentOutOfRangeException(name, value, "Must be in (0, 1].");
    }

    private static void EnsureAtLeast(double value, double least, string name)
    {
        if (value < least) throw new ArgumentOutOfRangeException(name, value, $"Must be at least {least}.");
    }

    private static void EnsureNotNegative(double value, string name)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(name, value, "Must not be negative.");
    }
}
