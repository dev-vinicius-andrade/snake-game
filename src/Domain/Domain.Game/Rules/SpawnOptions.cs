using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// Where a new snake is born (<see cref="SpawnRules"/>): how many spots are weighed and how much room is kept from other snakes and from
/// what could kill it. Distances are in heads (the width of a new snake). Read each time a snake is born. The protection a new snake has is
/// <see cref="SnakeRulesOptions.SpawnProtectionSeconds"/>.
/// </summary>
public sealed record SpawnOptions : ISettingsGroup
{
    /// <summary>Spots drawn over the whole room, one in each cell of a grid laid over it, so no part of the room is missed.</summary>
    [Setting("Spots weighed", Category = SettingCategories.Spawn, Description = "Spots drawn over the whole room, one in each cell of a grid laid over it, of which the best is taken.", Min = 1, Max = 256, Step = 1, Unit = SettingUnits.Count, Advanced = true)]
    public int CandidateCount { get; init; } = 32;

    /// <summary>Spots drawn inside the circle the safe zone will end at, on top of the others, while a zone is on.</summary>
    [Setting("Spots weighed in the zone", Category = SettingCategories.Spawn, Description = "Spots drawn inside the circle the safe zone will end at, on top of the others, while a zone is on.", Min = 0, Max = 64, Step = 1, Unit = SettingUnits.Count, Advanced = true)]
    public int ZoneCandidateCount { get; init; } = 8;

    /// <summary>The room kept between a new head and any other snake when there is space for it: 20 heads, over a second of travel.</summary>
    [Setting("Ideal clearance from snakes", Category = SettingCategories.Spawn, Description = "Heads of room kept between a new head and any other snake when the room has space for it.", Min = 0, Max = 200, Step = 1, Unit = SettingUnits.Count)]
    public double IdealSnakeClearanceHeads { get; init; } = 20;

    /// <summary>The least room kept from other snakes however crowded the room is: 4 heads.</summary>
    [Setting("Least clearance from snakes", Category = SettingCategories.Spawn, Description = "Heads of room kept from other snakes however crowded the room is; at most the ideal clearance.", Min = 0, Max = 200, Step = 1, Unit = SettingUnits.Count)]
    public double LeastSnakeClearanceHeads { get; init; } = 4;

    /// <summary>How far inside the edge of the safe zone a new snake is born: 10 heads, or half the radius of a small circle.</summary>
    [Setting("Margin inside the zone", Category = SettingCategories.Spawn, Description = "Heads inside the edge of the safe zone a new snake is born, or half the radius of a small circle.", Min = 0, Max = 100, Step = 1, Unit = SettingUnits.Count)]
    public double ZoneMarginHeads { get; init; } = 10;

    /// <summary>Room kept around a strike, a mine, the turret, the vault or a maze on top of its reach: the new body and two heads more.</summary>
    [Setting("Extra margin from hazards", Category = SettingCategories.Spawn, Description = "Heads kept around a strike, a mine, the turret, the vault or a maze on top of its reach and the length of the new body.", Min = 0, Max = 50, Step = 1, Unit = SettingUnits.Count)]
    public int HazardMarginExtraHeads { get; init; } = 2;

    /// <summary>How far ahead the first heading looks for a free way: 24 heads.</summary>
    [Setting("Look ahead", Category = SettingCategories.Spawn, Description = "Heads ahead the first heading of a new snake looks for a free way.", Min = 1, Max = 200, Step = 1, Unit = SettingUnits.Count)]
    public double LookAheadHeads { get; init; } = 24;

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first property out of its range, or the least clearance above the ideal.</summary>
    public void EnsureValid()
    {
        if (CandidateCount < 1)
            throw new ArgumentOutOfRangeException(nameof(CandidateCount), CandidateCount, "Must be at least 1.");
        if (ZoneCandidateCount < 0)
            throw new ArgumentOutOfRangeException(nameof(ZoneCandidateCount), ZoneCandidateCount, "Must not be negative.");
        EnsureNotNegative(IdealSnakeClearanceHeads, nameof(IdealSnakeClearanceHeads));
        EnsureNotNegative(LeastSnakeClearanceHeads, nameof(LeastSnakeClearanceHeads));
        if (LeastSnakeClearanceHeads > IdealSnakeClearanceHeads)
            throw new ArgumentOutOfRangeException(nameof(LeastSnakeClearanceHeads), LeastSnakeClearanceHeads, "Must not be above the ideal clearance.");
        EnsureNotNegative(ZoneMarginHeads, nameof(ZoneMarginHeads));
        if (HazardMarginExtraHeads < 0)
            throw new ArgumentOutOfRangeException(nameof(HazardMarginExtraHeads), HazardMarginExtraHeads, "Must not be negative.");
        if (!(LookAheadHeads > 0))
            throw new ArgumentOutOfRangeException(nameof(LookAheadHeads), LookAheadHeads, "Must be greater than zero.");
        SettingRanges.EnsureHolds(this);
    }

    private static void EnsureNotNegative(double value, string name)
    {
        if (double.IsNaN(value) || value < 0) throw new ArgumentOutOfRangeException(name, value, "Must not be negative.");
    }
}
