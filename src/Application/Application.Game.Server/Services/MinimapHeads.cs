using System.Collections.Concurrent;
using Domain.Game.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Application.Game.Server.Services;

/// <summary>
/// Where the snakes of a room are, as coarse as a minimap needs and no more: the heads, each as the cell of a grid <see cref="Columns"/>
/// wide laid over the room, so a dot says "about there" and never "exactly there" (docs/GAME_DESIGN.md, the minimap). The same list goes to
/// everyone in the room, built once for it. It is one whole number a living snake and nothing else about it: a bot and a person, a
/// snake under birth protection and one without, are the same entry, and the cells are listed in order, so the order tells nothing either.
/// </summary>
public static class MinimapHeads
{
    /// <summary>Cells across the room. The cells are square, so the room is as many rows as its height holds.</summary>
    public const int Columns = 64;

    /// <summary>
    /// The list the snapshot carries as <c>mm</c>: first the number of columns, then the cells of the heads from the lowest up, each as
    /// its distance from the one before (the first from 0). A cell is <c>row * columns + column</c>. Null when no snake is alive.
    /// </summary>
    public static List<int>? Of(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        double width = gameState.Room.Width, height = gameState.Room.Height;
        if (!(width > 0) || !(height > 0)) return null;
        var cell = width / Columns;
        var rows = Math.Max(1, (int)Math.Ceiling(height / cell));
        List<int>? cells = null;
        foreach (var player in gameState.Players.Values)
        {
            if (!player.IsAlive || player.Path.Count == 0) continue;
            var (x, y) = HeadOf(player.Path);
            if (double.IsNaN(x) || double.IsNaN(y)) continue;
            var column = Math.Clamp((int)(Wrap(x, width) / cell), 0, Columns - 1);
            var row = Math.Clamp((int)(Wrap(y, height) / cell), 0, rows - 1);
            (cells ??= new List<int>(gameState.Players.Count)).Add(row * Columns + column);
        }
        if (cells is null) return null;
        cells.Sort();
        var list = new List<int>(cells.Count + 1) { Columns };
        var previous = 0;
        foreach (var at in cells)
        {
            list.Add(at - previous);
            previous = at;
        }
        return list;
    }

    private static (double X, double Y) HeadOf(IList<IPointAxis> path)
    {
        if (path is PointPath points)
        {
            var head = points.Points[^1];
            return (head.X, head.Y);
        }
        var last = path[^1];
        return (last.X, last.Y);
    }

    private static double Wrap(double value, double size)
    {
        var wrapped = value % size;
        return wrapped < 0 ? wrapped + size : wrapped;
    }
}

/// <summary>
/// Tells a room when it is time to put the minimap list in a snapshot: about twice a second of game time, each room on its own. The
/// list is for where the crowd is, and a dot that is half a second old still says that.
/// </summary>
public sealed class MinimapGate
{
    /// <summary>How often the list is sent, in milliseconds of game time.</summary>
    public const long EveryMs = 500;

    private readonly ConcurrentDictionary<Guid, long> _last = new();

    /// <summary>True the first time a room asks and then once for each half second of its game time.</summary>
    public bool IsDue(Guid roomId, long gameMs)
    {
        var slot = gameMs / EveryMs;
        if (_last.TryGetValue(roomId, out var last) && last == slot) return false;
        _last[roomId] = slot;
        return true;
    }

    /// <summary>A room that closed: its place is let go.</summary>
    public void Forget(Guid roomId) => _last.TryRemove(roomId, out _);
}
