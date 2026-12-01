using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Application.Game.Server.Services;

/// <summary>
/// The part of a room a player is sent: its screen around the head of its snake, and a margin. The world wraps, so distances are
/// measured the short way round.
/// </summary>
public readonly record struct ViewArea(double CenterX, double CenterY, double HalfWidth, double HalfHeight, double RoomWidth, double RoomHeight)
{
    /// <summary>
    /// How far past the edge of the screen things are still sent: the camera trails the head a little, the screen draws a moment in the
    /// past, and a fat snake reaches in from outside.
    /// </summary>
    public const double Margin = 250;

    /// <summary>Null when the player has no snake on the map or never said what its screen shows: it is then sent the whole room.</summary>
    public static ViewArea? Of(IPlayer viewer, ViewSize? size, IRoom room)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        ArgumentNullException.ThrowIfNull(room);
        if (size is not { } view || viewer.Path.Count == 0) return null;
        var head = viewer.Path[^1];
        return new ViewArea(head.X, head.Y, view.Width / 2 + Margin, view.Height / 2 + Margin, room.Width, room.Height);
    }

    public bool Sees(double x, double y)
        => Apart(x - CenterX, RoomWidth) <= HalfWidth && Apart(y - CenterY, RoomHeight) <= HalfHeight;

    /// <summary>Whether a spot is on the screen itself, not only in the margin round it.</summary>
    public bool OnScreen(double x, double y)
        => Apart(x - CenterX, RoomWidth) <= HalfWidth - Margin && Apart(y - CenterY, RoomHeight) <= HalfHeight - Margin;

    /// <summary>
    /// The same area on a grid of <paramref name="cell"/> units, a cell larger all round. What it holds changes when the head crosses
    /// into another cell and not with every step, which is what the foods need: they are sent again only when the set changes.
    /// </summary>
    public ViewArea SnappedTo(double cell)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cell);
        return this with
        {
            CenterX = Math.Round(CenterX / cell) * cell,
            CenterY = Math.Round(CenterY / cell) * cell,
            HalfWidth = HalfWidth + cell,
            HalfHeight = HalfHeight + cell,
        };
    }

    private static double Apart(double delta, double size)
    {
        var apart = Math.Abs(delta);
        if (size <= 0) return apart;
        apart %= size;
        return Math.Min(apart, size - apart);
    }
}
