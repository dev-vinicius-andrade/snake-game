namespace Domain.Game.Rules;

public readonly record struct Point(double X, double Y);

/// <summary>
/// A snake as the rules see it. Segments are ordered tail to head, the head is the last one. <see cref="Width"/> is how wide its head and
/// body are; left at 0 the snake is as wide as the hit size.
/// </summary>
public sealed record SnakeBody(Guid Id, IReadOnlyList<Point> Segments)
{
    public double Width { get; init; }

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
    {
        ArgumentNullException.ThrowIfNull(snakes);
        if (hitSize <= 0) throw new ArgumentOutOfRangeException(nameof(hitSize), hitSize, "Must be greater than zero.");

        var collisions = new Dictionary<Guid, Guid>();
        if (snakes.Count < 2) return collisions;
        // The box around each body, once: a head is tested against the segments of a snake only when it is at its box.
        var boxes = new Box[snakes.Count];
        for (var index = 0; index < snakes.Count; index++) boxes[index] = Box.Around(snakes[index].Segments);
        for (var index = 0; index < snakes.Count; index++)
        {
            var snake = snakes[index];
            if (snake.Segments.Count > 0 && SnakeRunInto(snake, snakes, boxes, hitSize) is { } other) collisions[snake.Id] = other;
        }
        return collisions;
    }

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
    {
        var head = snake.Segments[^1];
        var width = snake.WidthOr(hitSize);
        for (var index = 0; index < snakes.Count; index++)
        {
            var other = snakes[index];
            if (other.Id == snake.Id) continue;
            var otherWidth = other.WidthOr(hitSize);
            // Squares overlap while their middles are at most half of both sizes apart (see HitBox).
            if (!boxes[index].IsWithin(head, (width + otherWidth) / 2)) continue;
            var segments = other.Segments;
            for (var segment = 0; segment < segments.Count; segment++)
                if (HitBox.Overlaps(head, width, segments[segment], otherWidth)) return other.Id;
        }
        return null;
    }
}
