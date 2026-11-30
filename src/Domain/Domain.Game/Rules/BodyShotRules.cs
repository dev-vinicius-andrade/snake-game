namespace Domain.Game.Rules;

public readonly record struct ShotHit(int SegmentIndex, bool IsHead);

/// <summary>
/// What a shot did to a body. <paramref name="Fallen"/>: the segments a break cut off, from the tail to the one that broke; empty when
/// nothing broke.
/// </summary>
public sealed record ShotDamageOutcome(BodyState Body, Point? BrokenAt, IReadOnlyList<Point> Fallen)
{
    public bool SegmentBroken => BrokenAt.HasValue;
}

/// <summary>Where a shot lands on a snake and what the damage does to a body segment.</summary>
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

    /// <summary>
    /// Subtracts damage (in HP) from a body segment. A segment that reaches 0 HP breaks when <paramref name="canBreak"/> is true,
    /// otherwise it stays at 0 HP. A break cuts the snake there: the broken segment and everything behind it fall off, but the snake
    /// keeps at least <paramref name="keep"/> segments (then the broken one stays, whole again). The head is never damaged this way.
    /// </summary>
    public ShotDamageOutcome ApplyDamage(BodyState body, int segmentIndex, double damage, double maxHp, bool canBreak, int keep = 1)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (segmentIndex < 0 || segmentIndex >= body.Segments.Count - 1)
            throw new ArgumentOutOfRangeException(nameof(segmentIndex), segmentIndex, "Must be a body segment, not the head.");
        if (damage < 0) throw new ArgumentOutOfRangeException(nameof(damage), damage, "Must not be negative.");

        var hurt = SegmentHealth.Of(body.Health[segmentIndex] * maxHp, maxHp).TakeDamage(damage);
        return hurt.IsBroken && canBreak
            ? Cut(body, segmentIndex, Math.Max(keep, 1))
            : new ShotDamageOutcome(body with { Health = Replace(body.Health, segmentIndex, hurt.Ratio) }, null, []);
    }

    private static ShotDamageOutcome Cut(BodyState body, int segmentIndex, int keep)
    {
        var fallen = Math.Clamp(body.Segments.Count - keep, 1, segmentIndex + 1);
        var health = body.Health.Skip(fallen).ToArray();
        if (fallen <= segmentIndex) health[segmentIndex - fallen] = 1;
        return new ShotDamageOutcome(
            body with { Segments = body.Segments.Skip(fallen).ToArray(), Health = health },
            body.Segments[segmentIndex],
            body.Segments.Take(fallen).ToArray());
    }

    private static double[] Replace(IReadOnlyList<double> items, int index, double value)
        => items.Select((item, position) => position == index ? value : item).ToArray();
}
