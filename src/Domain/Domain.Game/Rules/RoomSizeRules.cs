namespace Domain.Game.Rules;

/// <summary>The size of the map of a room, in world units.</summary>
public readonly record struct RoomSize(int Width, int Height);

/// <summary>
/// How big the map of a room is, and what follows from it (docs/ROOMS.md). A room is made for a number of people, its capacity, and the
/// area of its map is in proportion to it: a room for the most people a server takes has the full map, a room for 8 about a quarter of
/// it. The shape of the full map is kept, and a room for a few is never much smaller than <see cref="MinShare"/> of its width and height,
/// so it still plays. The size is worked out once, when the room is made, and kept for its life.
/// </summary>
public static class RoomSizeRules
{
    /// <summary>The least share of the full width and height a room gets, however few it is for.</summary>
    public const double MinShare = 0.4;

    /// <summary>
    /// Every side of a smaller room is a whole number of these world units: a multiple of the head size (15), so the maze blocks and the
    /// steps of a snake fit it, and of the floor grid the client draws (120), so the grid is seamless where the world wraps.
    /// </summary>
    public const int Unit = 120;

    /// <summary>The longest a shot flies in a room, as a share of its smaller side, so a shot never comes round the world at its shooter.</summary>
    public const double ShotRangeShare = 0.4;

    /// <summary>
    /// The map of a room for <paramref name="capacity"/> people, when the full map (<paramref name="fullWidth"/> by
    /// <paramref name="fullHeight"/>) is for <paramref name="fullCapacity"/>. A capacity of zero or less (the server default), or of the full
    /// capacity or more, is the full map as it is. Each side is rounded to a whole number of <paramref name="unit"/>s.
    /// </summary>
    public static RoomSize For(int capacity, int fullWidth, int fullHeight, int fullCapacity, int unit = Unit)
    {
        if (capacity <= 0 || fullCapacity <= 0 || capacity >= fullCapacity || fullWidth <= 0 || fullHeight <= 0)
            return new RoomSize(fullWidth, fullHeight);
        var share = Math.Max(MinShare, Math.Sqrt((double)capacity / fullCapacity));
        return new RoomSize(Rounded(fullWidth * share, fullWidth, unit), Rounded(fullHeight * share, fullHeight, unit));
    }

    private static int Rounded(double size, int full, int unit)
    {
        if (unit <= 0) return Math.Clamp((int)Math.Round(size, MidpointRounding.AwayFromZero), 1, full);
        var units = (int)Math.Round(size / unit, MidpointRounding.AwayFromZero);
        return Math.Clamp(units * unit, Math.Min(unit, full), full);
    }

    /// <summary>
    /// The most foods a room keeps on its map: <paramref name="maxFoods"/> on the full map, and as much less as its area is smaller, at
    /// least one. A room or a full map without a size keeps <paramref name="maxFoods"/>.
    /// </summary>
    public static int FoodsFor(int maxFoods, int width, int height, int fullWidth, int fullHeight)
    {
        if (maxFoods <= 0) return 0;
        if (width <= 0 || height <= 0 || fullWidth <= 0 || fullHeight <= 0) return maxFoods;
        var share = Math.Min(1, (double)width * height / ((double)fullWidth * fullHeight));
        return Math.Max(1, (int)Math.Round(maxFoods * share, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// The most segments a snake has in a room <paramref name="width"/> wide: half the width, at <paramref name="spacing"/> world units a
    /// segment. No limit when either is unknown.
    /// </summary>
    public static int SnakeLengthLimit(int width, double spacing)
        => width <= 0 || !(spacing > 0) ? int.MaxValue : (int)Math.Floor(width / 2.0 / spacing);

    /// <summary>The farthest a shot flies in a room: <see cref="ShotRangeShare"/> of its smaller side. No limit for a room without a size.</summary>
    public static double ShotRangeLimit(int width, int height)
        => width <= 0 || height <= 0 ? double.PositiveInfinity : ShotRangeShare * Math.Min(width, height);

    /// <summary>
    /// Whether an area of an event of this <paramref name="radius"/> fits the room: it is no wider than its smaller side. An event that
    /// does not fit is not started in that room. A room without a size holds anything.
    /// </summary>
    public static bool Holds(int width, int height, double radius)
        => width <= 0 || height <= 0 || 2 * radius <= Math.Min(width, height);
}
