namespace Domain.Game.Rules;

public readonly record struct ShotHit(int SegmentIndex, bool IsHead);

/// <summary>Where a shot lands on a snake: on its head or on one of its body segments.</summary>
public sealed class BodyShotRules
{
    /// <summary>
    /// The head wins over the body. Among body segments the one nearest to the head is hit. The shot is <paramref name="hitSize"/> wide and
    /// the snake <paramref name="bodyWidth"/> (the hit size when left out), so a fat snake is easier to hit.
    /// With <paramref name="cameFrom"/>, where the shot was a moment ago, the body shields the head: of the segments the shot touches,
    /// the one nearest to where it came from is hit, and the head only wins a tie.
    /// </summary>
    public ShotHit? FindHit(IReadOnlyList<Point> segments, Point shot, double hitSize, double? bodyWidth = null, Point? cameFrom = null)
    {
        var width = bodyWidth ?? hitSize;
        ArgumentNullException.ThrowIfNull(segments);
        if (segments.Count == 0) return null;

        var headIndex = segments.Count - 1;
        if (cameFrom is { } from) return FirstReached(segments, shot, hitSize, width, from);
        if (HitBox.Overlaps(segments[headIndex], width, shot, hitSize)) return new ShotHit(headIndex, true);

        for (var index = headIndex - 1; index >= 0; index--)
            if (HitBox.Overlaps(segments[index], width, shot, hitSize)) return new ShotHit(index, false);
        return null;
    }

    private static ShotHit? FirstReached(IReadOnlyList<Point> segments, Point shot, double hitSize, double width, Point from)
    {
        var headIndex = segments.Count - 1;
        var reached = -1;
        var nearest = double.MaxValue;
        for (var index = headIndex; index >= 0; index--)
        {
            if (!HitBox.Overlaps(segments[index], width, shot, hitSize)) continue;
            var dx = segments[index].X - from.X;
            var dy = segments[index].Y - from.Y;
            var distance = dx * dx + dy * dy;
            if (distance >= nearest) continue;
            nearest = distance;
            reached = index;
        }
        return reached < 0 ? null : new ShotHit(reached, reached == headIndex);
    }
}
