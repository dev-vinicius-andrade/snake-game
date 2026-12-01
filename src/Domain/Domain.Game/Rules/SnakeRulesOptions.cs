namespace Domain.Game.Rules;

/// <summary>Tunable constants for snake size, collisions and death drops. See docs/GAME_DESIGN.md.</summary>
public sealed record SnakeRulesOptions
{
    public const string SectionName = "SnakeRules";

    /// <summary>Mass (eaten fruit value) needed for one extra body segment.</summary>
    public double MassPerSegment { get; init; } = 1.0;

    /// <summary>Upper bound of pellet entities a dying snake leaves behind.</summary>
    public int MaxDeathPellets { get; init; } = 40;

    /// <summary>Speed factor while boosting.</summary>
    public double BoostSpeedMultiplier { get; init; } = 1.8;

    /// <summary>Simulation ticks of boosting that cost one mass (30 ticks is 2 mass per second at 60 Hz).</summary>
    public int BoostTicksPerMass { get; init; } = 30;

    /// <summary>
    /// Share of the mass a boost spends that is left behind the snake's tail as food in its own colour (0 to 1; 0 leaves no trail). Half,
    /// so a snake cannot boost in circles for ever eating its own trail: a round trip always loses mass.
    /// </summary>
    public double BoostTrailShare { get; init; } = 0.5;

    /// <summary>
    /// The least mass each shot costs the snake that fires it (0 to 1000). A shot costs this, or <see cref="ShotCostShare"/> of the mass
    /// the snake has before the volley (rounded down), whichever is more. See <see cref="ShotCostRules"/>.
    /// </summary>
    public long ShotCostMass { get; init; } = 1;

    /// <summary>Share of its mass (0 to 0.1) a shot costs the snake that fires it, rounded down, when that is more than <see cref="ShotCostMass"/>: 0.005 is 0.5%.</summary>
    public double ShotCostShare { get; init; } = 0.005;

    /// <summary>Minimum time between two shots of the same snake.</summary>
    public int ShotCooldownMilliseconds { get; init; } = 250;

    /// <summary>How fast a snake can change its heading, whether it is steered or turned with the direction keys.</summary>
    public double TurnRateDegreesPerSecond { get; init; } = 360;

    /// <summary>The mass at which a snake is twice as wide as a new one. Its width grows with the square root of its mass.</summary>
    public double WidthDoublesAtMass { get; init; } = 100;

    /// <summary>How many times wider than a new snake a snake can get. 1 keeps every snake thin.</summary>
    public double MaxWidthScale { get; init; } = 6;

    /// <summary>
    /// The most segments a snake has, the head included. Past it the mass a snake eats makes it no longer, only wider and tougher, so
    /// a huge snake does not cover the map. A snake is never shorter than a new one, whatever this says. 192 segments, 15 units
    /// apart, are half the width of the full map (5760). It is the ceiling: in a smaller room a snake is at most half the width of that
    /// room long (<see cref="RoomSizeRules.SnakeLengthLimit"/>).
    /// </summary>
    public int MaxLength { get; init; } = 192;

    /// <summary>
    /// How far a shot flies, in world units, from a snake or from the turret: 900 is two seconds of flight and the length of 60
    /// segments. A shot used to fly to the edge of the room, across screens of players who never saw who fired it. In a room, whatever
    /// adds to it, a shot never flies farther than <see cref="RoomSizeRules.ShotRangeLimit"/> (40% of its smaller side).
    /// </summary>
    public double ShotRange { get; init; } = 900;

    /// <summary>The most a snake's perks or skills can make of the range of its shots: this many times <see cref="ShotRange"/>.</summary>
    public double MaxShotRangeFactor { get; init; } = 2;

    /// <summary>
    /// Seconds a snake cannot be hurt after it is born (0 to 30; 0 is none). It ends early the moment the snake shoots, so it is no cover
    /// for an attack.
    /// </summary>
    public double SpawnProtectionSeconds { get; init; } = 3;

    public void EnsureValid()
    {
        if (SpawnProtectionSeconds is < 0 or > 30 || double.IsNaN(SpawnProtectionSeconds))
            throw new ArgumentOutOfRangeException(nameof(SpawnProtectionSeconds), SpawnProtectionSeconds, "Must be 0 to 30 seconds.");
        if (!(ShotRange > 0))
            throw new ArgumentOutOfRangeException(nameof(ShotRange), ShotRange, "Must be greater than zero.");
        if (MaxShotRangeFactor < 1)
            throw new ArgumentOutOfRangeException(nameof(MaxShotRangeFactor), MaxShotRangeFactor, "Must be at least 1.");
        if (WidthDoublesAtMass <= 0)
            throw new ArgumentOutOfRangeException(nameof(WidthDoublesAtMass), WidthDoublesAtMass, "Must be greater than zero.");
        if (MaxWidthScale < 1)
            throw new ArgumentOutOfRangeException(nameof(MaxWidthScale), MaxWidthScale, "Must be at least 1.");
        if (MaxLength < 2)
            throw new ArgumentOutOfRangeException(nameof(MaxLength), MaxLength, "Must be at least 2.");
        if (MassPerSegment <= 0)
            throw new ArgumentOutOfRangeException(nameof(MassPerSegment), MassPerSegment, "Must be greater than zero.");
        if (MaxDeathPellets < 1)
            throw new ArgumentOutOfRangeException(nameof(MaxDeathPellets), MaxDeathPellets, "Must be at least 1.");
        if (BoostSpeedMultiplier <= 1)
            throw new ArgumentOutOfRangeException(nameof(BoostSpeedMultiplier), BoostSpeedMultiplier, "Must be greater than 1.");
        if (TurnRateDegreesPerSecond is <= 0 or > 3600)
            throw new ArgumentOutOfRangeException(nameof(TurnRateDegreesPerSecond), TurnRateDegreesPerSecond, "Must be in (0, 3600].");
        if (ShotCooldownMilliseconds < 1)
            throw new ArgumentOutOfRangeException(nameof(ShotCooldownMilliseconds), ShotCooldownMilliseconds, "Must be at least 1.");
        if (BoostTrailShare is < 0 or > 1 || double.IsNaN(BoostTrailShare))
            throw new ArgumentOutOfRangeException(nameof(BoostTrailShare), BoostTrailShare, "Must be 0 to 1.");
        if (ShotCostMass is < 0 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(ShotCostMass), ShotCostMass, "Must be 0 to 1000.");
        if (ShotCostShare is < 0 or > 0.1 || double.IsNaN(ShotCostShare))
            throw new ArgumentOutOfRangeException(nameof(ShotCostShare), ShotCostShare, "Must be 0 to 0.1.");
        if (ShotCostMass == 0 && ShotCostShare == 0)
            throw new ArgumentException("ShotCostMass and ShotCostShare cannot both be 0: a shot must cost something.", nameof(ShotCostMass));
        if (BoostTicksPerMass < 1)
            throw new ArgumentOutOfRangeException(nameof(BoostTicksPerMass), BoostTicksPerMass, "Must be at least 1.");
    }
}
