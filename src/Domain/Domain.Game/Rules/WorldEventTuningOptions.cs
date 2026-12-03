using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// The fixed parts of the world events (docs/WORLD_EVENTS.md): the caps on strikes and mines, the turret's warm-up, how near an aimed strike
/// lands, and the factors the calm and wild presets of a room put over the administrator's numbers (<see cref="WorldEventPresets"/>). Each
/// event's own numbers stay in <see cref="WorldEventOptions"/> with its editor; these are tuned key by key (<see cref="GameSettings"/>,
/// <c>worldEventTuning.*</c>). A cap lowered under what an event asks for is refused with the whole config.
/// </summary>
public sealed record WorldEventTuningOptions : ISettingsGroupWithin
{
    /// <summary>The numbers the game always had.</summary>
    public static WorldEventTuningOptions Defaults { get; } = new();

    /// <summary>At most this many strikes in a storm (lightning, meteors); a storm's fewest and most must fit under it.</summary>
    [Setting("Most strikes in a storm", Category = SettingCategories.WorldEvents, Description = "The most strikes a lightning storm or meteor rain has; the fewest and most of each must fit under it.", Min = 1, Max = 100, Step = 1, Unit = SettingUnits.Count)]
    public int MaxStrikesPerStorm { get; init; } = 40;

    /// <summary>The most spots marked at once in a room, whatever is going on, so a snapshot stays small. Past it a strike is dropped.</summary>
    [Setting("Most strikes marked at once", Category = SettingCategories.WorldEvents, Description = "The most spots marked at once in a room, storms and custom events together; past it a strike is dropped.", Min = 1, Max = 200, Step = 1, Unit = SettingUnits.Count)]
    public int MaxActiveStrikes { get; init; } = 40;

    /// <summary>At most this many mines lie on the map of a room at once; a mine field's fewest and most must fit under it.</summary>
    [Setting("Most mines on the map", Category = SettingCategories.WorldEvents, Description = "The most mines on the map of a room at once; a mine field's fewest and most must fit under it.", Min = 1, Max = 200, Step = 1, Unit = SettingUnits.Count)]
    public int MaxActiveMines { get; init; } = 40;

    /// <summary>How long a turret sits quiet after it appears, so players can see it and get ready before the first volley.</summary>
    [Setting("Turret warm-up", Category = SettingCategories.WorldEvents, Description = "How long a turret sits quiet after it appears, before its first volley.", Min = 0, Max = 60, Step = 0.5, Unit = SettingUnits.Seconds)]
    public double TurretWarmUpSeconds { get; init; } = 3;

    /// <summary>A strike aimed at a snake lands within this share of its radius from the head: near enough to be felt, not always a hit.</summary>
    [Setting("Aimed strike spread", Category = SettingCategories.WorldEvents, Description = "An aimed strike lands within this share of its radius from the head it aims at.", Min = 0, Max = 2, Step = 0.05, Unit = SettingUnits.Share)]
    public double StrikeAimSpread { get; init; } = 0.6;

    // The maze (docs/WORLD_EVENTS.md, Maze): how often a wall costs mass, and where a maze may rise. Its own numbers stay in MazeOptions with its editor.

    /// <summary>A snake that presses on a wall of a maze pays the wall's cost at most this often, so scraping along one is not charged every frame.</summary>
    [Setting("Maze: time between wall costs", Category = SettingCategories.WorldEvents, Description = "A snake pressing on a wall of a maze pays the wall's cost at most this often, so scraping along one is not charged every frame; 0 charges every touch.", Min = 0, Max = 10_000, Step = 50, Unit = SettingUnits.Milliseconds)]
    public int MazeWallHitCooldownMilliseconds { get; init; } = 500;

    /// <summary>Free space left between a maze and the edges of the room, in head sizes, so snakes can go round it. Read when a maze rises.</summary>
    [Setting("Maze: space from the edges", Category = SettingCategories.WorldEvents, Description = "Head sizes of free space a maze leaves between itself and the edges of the room, so snakes can go round it; read when a maze rises. A room too small for it gets a smaller maze, or none.", Min = 0, Max = 100, Step = 1, Unit = SettingUnits.Count)]
    public int MazeEdgeMarginHeads { get; init; } = 4;

    /// <summary>A maze does not rise this close to a living head, in head sizes. Read when a maze rises.</summary>
    [Setting("Maze: space from heads", Category = SettingCategories.WorldEvents, Description = "A maze does not rise within this many head sizes of a living snake's head; read when a maze rises, and when no spot is clear it does not rise that time.", Min = 0, Max = 100, Step = 1, Unit = SettingUnits.Count)]
    public int MazeHeadClearanceHeads { get; init; } = 2;

    // The presets a room's host picks (calm, wild) scale the administrator's numbers by these factors; normal is the numbers as they are.

