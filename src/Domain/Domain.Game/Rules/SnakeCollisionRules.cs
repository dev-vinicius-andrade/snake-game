namespace Domain.Game.Rules;

public readonly record struct Point(double X, double Y);

/// <summary>
/// A snake as the rules see it. Segments are ordered tail to head, the head is the last one. <see cref="Width"/> is how wide its head and
/// body are; left at 0 the snake is as wide as the hit size. <see cref="HeadDirection"/> is the unit vector the head faces; when set,
/// only the front edge of the head counts for collision (the side with the eyes), so glancing blows from behind or the sides do not kill.
/// </summary>
public sealed record SnakeBody(Guid Id, IReadOnlyList<Point> Segments)
{
    public double Width { get; init; }

    /// <summary>Unit vector the head faces. Null means the full head square counts (legacy / tests without direction).</summary>
    public Point? HeadDirection { get; init; }

    internal double WidthOr(double hitSize) => Width > 0 ? Width : hitSize;
}

/// <summary>Decides which snakes die by running their head into another snake.</summary>
public sealed class SnakeCollisionRules
{
    /// <summary>
    /// A snake dies when its head overlaps any segment, head included, of a different snake. Each snake is as wide as it says, so a fat
    /// body is run into from farther away and a fat head is easier to clip.
    /// Own body is ignored. Evaluated on a frozen picture of all snakes, so the outcome
    /// does not depend on list order and a head-on hit kills both.
    /// </summary>
    public IReadOnlySet<Guid> FindCollided(IReadOnlyList<SnakeBody> snakes, double hitSize)
        => FindCollisions(snakes, hitSize).Keys.ToHashSet();

    /// <summary>The snakes that collided, each with the snake it ran into: the one whose body (or head) its head overlapped first.</summary>
    public IReadOnlyDictionary<Guid, Guid> FindCollisions(IReadOnlyList<SnakeBody> snakes, double hitSize)
        => FindCollisionDetails(snakes, hitSize).ToDictionary(d => d.VictimId, d => d.OtherId);

    /// <summary>
    /// The collisions with full detail: which segment was hit and whether it was the other snake's head. Used by the game service to build
    /// a death report for the dying player. Falls back to an empty list when there are fewer than two snakes or the hit size is invalid.
    /// </summary>
    public IReadOnlyList<CollisionDetail> FindCollisionDetails(IReadOnlyList<SnakeBody> snakes, double hitSize)
    {
        ArgumentNullException.ThrowIfNull(snakes);
        if (hitSize <= 0) throw new ArgumentOutOfRangeException(nameof(hitSize), hitSize, "Must be greater than zero.");

        var details = new List<CollisionDetail>();
        if (snakes.Count < 2) return details;
        var boxes = new Box[snakes.Count];
        for (var index = 0; index < snakes.Count; index++) boxes[index] = Box.Around(snakes[index].Segments);
        for (var index = 0; index < snakes.Count; index++)
        {
            var snake = snakes[index];
            if (snake.Segments.Count > 0 && SnakeRunIntoDetailed(snake, snakes, boxes, hitSize) is { } detail) details.Add(detail);
        }
        return details;
    }

    /// <summary>Which snake died, which snake it ran into, which segment of that snake was hit, and whether it was the head.</summary>
    public readonly record struct CollisionDetail(Guid VictimId, Guid OtherId, int SegmentIndex, bool HeadHit);

    private readonly record struct Box(double MinX, double MinY, double MaxX, double MaxY)
    {
        public static Box Around(IReadOnlyList<Point> points)
        {
            if (points.Count == 0) return new Box(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
            double minX = points[0].X, maxX = minX, minY = points[0].Y, maxY = minY;
            for (var index = 1; index < points.Count; index++)
            {
                var point = points[index];
                if (point.X < minX) minX = point.X; else if (point.X > maxX) maxX = point.X;
                if (point.Y < minY) minY = point.Y; else if (point.Y > maxY) maxY = point.Y;
            }
            return new Box(minX, minY, maxX, maxY);
        }

        public bool IsWithin(Point point, double reach)
            => point.X >= MinX - reach && point.X <= MaxX + reach && point.Y >= MinY - reach && point.Y <= MaxY + reach;
    }

    private static Guid? SnakeRunInto(SnakeBody snake, IReadOnlyList<SnakeBody> snakes, Box[] boxes, double hitSize)
        => SnakeRunIntoDetailed(snake, snakes, boxes, hitSize)?.OtherId;

    private static CollisionDetail? SnakeRunIntoDetailed(SnakeBody snake, IReadOnlyList<SnakeBody> snakes, Box[] boxes, double hitSize)
    {
        var head = snake.Segments[^1];
        var width = snake.WidthOr(hitSize);
        var direction = snake.HeadDirection;
        for (var index = 0; index < snakes.Count; index++)
        {
            var other = snakes[index];
            if (other.Id == snake.Id) continue;
            var otherWidth = other.WidthOr(hitSize);
            // Squares overlap while their middles are at most half of both sizes apart (see HitBox).
            if (!boxes[index].IsWithin(head, (width + otherWidth) / 2)) continue;
            var segments = other.Segments;
            for (var segment = 0; segment < segments.Count; segment++)
            {
                if (direction is { } dir)
                {
                    // Front edge only: project the target segment onto the head's facing direction and check only the
                    // forward half of the head square. A segment behind or to the side of the eyes does not count.
                    if (!FrontEdgeOverlaps(head, width, dir, segments[segment], otherWidth)) continue;
                }
                else if (!HitBox.Overlaps(head, width, segments[segment], otherWidth)) continue;
                var isHead = segment == segments.Count - 1;
                return new CollisionDetail(snake.Id, other.Id, segment, isHead);
            }
        }
        return null;
    }

    /// <summary>
    /// True when the target square overlaps the front edge of the head square. The front edge is the half of the head that faces
    /// <paramref name="direction"/>: a thin slab one pixel deep along the facing side. A segment must be in front of the head centre
    /// (dot product with the direction is positive) and within reach laterally to count.
    /// </summary>
    private static bool FrontEdgeOverlaps(Point head, double headSize, Point direction, Point target, double targetSize)
    {
        var dx = target.X - head.X;
        var dy = target.Y - head.Y;
        var reach = (headSize + targetSize) / 2;
        // Lateral distance: how far the target is perpendicular to the facing direction. Must be within combined half-widths.
        var lateral = Math.Abs(-direction.Y * dx + direction.X * dy);
        if (lateral > reach) return false;
        // Forward distance: how far ahead of the head centre the target is. Must be positive (in front) and within reach.
        var forward = direction.X * dx + direction.Y * dy;
        return forward >= 0 && forward <= reach;
    }
}
