namespace Domain.Game.Rules;

/// <summary>
/// Moves a snake body along the path its head took: every segment sits exactly one spacing behind the one in front of it,
/// measured along the trail of positions the head has been in. A body that follows the segment in front instead
/// (a rope) spirals in on itself when the snake runs in a circle, and the tail stops moving.
/// Distances are measured the short way around the world, so wrapping edges do not stretch the body.
/// </summary>
public sealed class SnakeBodyRules
{
    public BodyState Move(BodyState body, Point newHead, int targetLength, double spacing, WorldBounds world)
    {
        ArgumentNullException.ThrowIfNull(body);
        EnsurePositive(targetLength, nameof(targetLength));
        EnsurePositive(spacing, nameof(spacing));

        var trail = Trail.Extended(body, newHead, world);
        var count = Math.Max(body.Segments.Count, 1);
        var placed = PlaceAlongTrail(trail, count, spacing, world);
        var (segments, health) = Resize(placed, body.Health, targetLength);
        return new BodyState(segments, health, Trim(trail, Math.Max(count, targetLength) + 1, spacing, world));
    }

    /// <summary>
    /// The trail plus the new head, without copying it: a snake moves every tick and its trail has several points per segment.
    /// A snake that has no trail yet starts from its segments.
    /// </summary>
    private readonly struct Trail
    {
        private readonly IReadOnlyList<Point> _points;
        private readonly Point _head;
        private readonly bool _withHead;

        private Trail(IReadOnlyList<Point> points, Point head, bool withHead)
        {
            _points = points;
            _head = head;
            _withHead = withHead;
            Count = points.Count + (withHead ? 1 : 0);
        }

        public static Trail Extended(BodyState body, Point newHead, WorldBounds world)
        {
            var points = body.Trail.Count > 0 ? body.Trail : body.Segments;
            return new Trail(points, newHead, points.Count == 0 || Distance(points[points.Count - 1], newHead, world) > 0);
        }

        public int Count { get; }

        public Point this[int index] => _withHead && index == _points.Count ? _head : _points[index];

        /// <summary>The points from <paramref name="start"/> to the head, as an array of their own.</summary>
        public Point[] From(int start)
        {
            var kept = new Point[Count - start];
            for (var index = 0; index < kept.Length; index++) kept[index] = this[start + index];
            return kept;
        }
    }

    /// <summary>Segment positions, tail to head: the head at the end of the trail, the rest at multiples of the spacing along it.</summary>
    private static Point[] PlaceAlongTrail(Trail trail, int count, double spacing, WorldBounds world)
    {
        var placed = new Point[count];
        placed[count - 1] = trail[trail.Count - 1];
        var index = trail.Count - 1;
        var travelled = 0.0;
        for (var behind = 1; behind < count; behind++)
        {
            var wanted = behind * spacing;
            var length = 0.0;
            while (index > 0 && travelled + (length = Distance(trail[index], trail[index - 1], world)) < wanted)
            {
                travelled += length;
                index--;
            }
            // Past the oldest point: the extra segments stay stacked on the tail, as new segments do until the snake has grown into them.
            placed[count - 1 - behind] = index == 0 ? trail[0] : Interpolate(trail[index], trail[index - 1], (wanted - travelled) / length, world);
        }
        return placed;
    }

    /// <summary>Keeps only the part of the trail the body can still reach, plus one older point to interpolate toward.</summary>
    private static Point[] Trim(Trail trail, int segments, double spacing, WorldBounds world)
    {
        var needed = segments * spacing;
        var travelled = 0.0;
        for (var index = trail.Count - 1; index > 0; index--)
        {
            travelled += Distance(trail[index], trail[index - 1], world);
            if (travelled >= needed) return trail.From(index - 1);
        }
        return trail.From(0);
    }

    private static Point Interpolate(Point from, Point to, double fraction, WorldBounds world)
    {
        var dx = ShortestDelta(to.X - from.X, world.Width);
        var dy = ShortestDelta(to.Y - from.Y, world.Height);
        return new Point(Wrap(from.X + dx * fraction, world.Width), Wrap(from.Y + dy * fraction, world.Height));
    }

    private static double Distance(Point a, Point b, WorldBounds world)
    {
        var dx = ShortestDelta(a.X - b.X, world.Width);
        var dy = ShortestDelta(a.Y - b.Y, world.Height);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double ShortestDelta(double delta, double size)
    {
        if (delta > size / 2) return delta - size;
        return delta < -size / 2 ? delta + size : delta;
    }

    private static double Wrap(double value, double size)
        => (value % size + size) % size;

    /// <summary>
    /// The body at its new length, with a health for each segment. A body shorter than it should be grows by one segment, stacked on the
    /// tail and in full health; a longer one loses its tail. The health is matched from the head: a missing one is full health, an
    /// extra one at the tail is dropped.
    /// </summary>
    private static (IReadOnlyList<Point> Segments, IReadOnlyList<double> Health) Resize(Point[] placed, IReadOnlyList<double> health, int targetLength)
    {
        var length = placed.Length < targetLength ? placed.Length + 1 : targetLength;
        // How far a segment moves down the list: one when the body grows, less than nothing when it loses its tail.
        var shift = length - placed.Length;
        var healthShift = length - health.Count;
        var segments = shift == 0 ? placed : new Point[length];
        if (shift != 0)
            for (var index = 0; index < length; index++) segments[index] = placed[Math.Max(index - shift, 0)];
        if (healthShift == 0) return (segments, health);
        var aligned = new double[length];
        for (var index = 0; index < length; index++) aligned[index] = index - healthShift < 0 ? 1.0 : health[index - healthShift];
        return (segments, aligned);
    }

    private static void EnsurePositive(double value, string name)
    {
        if (value <= 0) throw new ArgumentOutOfRangeException(name, value, "Must be greater than zero.");
    }
}
