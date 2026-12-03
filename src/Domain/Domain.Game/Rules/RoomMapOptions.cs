using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// How big the map of a room is and what follows from its size (<see cref="RoomSizeRules"/>, docs/ROOMS.md). The size of a map is worked out
/// when its room is made, so a change of <see cref="MinShare"/> or <see cref="Unit"/> reaches the rooms made after it; the limits that follow
/// from a size are read on every call.
/// </summary>
public sealed record RoomMapOptions : ISettingsGroup
{
    /// <summary>The least share of the full width and height a room gets, however few it is for.</summary>
    [Setting("Smallest map share", Category = SettingCategories.RoomsAndMap, Description = "The least share of the full width and height the map of a room gets, however few people it is for.", Min = 0.05, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Applies = SettingApplies.NewRooms)]
    public double MinShare { get; init; } = 0.4;

    /// <summary>
    /// Every side of a smaller room is a whole number of these world units: a multiple of the head size (15), so the maze blocks and the steps
    /// of a snake fit it, and of the floor grid the client draws (120), so the grid is seamless where the world wraps. 0 rounds to a unit.
    /// </summary>
    [Setting("Map unit", Category = SettingCategories.RoomsAndMap, Description = "Every side of a smaller map is a whole number of these world units; keep it a multiple of the head (15) and of the floor grid (120), or the grid shows a seam where the world wraps. 0 rounds to a world unit.", Min = 0, Max = 1200, Step = 15, Unit = SettingUnits.WorldUnits, Applies = SettingApplies.NewRooms, Advanced = true)]
    public int Unit { get; init; } = 120;

    /// <summary>The longest a shot flies in a room, as a share of its smaller side, so a shot never comes round the world at its shooter.</summary>
    [Setting("Shot range share of the map", Category = SettingCategories.RoomsAndMap, Description = "The farthest a shot flies in a room, as a share of its smaller side, so a shot never comes round the world at its shooter.", Min = 0.05, Max = 0.5, Step = 0.05, Unit = SettingUnits.Share)]
    public double ShotRangeShare { get; init; } = 0.4;

    /// <summary>The longest a snake is in a room, as a share of its width: half of it.</summary>
    [Setting("Snake length share of the map", Category = SettingCategories.RoomsAndMap, Description = "The longest a snake is in a room, as a share of the room's width; the longest of the size rules still caps it.", Min = 0.05, Max = 1, Step = 0.05, Unit = SettingUnits.Share)]
    public double SnakeLengthShare { get; init; } = 0.5;

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first property out of its range.</summary>
    public void EnsureValid()
    {
        if (MinShare is <= 0 or > 1 || double.IsNaN(MinShare))
            throw new ArgumentOutOfRangeException(nameof(MinShare), MinShare, "Must be above 0 and at most 1.");
        if (Unit < 0)
            throw new ArgumentOutOfRangeException(nameof(Unit), Unit, "Must not be negative.");
        if (ShotRangeShare is <= 0 or > 1 || double.IsNaN(ShotRangeShare))
            throw new ArgumentOutOfRangeException(nameof(ShotRangeShare), ShotRangeShare, "Must be above 0 and at most 1.");
        if (SnakeLengthShare is <= 0 or > 1 || double.IsNaN(SnakeLengthShare))
            throw new ArgumentOutOfRangeException(nameof(SnakeLengthShare), SnakeLengthShare, "Must be above 0 and at most 1.");
        SettingRanges.EnsureHolds(this);
    }
}
