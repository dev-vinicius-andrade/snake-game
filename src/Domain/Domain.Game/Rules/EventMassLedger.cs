using System.Collections.Concurrent;

namespace Domain.Game.Rules;

/// <summary>
/// The one counted path for mass an event creates from nothing (docs/CUSTOM_EVENTS.md, section 2): a pot, hold pay, reward mass. It grants at
/// most <see cref="CustomEventLimits.MaxMintedMassPerEvent"/> to one event and <see cref="CustomEventLimits.MaxMintedMassPerRoomHour"/> to one
/// room in any hour; past either the event pays nothing more. Food that falls is not counted here: it has its own caps. The blocks of step 1
/// create no mass, so nothing pays through it yet; the blocks that pay (later steps) must.
/// </summary>
public sealed class EventMassLedger(long perEvent = CustomEventLimits.MaxMintedMassPerEvent, long perRoomHour = CustomEventLimits.MaxMintedMassPerRoomHour)
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    private sealed class Room
    {
        public readonly Queue<(DateTimeOffset At, long Mass)> Paid = new();
        public readonly Dictionary<int, long> ByEvent = [];
        public long LastHour;
    }

    private readonly ConcurrentDictionary<Guid, Room> _rooms = new();

    /// <summary>How much of <paramref name="mass"/> event <paramref name="instance"/> of the room may create now; it is counted as created.</summary>
    public long Grant(Guid room, int instance, long mass, DateTimeOffset now)
    {
        if (mass <= 0) return 0;
        var ledger = _rooms.GetOrAdd(room, _ => new Room());
        lock (ledger)
        {
            while (ledger.Paid.TryPeek(out var oldest) && now - oldest.At >= Hour) ledger.LastHour -= ledger.Paid.Dequeue().Mass;
            var byEvent = ledger.ByEvent.GetValueOrDefault(instance);
            var granted = Math.Max(0, Math.Min(mass, Math.Min(perEvent - byEvent, perRoomHour - ledger.LastHour)));
            if (granted == 0) return 0;
            ledger.ByEvent[instance] = byEvent + granted;
            ledger.LastHour += granted;
            ledger.Paid.Enqueue((now, granted));
            return granted;
        }
    }

    /// <summary>An event that ended needs no count of its own any more.</summary>
    public void Ended(Guid room, int instance)
    {
        if (!_rooms.TryGetValue(room, out var ledger)) return;
        lock (ledger) ledger.ByEvent.Remove(instance);
    }

    /// <summary>A room that closed.</summary>
    public void Forget(Guid room) => _rooms.TryRemove(room, out _);
}
