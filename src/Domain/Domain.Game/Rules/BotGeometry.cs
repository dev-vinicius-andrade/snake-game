namespace Domain.Game.Rules;

/// <summary>The measures a bot takes of what it sees: the short way round the world, which wraps.</summary>
internal static class BotGeometry
{
    /// <summary>From the head to a point, the short way round the world.</summary>
    public static Point Delta(BotView view, Point point)
        => new(Wrapped(point.X - view.Head.X, view.RoomWidth), Wrapped(point.Y - view.Head.Y, view.RoomHeight));

    /// <summary>From one point to another, the short way round a world of this size.</summary>
    public static Point Delta(Point from, Point to, double width, double height)
        => new(Wrapped(to.X - from.X, width), Wrapped(to.Y - from.Y, height));

    public static double Distance(BotView view, Point point) => Length(Delta(view, point));

    public static double AngleTo(BotView view, Point point)
    {
        var delta = Delta(view, point);
        return Math.Atan2(delta.Y, delta.X);
    }

    /// <summary>How far ahead of the head a point is along a heading, and how far to the side.</summary>
    public static (double Along, double Across) Along(BotView view, Point point, double angle)
    {
        var delta = Delta(view, point);
        var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
        return (delta.X * cos + delta.Y * sin, Math.Abs(delta.Y * cos - delta.X * sin));
    }

    public static double Wrapped(double delta, double size)
    {
        if (size <= 0) return delta;
        var turned = (delta % size + size) % size;
        return turned > size / 2 ? turned - size : turned;
    }

    public static double Length(Point delta) => Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);

    /// <summary>The angle in (-PI, PI].</summary>
    public static double Normalize(double angle) => Math.Atan2(Math.Sin(angle), Math.Cos(angle));

    public static double Radians(double degrees) => degrees * Math.PI / 180;
}
