using System.Collections.Concurrent;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Server.Entities.Hub.Events;

namespace Application.Game.Server.Services;

/// <summary>
/// Which custom events each connection was told the look of (<see cref="EventBeginEvent"/>), so it is told once: when an event begins, or
/// when the player comes into a room where one runs; and told <see cref="EventEndEvent"/> when it is over.
/// </summary>
public sealed class CustomEventsTold
{
    private sealed class Told
    {
        public Guid Room;
        public readonly HashSet<int> Events = [];
    }

    private readonly ConcurrentDictionary<string, Told> _told = new();

    /// <summary>What to tell the connection now: the looks of the events of the room it was not told of, and the ends of those that are over.</summary>
    public (IReadOnlyList<EventBeginEvent> Begun, IReadOnlyList<EventEndEvent> Ended) NewsOf(string connectionId, IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var running = gameState.CustomEvents;
        if (running is null || (running.IsEmpty && !_told.ContainsKey(connectionId))) return ([], []);
        var told = _told.GetOrAdd(connectionId, _ => new Told { Room = gameState.Room.Guid });
        lock (told)
        {
            if (told.Room != gameState.Room.Guid)
            {
                // Another room: the ids of the old one mean nothing here.
                told.Room = gameState.Room.Guid;
                told.Events.Clear();
            }
            var ended = told.Events.Where(id => !running.ContainsKey(id)).Order().Select(id => new EventEndEvent { I = id }).ToList();
            foreach (var end in ended) told.Events.Remove(end.I);
            var begun = running.Values.Where(custom => told.Events.Add(custom.Id)).OrderBy(custom => custom.Id).Select(BeginOf).ToList();
            if (told.Events.Count == 0) _told.TryRemove(connectionId, out _);
            return (begun, ended);
        }
    }

    public void Forget(string connectionId) => _told.TryRemove(connectionId, out _);

    /// <summary>The message that tells the look of a custom event: plain values, the texts as the administrator typed them.</summary>
    public static EventBeginEvent BeginOf(WorldCustomEvent custom)
    {
        ArgumentNullException.ThrowIfNull(custom);
        var look = custom.Look;
        return new EventBeginEvent
        {
            I = custom.Id,
            N = new EventText { En = look.NameEn, Pt = look.NamePt },
            Ic = look.Icon,
            Col = look.Colour,
            Snd = look.Sound,
            Tx = look.TextEn is null ? null : new EventText { En = look.TextEn, Pt = look.TextPt },
            Tint = look is { TintColour: { } colour, TintAlpha: > 0 } ? new EventTint { C = colour, A = look.TintAlpha!.Value } : null,
            Cmp = look.Compass && custom.HasArea,
        };
    }
}
