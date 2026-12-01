namespace Domain.Game.Rules;

/// <summary>
/// The numbers of survival (docs/SURVIVAL_MODE.md): the curve of the swarm, where it is born, and the Mite. Starting values, to be tuned
/// by playtest. Distances are world units (a head is 15), speeds world units a second, times seconds.
/// </summary>
public sealed record SurvivalOptions
{
    /// <summary>The most enemies alive in a room at once, whatever the party.</summary>
    public int Cap { get; init; } = 300;

    /// <summary>The enemies alive the swarm aims at for one person: <c>start + perMinute t + perMinuteSquared t^2</c>, t in minutes.</summary>
    public double TargetStart { get; init; } = 12;

    public double TargetPerMinute { get; init; } = 6;
    public double TargetPerMinuteSquared { get; init; } = 0.9;

    /// <summary>The most enemies born a second: <c>start + perMinute t</c>, never more than the gap to the target.</summary>
    public double SpawnsPerSecondStart { get; init; } = 1.5;

    public double SpawnsPerSecondPerMinute { get; init; } = 0.4;

    /// <summary>Each person past the first adds this share of the target: 4 people aim at 2.8 times what one does.</summary>
    public double PartyShare { get; init; } = 0.6;

    /// <summary>
    /// Half of what a screen shows, in world units: a 16:9 screen at the zoom of the client (600 units on its short side). Enemies are
    /// born just outside it.
    /// </summary>
    public double ViewHalfWidth { get; init; } = 540;

    public double ViewHalfHeight { get; init; } = 300;

    /// <summary>What is sent past the edge of a screen (the margin of the snapshots): enemies are born beyond it too.</summary>
    public double ViewMargin { get; init; } = 250;

    /// <summary>No enemy is born closer than this to a head.</summary>
    public double MinSpawnDistance { get; init; } = 200;

    /// <summary>An enemy farther than this from every head is moved back to the ring instead of being lost.</summary>
    public double RecycleDistance { get; init; } = 1500;

    /// <summary>Spots tried on the ring before the best of them is taken.</summary>
    public int SpawnTries { get; init; } = 8;

    /// <summary>Speed of a Mite: 0.8 of a snake's 225.</summary>
    public double MiteSpeed { get; init; } = 180;

    /// <summary>Radius of the circle a Mite is hit in.</summary>
    public double MiteRadius { get; init; } = 8;

    public int MiteHitPoints { get; init; } = 1;

    /// <summary>The mass of the food a Mite leaves when it is killed. A bite leaves none: the Mite breaks.</summary>
    public long MiteDrop { get; init; } = 2;

    /// <summary>The mass a bite of a Mite takes from the body and from the head, before armor.</summary>
    public long MiteBiteBody { get; init; } = 2;

    public long MiteBiteHead { get; init; } = 4;

    /// <summary>How fast an enemy turns toward its target: the share of the way it turns in a second (more is sharper).</summary>
    public double TurnRate { get; init; } = 8;

    /// <summary>How hard enemies that overlap push apart, against their speed.</summary>
    public double SeparationWeight { get; init; } = 1;

    /// <summary>A snake is bitten at most once in this many seconds, so a pile is not twenty bites in one tick.</summary>
    public double BiteCooldownSeconds { get; init; } = 0.15;

    /// <summary>What a head running into an enemy takes from it, and boosting through it.</summary>
    public int RamDamage { get; init; } = 1;

    public int BoostRamDamage { get; init; } = 3;

    /// <summary>Side of a cell of the grid the swarm is filed on: twice the biggest ordinary enemy.</summary>
    public double GridCell { get; init; } = 48;

    /// <summary>The mass a snake is born with in a survival room, so it can shoot at once.</summary>
    public long StartMass { get; init; } = 60;

    /// <summary>The colour of the food enemies leave.</summary>
    public string DropColor { get; init; } = "#b6e36b";

    public void EnsureValid()
    {
        EnsureAtLeast(Cap, 1, nameof(Cap));
        EnsureNotNegative(TargetStart, nameof(TargetStart));
        EnsureNotNegative(TargetPerMinute, nameof(TargetPerMinute));
        EnsureNotNegative(TargetPerMinuteSquared, nameof(TargetPerMinuteSquared));
        EnsurePositive(SpawnsPerSecondStart, nameof(SpawnsPerSecondStart));
        EnsureNotNegative(SpawnsPerSecondPerMinute, nameof(SpawnsPerSecondPerMinute));
        EnsureNotNegative(PartyShare, nameof(PartyShare));
        EnsurePositive(ViewHalfWidth, nameof(ViewHalfWidth));
        EnsurePositive(ViewHalfHeight, nameof(ViewHalfHeight));
        EnsureNotNegative(ViewMargin, nameof(ViewMargin));
        EnsureNotNegative(MinSpawnDistance, nameof(MinSpawnDistance));
        EnsurePositive(RecycleDistance, nameof(RecycleDistance));
        EnsureAtLeast(SpawnTries, 1, nameof(SpawnTries));
        EnsurePositive(MiteSpeed, nameof(MiteSpeed));
        EnsurePositive(MiteRadius, nameof(MiteRadius));
        EnsureAtLeast(MiteHitPoints, 1, nameof(MiteHitPoints));
        if (MiteHitPoints > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(MiteHitPoints), MiteHitPoints, "Too many.");
        EnsureNotNegative(MiteDrop, nameof(MiteDrop));
        EnsureAtLeast(MiteBiteBody, 1, nameof(MiteBiteBody));
        EnsureAtLeast(MiteBiteHead, 1, nameof(MiteBiteHead));
        EnsurePositive(TurnRate, nameof(TurnRate));
        EnsureNotNegative(SeparationWeight, nameof(SeparationWeight));
        EnsureNotNegative(BiteCooldownSeconds, nameof(BiteCooldownSeconds));
        EnsureAtLeast(RamDamage, 1, nameof(RamDamage));
        EnsureAtLeast(BoostRamDamage, RamDamage, nameof(BoostRamDamage));
        if (GridCell < MiteRadius * 2) throw new ArgumentOutOfRangeException(nameof(GridCell), GridCell, "Must hold two enemies side by side.");
        EnsureNotNegative(StartMass, nameof(StartMass));
        if (string.IsNullOrWhiteSpace(DropColor)) throw new ArgumentException("A colour is needed.", nameof(DropColor));
    }

    private static void EnsureAtLeast(double value, double least, string name)
    {
        if (double.IsNaN(value) || value < least) throw new ArgumentOutOfRangeException(name, value, $"Must be at least {least}.");
    }

    private static void EnsureNotNegative(double value, string name) => EnsureAtLeast(value, 0, name);

    private static void EnsurePositive(double value, string name)
    {
        if (double.IsNaN(value) || value <= 0) throw new ArgumentOutOfRangeException(name, value, "Must be greater than zero.");
    }
}
