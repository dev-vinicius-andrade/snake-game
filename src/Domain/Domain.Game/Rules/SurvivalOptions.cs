using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// The numbers of survival (docs/SURVIVAL_MODE.md): the curve of the swarm, where it is born, and the Mite. Starting values, to be tuned
/// by playtest; tunable live as the settings group <c>survival</c> (docs/GAME_SETTINGS.md). Distances are world units (a head is 15),
/// speeds world units a second, times seconds.
/// </summary>
public sealed record SurvivalOptions : ISettingsGroup
{
    /// <summary>The most enemies alive in a room at once, whatever the party.</summary>
    [Setting("Most enemies", Category = SettingCategories.Survival, Description = "The most enemies alive in a survival room at once, whatever the party; a room keeps the room it was made with.", Min = 1, Max = 2000, Step = 10, Unit = SettingUnits.Count, Applies = SettingApplies.NewRooms)]
    public int Cap { get; init; } = 300;

    /// <summary>The most people of a survival room: a run is solo or co-op for up to this many (docs/SURVIVAL_MODE.md, section 1); a room made without a number takes this many.</summary>
    [Setting("Most people in a run", Category = SettingCategories.Survival, Description = "The most people a survival room takes; a room made without a number takes this many, never more than a room of the server holds. A room keeps the number it was made with.", Min = 1, Max = 100, Step = 1, Unit = SettingUnits.Count, Applies = SettingApplies.NewRooms)]
    public int MaxPlayers { get; init; } = 4;

    /// <summary>The enemies alive the swarm aims at for one person: <c>start + perMinute t + perMinuteSquared t^2</c>, t in minutes.</summary>
    [Setting("Enemies at the start", Category = SettingCategories.Survival, Description = "Enemies alive the swarm aims at for one person when a run starts: start + per minute t + per minute squared t^2, t in minutes.", Min = 0, Max = 1000, Step = 1, Unit = SettingUnits.Count)]
    public double TargetStart { get; init; } = 12;

    [Setting("Enemies added a minute", Category = SettingCategories.Survival, Description = "Enemies the swarm aims at for one person grow by this much a minute of the run.", Min = 0, Max = 1000, Step = 0.5, Unit = SettingUnits.Count)]
    public double TargetPerMinute { get; init; } = 6;

    [Setting("Enemies added a minute squared", Category = SettingCategories.Survival, Description = "The part of the swarm's aim that grows with the square of the minutes of the run.", Min = 0, Max = 100, Step = 0.1, Unit = SettingUnits.Count)]
    public double TargetPerMinuteSquared { get; init; } = 0.9;

    /// <summary>The most enemies born a second: <c>start + perMinute t</c>, never more than the gap to the target.</summary>
    [Setting("Enemies born a second", Category = SettingCategories.Survival, Description = "The most enemies born a second when a run starts: start + per minute t, never more than the gap to the swarm's aim.", Min = 0.1, Max = 100, Step = 0.1, Unit = SettingUnits.Count)]
    public double SpawnsPerSecondStart { get; init; } = 1.5;

    [Setting("Births a second added a minute", Category = SettingCategories.Survival, Description = "Enemies born a second grow by this much a minute of the run.", Min = 0, Max = 100, Step = 0.1, Unit = SettingUnits.Count)]
    public double SpawnsPerSecondPerMinute { get; init; } = 0.4;

    /// <summary>Each person past the first adds this share of the target: 4 people aim at 2.8 times what one does.</summary>
    [Setting("Share added per person", Category = SettingCategories.Survival, Description = "Each person past the first adds this share of the swarm's aim: at 0.6, 4 people face 2.8 times what one does.", Min = 0, Max = 5, Step = 0.05, Unit = SettingUnits.Share)]
    public double PartyShare { get; init; } = 0.6;

    /// <summary>
    /// Half of what a screen shows, in world units: a 16:9 screen at the zoom of the client (600 units on its short side). Enemies are
    /// born just outside it.
    /// </summary>
    [Setting("Half screen width", Category = SettingCategories.Survival, Description = "Half of what a screen shows across; enemies are born just outside the screen.", Min = 50, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true)]
    public double ViewHalfWidth { get; init; } = 540;

    [Setting("Half screen height", Category = SettingCategories.Survival, Description = "Half of what a screen shows top to bottom; enemies are born just outside the screen.", Min = 50, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true)]
    public double ViewHalfHeight { get; init; } = 300;

