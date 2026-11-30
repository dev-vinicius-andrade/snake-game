using System.Collections.Concurrent;
using Library.Commons.Game.Server.Entities.Hub.Events;

namespace Application.Game.Server.Services;

/// <summary>
/// What each connection was last told about the snakes of its view. Most of what a snapshot says of a snake besides its body seldom
/// changes: whose it is, its name, its colour, its perks, the cosmetics it wears. That was more than 500 bytes per snake, 30 times a second. A connection that
/// asked for it (<see cref="ViewSize.SnakeChanges"/>) is told those of a snake when the snake comes into its snapshots and when one of
/// them changes; in between the snake goes out without them (<see cref="Lean"/>) and the client keeps what it heard.
/// </summary>
public sealed class SnakesTold
{
    /// <summary>
    /// Every this many snapshots (5 seconds) a connection is told everything of every snake again, so a client that lost what it kept,
    /// however that came about, is not left without it.
    /// </summary>
    public const int FullEvery = 150;

    /// <summary>The snakes of the last snapshot made for a connection, as they were told in full. A snake that is not in it is forgotten.</summary>
    private sealed class Heard
    {
        public Dictionary<Guid, SnapshotSnake> Now = new();
        public Dictionary<Guid, SnapshotSnake> Before = new();
        public int SinceEverything;
    }

    private readonly ConcurrentDictionary<string, Heard> _heard = new();

    /// <summary>
    /// The snakes to send a connection: each without what the connection already heard of it, or as it is when the snake is new to the
    /// connection, changed, or it is time to tell everything again.
    /// </summary>
    /// <param name="snakes">The snakes of the snapshot of the connection, in full.</param>
    /// <param name="lean">
    /// The snakes of this snapshot of the room that were already made lean, by guid: what is left out is the same for every connection,
    /// so it is made once. Empty at the start of a snapshot of the room.
    /// </param>
    /// <param name="owned">Whether the list is this connection's alone and may be changed. A list that is shared is copied.</param>
    public List<SnapshotSnake> For(string connectionId, List<SnapshotSnake> snakes, Dictionary<Guid, SnapshotSnake> lean, bool owned)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionId);
        ArgumentNullException.ThrowIfNull(snakes);
        ArgumentNullException.ThrowIfNull(lean);
        var heard = _heard.GetOrAdd(connectionId, static _ => new Heard());
        (heard.Now, heard.Before) = (heard.Before, heard.Now);
        heard.Now.Clear();
        var everything = ++heard.SinceEverything >= FullEvery;
        if (everything) heard.SinceEverything = 0;
        var told = owned ? snakes : new List<SnapshotSnake>(snakes);
        for (var index = 0; index < told.Count; index++)
        {
            var snake = told[index];
            heard.Now[snake.Guid] = snake;
            if (everything || !heard.Before.TryGetValue(snake.Guid, out var was) || !SaysTheSame(was, snake)) continue;
            if (!lean.TryGetValue(snake.Guid, out var less)) lean[snake.Guid] = less = Lean(snake);
            told[index] = less;
        }
        heard.Before.Clear();
        return told;
    }

    public void Forget(string connectionId) => _heard.TryRemove(connectionId, out _);

    /// <summary>A snake without what seldom changes. It has no <see cref="SnapshotSnake.Id"/>: that is how a client tells.</summary>
    public static SnapshotSnake Lean(SnapshotSnake snake)
    {
        ArgumentNullException.ThrowIfNull(snake);
        return snake with { Id = null, Name = null, Color = null, Direction = null, Perks = null, PerkTiers = null, Skin = null, Glow = null, Wears = null };
    }

    public static bool IsLean(SnapshotSnake snake)
    {
        ArgumentNullException.ThrowIfNull(snake);
        return snake.Id is null;
    }

    /// <summary>Whether two snapshots of a snake say the same in what <see cref="Lean"/> leaves out.</summary>
    private static bool SaysTheSame(SnapshotSnake was, SnapshotSnake now)
        => was.Id == now.Id && was.Name == now.Name && was.Color == now.Color && was.Direction == now.Direction
           && was.Skin == now.Skin && was.Glow == now.Glow && was.Wears == now.Wears
           && Same(was.Perks, now.Perks) && Same(was.PerkTiers, now.PerkTiers);

    private static bool Same<T>(List<T>? one, List<T>? other)
    {
        if (ReferenceEquals(one, other)) return true;
        if (one is null || other is null || one.Count != other.Count) return false;
        var comparer = EqualityComparer<T>.Default;
        for (var index = 0; index < one.Count; index++)
            if (!comparer.Equals(one[index], other[index])) return false;
        return true;
    }

    /// <summary>
    /// The snapshot to send in place of <paramref name="waiting"/> and then <paramref name="next"/>, for a connection too slow to be sent
    /// each one: the newer, and what the older said of a snake that the newer leaves out because the older said it. Without this a
    /// snapshot that is skipped would take with it the only telling of a snake's name and colour.
    /// </summary>
    public static SnapshotEvent Merged(SnapshotEvent waiting, SnapshotEvent next)
    {
        ArgumentNullException.ThrowIfNull(waiting);
        ArgumentNullException.ThrowIfNull(next);
        // A list with a lean snake in it was made for one connection (see For), so it can be changed. The snakes themselves are shared.
        var snakes = next.Snakes;
        for (var index = 0; index < snakes.Count; index++)
        {
            var snake = snakes[index];
            if (!IsLean(snake)) continue;
            var said = waiting.Snakes.Find(other => other.Guid == snake.Guid);
            if (said is null || IsLean(said)) continue;
            snakes[index] = snake with
            {
                Id = said.Id, Name = said.Name, Color = said.Color, Direction = said.Direction, Perks = said.Perks, PerkTiers = said.PerkTiers,
                Skin = said.Skin, Glow = said.Glow, Wears = said.Wears
            };
        }
        return next;
    }
}
