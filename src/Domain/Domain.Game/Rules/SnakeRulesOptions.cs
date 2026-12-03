using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>Tunable constants for snake size, collisions and death drops. See docs/GAME_DESIGN.md.</summary>
public sealed record SnakeRulesOptions : ISettingsGroup
{
    public const string SectionName = "SnakeRules";

    /// <summary>Mass (eaten fruit value) needed for one extra body segment.</summary>
    [Setting("Mass per segment", Category = SettingCategories.Size, Description = "Mass a snake eats for one extra body segment.", Min = 0.1, Max = 100, Step = 0.1, Unit = SettingUnits.Mass)]
    public double MassPerSegment { get; init; } = 1.0;

    /// <summary>Upper bound of pellet entities a dying snake leaves behind.</summary>
    [Setting("Pellets a death drops", Category = SettingCategories.Food, Description = "The most food pellets a dying snake leaves; its mass is shared among them.", Min = 1, Max = 500, Step = 1, Unit = SettingUnits.Count)]
    public int MaxDeathPellets { get; init; } = 40;

    /// <summary>Speed factor while boosting.</summary>
    [Setting("Boost speed", Category = SettingCategories.Boost, Description = "How many times faster a snake goes while boosting.", Min = 1.05, Max = 5, Step = 0.05, Unit = SettingUnits.Times)]
    public double BoostSpeedMultiplier { get; init; } = 1.8;

    /// <summary>Simulation ticks of boosting that cost one mass (30 ticks is 2 mass per second at 60 Hz).</summary>
    [Setting("Boost ticks per mass", Category = SettingCategories.Boost, Description = "Ticks of boosting that cost one mass; 30 is 2 mass a second at 60 Hz.", Min = 1, Max = 600, Step = 1, Unit = SettingUnits.Count)]
    public int BoostTicksPerMass { get; init; } = 30;

    /// <summary>
    /// Share of the mass a boost spends that is left behind the snake's tail as food in its own colour (0 to 1; 0 leaves no trail). Half,
    /// so a snake cannot boost in circles for ever eating its own trail: a round trip always loses mass.
    /// </summary>
    [Setting("Boost trail share", Category = SettingCategories.Boost, Description = "Share of the mass a boost spends that is left behind the tail as food; below 1 a round trip always loses mass.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share)]
    public double BoostTrailShare { get; init; } = 0.5;

    /// <summary>
    /// The least mass each shot costs the snake that fires it (0 to 1000). A shot costs this, or <see cref="ShotCostShare"/> of the mass
    /// the snake has before the volley (rounded down), whichever is more. See <see cref="ShotCostRules"/>.
    /// </summary>
    [Setting("Shot cost", Category = SettingCategories.Shots, Description = "The least mass each shot costs: this, or the shot cost share of the mass before the volley, whichever is more.", Min = 0, Max = 1000, Step = 1, Unit = SettingUnits.Mass)]
    public long ShotCostMass { get; init; } = 1;

    /// <summary>Share of its mass (0 to 0.1) a shot costs the snake that fires it, rounded down, when that is more than <see cref="ShotCostMass"/>: 0.005 is 0.5%.</summary>
    [Setting("Shot cost share", Category = SettingCategories.Shots, Description = "Share of its mass a shot costs, rounded down, when that is more than the shot cost: 0.005 is 0.5%.", Min = 0, Max = 0.1, Step = 0.001, Unit = SettingUnits.Share)]
    public double ShotCostShare { get; init; } = 0.005;

    /// <summary>Minimum time between two shots of the same snake.</summary>
    [Setting("Shot cooldown", Category = SettingCategories.Shots, Description = "The least time between two volleys of the same snake.", Min = 50, Max = 5000, Step = 10, Unit = SettingUnits.Milliseconds)]
    public int ShotCooldownMilliseconds { get; init; } = 250;

    /// <summary>How fast a snake can change its heading, whether it is steered or turned with the direction keys.</summary>
    [Setting("Turn rate", Category = SettingCategories.Movement, Description = "How fast a snake can change its heading, steered or turned with the keys.", Min = 1, Max = 3600, Step = 1, Unit = SettingUnits.DegreesPerSecond)]
    public double TurnRateDegreesPerSecond { get; init; } = 360;

    /// <summary>The mass at which a snake is twice as wide as a new one. Its width grows with the square root of its mass.</summary>
    [Setting("Width doubles at mass", Category = SettingCategories.Size, Description = "The mass at which a snake is twice as wide as a new one; width grows with the square root of mass.", Min = 1, Max = 10000, Step = 1, Unit = SettingUnits.Mass)]
    public double WidthDoublesAtMass { get; init; } = 100;

    /// <summary>How many times wider than a new snake a snake can get. 1 keeps every snake thin.</summary>
    [Setting("Widest", Category = SettingCategories.Size, Description = "How many times wider than a new snake a snake can get; 1 keeps every snake thin.", Min = 1, Max = 20, Step = 0.1, Unit = SettingUnits.Times)]
    public double MaxWidthScale { get; init; } = 6;

    /// <summary>
    /// The most segments a snake has, the head included. Past it the mass a snake eats makes it no longer, only wider and tougher, so
    /// a huge snake does not cover the map. A snake is never shorter than a new one, whatever this says. 192 segments, 15 units
    /// apart, are half the width of the full map (5760). It is the ceiling: in a smaller room a snake is at most half the width of that
    /// room long (<see cref="RoomSizeRules.SnakeLengthLimit"/>).
    /// </summary>
    [Setting("Longest", Category = SettingCategories.Size, Description = "The most segments a snake has, head included; past it eating makes it only wider and tougher. A smaller room caps it at half its width.", Min = 2, Max = 1000, Step = 1, Unit = SettingUnits.Count)]
    public int MaxLength { get; init; } = 192;

    /// <summary>
    /// How far a shot flies, in world units, from a snake or from the turret: 900 is two seconds of flight and the length of 60
    /// segments. A shot used to fly to the edge of the room, across screens of players who never saw who fired it. In a room, whatever
    /// adds to it, a shot never flies farther than <see cref="RoomSizeRules.ShotRangeLimit"/> (40% of its smaller side).
    /// </summary>
    [Setting("Shot range", Category = SettingCategories.Shots, Description = "How far a shot flies; in a room never farther than 40% of its smaller side.", Min = 100, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits)]
    public double ShotRange { get; init; } = 900;

    /// <summary>The most a snake's perks or skills can make of the range of its shots: this many times <see cref="ShotRange"/>.</summary>
    [Setting("Most shot range from perks", Category = SettingCategories.Shots, Description = "The most perks and skills can make of the shot range: this many times it.", Min = 1, Max = 5, Step = 0.1, Unit = SettingUnits.Times)]
    public double MaxShotRangeFactor { get; init; } = 2;

    /// <summary>
    /// Seconds a snake cannot be hurt after it is born (0 to 30; 0 is none). It ends early the moment the snake shoots, so it is no cover
    /// for an attack.
    /// </summary>
    [Setting("Spawn protection", Category = SettingCategories.Spawn, Description = "Seconds a new snake cannot be hurt; shooting ends it at once.", Min = 0, Max = 30, Step = 0.5, Unit = SettingUnits.Seconds)]
    public double SpawnProtectionSeconds { get; init; } = 3;

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first property out of its range, or the shot cost when a shot would cost nothing.</summary>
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
