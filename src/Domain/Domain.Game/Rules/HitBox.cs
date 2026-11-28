namespace Domain.Game.Rules;

internal static class HitBox
{
    /// <summary>Axis aligned squares of the given size anchored at the points; touching counts as overlap.</summary>
    internal static bool Overlaps(Point first, Point second, double size)
        => first.X <= second.X + size && first.X + size >= second.X
        && first.Y <= second.Y + size && first.Y + size >= second.Y;

    /// <summary>
    /// Squares of different sizes around the same middles as the ones anchored at the points (a snake gets wider around its middle, its
    /// points stay where they are): they overlap while the points are at most half of both sizes apart. Touching counts.
    /// </summary>
    internal static bool Overlaps(Point first, double firstSize, Point second, double secondSize)
    {
        var reach = (firstSize + secondSize) / 2;
        return Math.Abs(first.X - second.X) <= reach && Math.Abs(first.Y - second.Y) <= reach;
    }
}
