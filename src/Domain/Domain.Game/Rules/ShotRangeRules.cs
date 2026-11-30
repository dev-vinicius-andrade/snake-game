namespace Domain.Game.Rules;

/// <summary>
/// How far a shot flies: its range, whatever direction it was fired in. The world wraps, so a shot with a range goes round the edge
/// like a snake does; only a shot without one ends at the edge of the room.
/// </summary>
public sealed class ShotRangeRules
{
    /// <summary>
    /// The range of a shot: the base, times what the snake that fires it adds (<paramref name="factor"/>, 1 for nothing). Never less
    /// than the base, and never more than <paramref name="maxFactor"/> times it, whatever adds up.
    /// </summary>
    public static double Range(double baseRange, double factor, double maxFactor)
        => baseRange * Math.Clamp(factor, 1, Math.Max(1, maxFactor));

    /// <summary>A point of the world that wraps: one past an edge is as far in from the other side.</summary>
    public static Point Wrapped(Point point, double width, double height)
        => new(Wrap(point.X, width), Wrap(point.Y, height));

    private static double Wrap(double value, double size) => size > 0 ? ((value % size) + size) % size : value;

    /// <summary>
    /// Where a shot from <paramref name="origin"/> along <paramref name="axis"/> ends: <paramref name="range"/> away, which may be past
    /// the edge of the room (the world wraps, see <see cref="Wrapped"/>). Without a range it flies to the edge and ends there.
    /// </summary>
    public Point EndPoint(Point origin, Point axis, double width, double height, double range = double.PositiveInfinity)
    {
        if (!(range > 0)) throw new ArgumentOutOfRangeException(nameof(range), range, "Must be greater than zero.");
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width), width, "Must be greater than zero.");
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height), height, "Must be greater than zero.");

        // The axis may not be of length 1, and the range is a distance: the way along the axis is the range over its length.
        var length = Math.Sqrt(axis.X * axis.X + axis.Y * axis.Y);
        if (!double.IsInfinity(range))
            return length > 0 ? new Point(origin.X + axis.X * range / length, origin.Y + axis.Y * range / length) : origin;

        var distance = Math.Min(DistanceToEdge(origin.X, axis.X, width), DistanceToEdge(origin.Y, axis.Y, height));
        if (double.IsInfinity(distance)) return origin;

        var travel = Math.Max(0, distance);
        return new Point(origin.X + axis.X * travel, origin.Y + axis.Y * travel);
    }

    /// <summary>True once the shot has travelled as far from its start as the end point is.</summary>
    public bool HasReachedEnd(Point origin, Point current, Point end)
        => Distance(origin, current) >= Distance(origin, end) - 1e-9;

    private static double DistanceToEdge(double position, double axis, double size)
    {
        if (axis > 0) return (size - position) / axis;
        return axis < 0 ? -position / axis : double.PositiveInfinity;
    }

    private static double Distance(Point from, Point to)
        => Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
}