    /// <summary>What is sent past the edge of a screen (the margin of the snapshots): enemies are born beyond it too.</summary>
    [Setting("Screen margin", Category = SettingCategories.Survival, Description = "What is sent past the edge of a screen; enemies are born beyond it too.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true)]
    public double ViewMargin { get; init; } = 250;

    /// <summary>No enemy is born closer than this to a head.</summary>
    [Setting("Closest birth to a head", Category = SettingCategories.Survival, Description = "No enemy is born closer than this to a head.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits)]
    public double MinSpawnDistance { get; init; } = 200;

    /// <summary>An enemy farther than this from every head is moved back to the ring instead of being lost.</summary>
    [Setting("Recycle distance", Category = SettingCategories.Survival, Description = "An enemy farther than this from every head is moved back near the snakes instead of being lost.", Min = 100, Max = 20_000, Step = 50, Unit = SettingUnits.WorldUnits)]
    public double RecycleDistance { get; init; } = 1500;

    /// <summary>Spots tried on the ring before the best of them is taken.</summary>
    [Setting("Birth spots tried", Category = SettingCategories.Survival, Description = "Spots tried around the screens for an enemy's birth before the best of them is taken.", Min = 1, Max = 64, Step = 1, Unit = SettingUnits.Count, Advanced = true)]
    public int SpawnTries { get; init; } = 8;

    /// <summary>Speed of a Mite: 0.8 of a snake's 225.</summary>
    [Setting("Mite speed", Category = SettingCategories.Survival, Description = "World units a Mite goes a second; a snake goes 225.", Min = 1, Max = 2000, Step = 5, Unit = SettingUnits.WorldUnits)]
    public double MiteSpeed { get; init; } = 180;

    /// <summary>Radius of the circle a Mite is hit in.</summary>
    [Setting("Mite radius", Category = SettingCategories.Survival, Description = "Radius of the circle a Mite is hit in; at most half the swarm grid cell.", Min = 1, Max = 100, Step = 1, Unit = SettingUnits.WorldUnits)]
    public double MiteRadius { get; init; } = 8;

    [Setting("Mite hit points", Category = SettingCategories.Survival, Description = "Hits a Mite takes before it dies; for the Mites born after a change.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Count)]
    public int MiteHitPoints { get; init; } = 1;

    /// <summary>The mass of the food a Mite leaves when it is killed. A bite leaves none: the Mite breaks.</summary>
    [Setting("Mite drop", Category = SettingCategories.Survival, Description = "Mass of the food a Mite leaves when it is killed; a Mite that bites breaks and leaves none.", Min = 0, Max = 1000, Step = 1, Unit = SettingUnits.Mass)]
    public long MiteDrop { get; init; } = 2;

    /// <summary>The mass a bite of a Mite takes from the body and from the head, before armor.</summary>
    [Setting("Mite bite on the body", Category = SettingCategories.Survival, Description = "Mass a Mite's bite takes from the body, before armor.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Mass)]
    public long MiteBiteBody { get; init; } = 2;

    [Setting("Mite bite on the head", Category = SettingCategories.Survival, Description = "Mass a Mite's bite takes from the head, before armor.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Mass)]
    public long MiteBiteHead { get; init; } = 4;

    /// <summary>How fast an enemy turns toward its target: the share of the way it turns in a second (more is sharper).</summary>
    [Setting("Enemy turn rate", Category = SettingCategories.Survival, Description = "How fast an enemy turns toward its target: the share of the way it turns in a second, more is sharper.", Min = 0.1, Max = 100, Step = 0.1, Unit = SettingUnits.Times)]
    public double TurnRate { get; init; } = 8;

    /// <summary>How hard enemies that overlap push apart, against their speed.</summary>
    [Setting("Enemy separation", Category = SettingCategories.Survival, Description = "How hard enemies that overlap push apart, against their speed.", Min = 0, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double SeparationWeight { get; init; } = 1;

    /// <summary>A snake is bitten at most once in this many seconds, so a pile is not twenty bites in one tick.</summary>
    [Setting("Time between bites", Category = SettingCategories.Survival, Description = "A snake is bitten at most once in this many seconds, so a pile of enemies is not twenty bites at once.", Min = 0, Max = 10, Step = 0.05, Unit = SettingUnits.Seconds)]
    public double BiteCooldownSeconds { get; init; } = 0.15;

    /// <summary>What a head running into an enemy takes from it, and boosting through it.</summary>
    [Setting("Ram damage", Category = SettingCategories.Survival, Description = "Hit points a head running into an enemy takes from it.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Count)]
    public int RamDamage { get; init; } = 1;

    [Setting("Boost ram damage", Category = SettingCategories.Survival, Description = "Hit points a head boosting into an enemy takes from it; at least the ram damage.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Count)]
    public int BoostRamDamage { get; init; } = 3;

    /// <summary>Side of a cell of the grid the swarm is filed on: twice the biggest ordinary enemy.</summary>
    [Setting("Swarm grid cell", Category = SettingCategories.Survival, Description = "Side of a cell of the grid the swarm is filed on, at least twice the Mite radius; a room keeps the grid it was made with.", Min = 2, Max = 1000, Step = 2, Unit = SettingUnits.WorldUnits, Applies = SettingApplies.NewRooms, Advanced = true)]
    public double GridCell { get; init; } = 48;

    /// <summary>The mass a snake is born with in a survival room, so it can shoot at once.</summary>
    [Setting("Start mass", Category = SettingCategories.Survival, Description = "The mass a snake is born with in a survival room, so it can shoot at once.", Min = 0, Max = 10_000, Step = 5, Unit = SettingUnits.Mass, Applies = SettingApplies.NextLife)]
    public long StartMass { get; init; } = 60;

    /// <summary>The colour of the food enemies leave. A look, not a rule: not a setting.</summary>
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
        SettingRanges.EnsureHolds(this);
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