    /// <summary>What calm multiplies the strikes of a storm and the meteors of a rain by.</summary>
    [Setting("Calm: strikes", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the strikes of a storm and the meteors of a rain by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmStrikes { get; init; } = 0.5;

    /// <summary>What wild multiplies the strikes of a storm and the meteors of a rain by.</summary>
    [Setting("Wild: strikes", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the strikes of a storm and the meteors of a rain by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildStrikes { get; init; } = 1.6;

    /// <summary>What calm multiplies the wait between two events by.</summary>
    [Setting("Calm: wait", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the wait between two events by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmWait { get; init; } = 2;

    /// <summary>What wild multiplies the wait between two events by.</summary>
    [Setting("Wild: wait", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the wait between two events by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildWait { get; init; } = 0.5;

    /// <summary>What calm multiplies the radius of a strike (lightning, meteor) by.</summary>
    [Setting("Calm: strike radius", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the radius of a lightning strike or meteor by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmStrikeRadius { get; init; } = 0.8;

    /// <summary>What wild multiplies the radius of a strike (lightning, meteor) by.</summary>
    [Setting("Wild: strike radius", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the radius of a lightning strike or meteor by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildStrikeRadius { get; init; } = 1.2;

    /// <summary>What calm multiplies the warning before a strike by.</summary>
    [Setting("Calm: strike warning", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the warning before a strike by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmTelegraph { get; init; } = 1.3;

    /// <summary>What wild multiplies the warning before a strike by.</summary>
    [Setting("Wild: strike warning", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the warning before a strike by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildTelegraph { get; init; } = 0.8;

    /// <summary>What calm multiplies the share of strikes aimed at snakes by.</summary>
    [Setting("Calm: aimed share", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the share of strikes aimed at snakes by.", Min = 0, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmAimedShare { get; init; } = 0.5;

    /// <summary>What wild multiplies the share of strikes aimed at snakes by.</summary>
    [Setting("Wild: aimed share", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the share of strikes aimed at snakes by.", Min = 0, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildAimedShare { get; init; } = 1.5;

    /// <summary>What calm multiplies the hits a turret or a vault takes by.</summary>
    [Setting("Calm: turret and vault hits", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the hits a turret or a vault takes by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmHitPoints { get; init; } = 0.6;

    /// <summary>What wild multiplies the hits a turret or a vault takes by.</summary>
    [Setting("Wild: turret and vault hits", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the hits a turret or a vault takes by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildHitPoints { get; init; } = 1.5;

    /// <summary>What calm multiplies the time between two volleys of the turret by.</summary>
    [Setting("Calm: turret fire interval", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the time between two volleys of the turret by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmTurretFireInterval { get; init; } = 1.5;

    /// <summary>What wild multiplies the time between two volleys of the turret by.</summary>
    [Setting("Wild: turret fire interval", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the time between two volleys of the turret by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildTurretFireInterval { get; init; } = 0.7;

    /// <summary>What calm multiplies the arms of the turret by.</summary>
    [Setting("Calm: turret arms", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the arms of the turret by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmTurretArms { get; init; } = 0.7;

    /// <summary>What wild multiplies the arms of the turret by.</summary>
    [Setting("Wild: turret arms", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the arms of the turret by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildTurretArms { get; init; } = 1.5;

    /// <summary>What calm multiplies the speed of the turret's shots by.</summary>
    [Setting("Calm: turret shot speed", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the speed of the turret's shots by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmTurretShotSpeed { get; init; } = 0.8;

    /// <summary>What wild multiplies the speed of the turret's shots by.</summary>
    [Setting("Wild: turret shot speed", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the speed of the turret's shots by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildTurretShotSpeed { get; init; } = 1.3;

    /// <summary>What calm multiplies the vault's pot by.</summary>
    [Setting("Calm: vault pot", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the vault's pot by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmVaultPot { get; init; } = 1;

    /// <summary>What wild multiplies the vault's pot by.</summary>
    [Setting("Wild: vault pot", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the vault's pot by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildVaultPot { get; init; } = 1.5;

    /// <summary>What calm multiplies the time the zone takes to close by.</summary>
    [Setting("Calm: zone closing time", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the time the zone takes to close by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmZoneShrink { get; init; } = 1.5;

    /// <summary>What wild multiplies the time the zone takes to close by.</summary>
    [Setting("Wild: zone closing time", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the time the zone takes to close by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildZoneShrink { get; init; } = 0.7;

    /// <summary>What calm multiplies the mass the zone costs by.</summary>
    [Setting("Calm: zone damage", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the mass the zone costs a snake outside by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmZoneDamage { get; init; } = 0.5;

    /// <summary>What wild multiplies the mass the zone costs by.</summary>
    [Setting("Wild: zone damage", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the mass the zone costs a snake outside by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildZoneDamage { get; init; } = 2;

    /// <summary>What calm multiplies the zone's final radius by.</summary>
    [Setting("Calm: zone final radius", Category = SettingCategories.WorldEvents, Description = "What the calm preset multiplies the zone's final radius by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double CalmZoneFinalRadius { get; init; } = 1.3;

    /// <summary>What wild multiplies the zone's final radius by.</summary>
    [Setting("Wild: zone final radius", Category = SettingCategories.WorldEvents, Description = "What the wild preset multiplies the zone's final radius by.", Min = 0.1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true)]
    public double WildZoneFinalRadius { get; init; } = 0.8;

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first number outside its range.</summary>
    public void EnsureValid() => SettingRanges.EnsureHolds(this);

    /// <summary>Throws when an event of <paramref name="config"/> asks for more strikes or mines than these caps allow.</summary>
    public void EnsureValidWithin(GameplayConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _ = new WorldEventRules(config.WorldEvents, tuning: this);
    }
}
