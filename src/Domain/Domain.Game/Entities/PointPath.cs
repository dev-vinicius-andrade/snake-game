using System.Collections;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Entities;

/// <summary>The smallest box around the points of a path.</summary>
public sealed record PathBounds(double MinX, double MinY, double MaxX, double MaxY)
{
    /// <summary>False when the point is farther than <paramref name="reach"/> from the box on either axis, so from every point of the path.</summary>
    public bool IsWithin(double x, double y, double reach)
        => x >= MinX - reach && x <= MaxX + reach && y >= MinY - reach && y <= MaxY + reach;

    /// <summary>
    /// The same in a world that wraps, where far is measured the short way round: false when the point is farther than the reach
    /// from the box on either axis, whichever way round. A box as wide as the world is near everything on that axis.
    /// </summary>
    public bool IsWithin(double x, double y, double reachX, double reachY, double worldWidth, double worldHeight)
        => Apart(MinX, MaxX, x, worldWidth) <= reachX && Apart(MinY, MaxY, y, worldHeight) <= reachY;

    /// <summary>How far a point is from a stretch of one axis, the short way round a world of this size (0 or less: it does not wrap).</summary>
    private static double Apart(double from, double to, double point, double size)
    {
        var apart = Outside(from, to, point);
        if (size <= 0 || apart == 0) return apart;
        if (to - from >= size) return 0;
        return Math.Min(apart, Math.Min(Outside(from, to, point + size), Outside(from, to, point - size)));
    }

    private static double Outside(double from, double to, double point)
        => point < from ? from - point : point > to ? point - to : 0;
}

/// <summary>
/// The body (or the trail) of a snake as the rules compute it: plain points in one array, shown as the list of positions the rest of
/// the code reads. A snake moves 60 times a second, and a list of position objects meant a new object for every body and trail point
/// of every snake on every tick. Code that reads many points should take <see cref="Points"/>; reading through the list gives a new
/// position object for each point read. The length never changes: a body that grows or shrinks gets a new path.
/// </summary>
public sealed class PointPath : IList<IPointAxis>
{
    private readonly Point[] _points;
    private PathBounds? _bounds;

    public PointPath(Point[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        _points = points;
    }

    /// <summary>The points themselves, tail first. Shared, not a copy: read them, do not change them.</summary>
    public Point[] Points => _points;

    /// <summary>The box around the points, worked out the first time it is asked for. Null for an empty path.</summary>
    public PathBounds? Bounds => _points.Length == 0 ? null : _bounds ??= BoundsOf(_points);

    private static PathBounds BoundsOf(Point[] points)
    {
        double minX = points[0].X, maxX = minX, minY = points[0].Y, maxY = minY;
        for (var index = 1; index < points.Length; index++)
        {
            var point = points[index];
            if (point.X < minX) minX = point.X; else if (point.X > maxX) maxX = point.X;
            if (point.Y < minY) minY = point.Y; else if (point.Y > maxY) maxY = point.Y;
        }
        return new PathBounds(minX, minY, maxX, maxY);
    }

    public int Count => _points.Length;

    public bool IsReadOnly => false;

    public IPointAxis this[int index]
    {
        get => new PointAxis { X = _points[index].X, Y = _points[index].Y };
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _points[index] = new Point(value.X, value.Y);
            _bounds = null;
        }
    }

    public int IndexOf(IPointAxis item)
    {
        if (item is null) return -1;
        for (var index = 0; index < _points.Length; index++)
            if (_points[index].X == item.X && _points[index].Y == item.Y) return index;
        return -1;
    }

    public bool Contains(IPointAxis item) => IndexOf(item) >= 0;

    public void CopyTo(IPointAxis[] array, int arrayIndex)
    {
        ArgumentNullException.ThrowIfNull(array);
        for (var index = 0; index < _points.Length; index++) array[arrayIndex + index] = this[index];
    }

    public IEnumerator<IPointAxis> GetEnumerator()
    {
        for (var index = 0; index < _points.Length; index++) yield return this[index];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static NotSupportedException FixedLength() => new("The length of a path does not change: give the snake a new path.");

    public void Add(IPointAxis item) => throw FixedLength();

    public void Insert(int index, IPointAxis item) => throw FixedLength();

    public bool Remove(IPointAxis item) => throw FixedLength();

    public void RemoveAt(int index) => throw FixedLength();

    public void Clear() => throw FixedLength();
}
