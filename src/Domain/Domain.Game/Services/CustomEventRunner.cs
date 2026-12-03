using System.Collections.Concurrent;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Domain.Game.Services;

/// <summary>Why a custom event was ended before its time, for the log.</summary>
public sealed record CustomEventFailure(Guid Room, string EventId, string Reason, Exception? Exception, bool SwitchedOff);

/// <summary>What starting a custom event in a room by hand came to.</summary>
public enum CustomEventStart
{
    Started,
    /// <summary>It cannot start there now: off in the room, nobody in it, it is going already, or two custom events are.</summary>
    NotNow,
    /// <summary>No recipe has that id.</summary>
    Unknown
}

/// <summary>
/// Runs the custom events of a room (docs/CUSTOM_EVENTS.md), next to the runners of the built-in events: each recipe on its own schedule
/// (<see cref="EventSchedule"/>), at most <see cref="CustomEventLimits.MaxRunningPerRoom"/> at once with a quiet gap after each. Its blocks reuse
/// what exists: marked strikes go into <see cref="IGameState.Strikes"/> and fall through <see cref="IGameStateService.StrikeArea(IGameState, double, double, double, WorldStrikeKind, bool)"/>,
/// food falls into the food field, an area effect is a power-up refreshed while a snake is inside. An event that throws or goes over its time
/// budget is ended and cleared and the room goes on. Call <see cref="Update"/> from the game loop of the room, every frame.
/// </summary>
public sealed class CustomEventRunner
{
    private readonly WorldEventRules _rules;
    private readonly CustomEventCatalog _catalog;
    private readonly IGameStateService _gameStates;
    private readonly TimeProvider _time;
    private readonly Func<double> _random;
    private readonly EventSchedule _schedule;
    private readonly Action<CustomEventFailure>? _failed;
    private readonly ConcurrentDictionary<Guid, RoomEvents> _rooms = new();

    private sealed class RoomEvents
    {
        public readonly Dictionary<string, EventWindow> Windows = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, Running> Running = new(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Asked = new(StringComparer.OrdinalIgnoreCase);
        public int NextId = 1;
        public DateTimeOffset QuietUntil = DateTimeOffset.MinValue;
    }

    private sealed class Running(int id, CustomEventDefinition definition, CustomEventArea area, DateTimeOffset onAt, DateTimeOffset endsAt)
    {
        public int Id { get; } = id;
        public CustomEventDefinition Definition { get; } = definition;
        public CustomEventArea Area { get; } = area;
        public DateTimeOffset OnAt { get; } = onAt;
        public DateTimeOffset EndsAt { get; } = endsAt;
        public List<EffectRun> Effects { get; } = definition.Effects.Select(effect => new EffectRun(effect)).ToList();
        public int SlowTicks { get; set; }
        public int FoodDropped { get; set; }
    }

    private sealed class EffectRun(CustomEventEffect effect)
    {
        public CustomEventEffect Effect { get; } = effect;
        public Queue<DateTimeOffset>? Moments { get; set; }
        public List<(Guid Id, WorldStrike Strike)> Marked { get; } = [];
        public DateTimeOffset? PouredAt { get; set; }
        public double Carry { get; set; }
        public DateTimeOffset NextRefresh { get; set; } = DateTimeOffset.MinValue;
    }

    /// <param name="random">Gives numbers from 0 up to 1: intervals, areas, spots. Defaults to the shared generator.</param>
    /// <param name="failed">Told of every event ended for a failure.</param>
    public CustomEventRunner(WorldEventRules rules, CustomEventCatalog catalog, IGameStateService gameStates, TimeProvider time,
        Func<double>? random = null, Action<CustomEventFailure>? failed = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(gameStates);
        ArgumentNullException.ThrowIfNull(time);
        _rules = rules;
        _catalog = catalog;
        _gameStates = gameStates;
        _time = time;
        _random = random ?? Random.Shared.NextDouble;
        _schedule = new EventSchedule(_random);
        _failed = failed;
    }

    /// <summary>Moves every custom event of the room on. Returns the snakes their strikes killed, to be told and removed with the others.</summary>
    public IReadOnlyList<IPlayer> Update(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var room = gameState.Room;
        if (gameState.Players.Count == 0)
        {
            Forget(gameState);
            return [];
        }
        var events = _rooms.GetOrAdd(room.Guid, _ => new RoomEvents());
        var died = new List<IPlayer>();
        lock (events)
        {
            var options = _rules.OptionsFor(room);
            var now = _time.GetUtcNow();
            StopRemoved(gameState, events);
            foreach (var definition in _catalog.Events)
            {
                if (!CanHappen(definition, room, options.Enabled))
                {
                    Stop(gameState, events, definition.Id);
                    events.Windows.Remove(definition.Id);
                    events.Asked.Remove(definition.Id);
                    continue;
                }
                if (events.Running.TryGetValue(definition.Id, out var running)) died.AddRange(Run(gameState, events, running, now));
                else Schedule(gameState, events, definition, now);
            }
        }
        return died;
    }

    /// <summary>
    /// Starts the recipe in the room now (the admin's "Start now"), even with fewer players than it asks for and inside the quiet gap. It
    /// must be on in the room (a Trial one switched on there), somebody in the room, not going already, and fewer than two going.
    /// </summary>
    public CustomEventStart Trigger(IGameState gameState, string id)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (_catalog.Find(id) is not { } definition) return CustomEventStart.Unknown;
        var room = gameState.Room;
        if (gameState.Players.Count == 0 || !CanHappen(definition, room, _rules.OptionsFor(room).Enabled)) return CustomEventStart.NotNow;
        var events = _rooms.GetOrAdd(room.Guid, _ => new RoomEvents());
        lock (events)
        {
            if (events.Running.ContainsKey(definition.Id) || events.Running.Count >= CustomEventLimits.MaxRunningPerRoom) return CustomEventStart.NotNow;
            events.Windows[definition.Id] = EventWindow.None with { NextAt = _time.GetUtcNow() };
            events.Asked.Add(definition.Id);
            return CustomEventStart.Started;
        }
    }

    /// <summary>Whether the custom event running in the room as <paramref name="instance"/> has a block of strikes (for the rule mechanics' EnterEvent).</summary>
    public bool MarksStrikes(IGameState gameState, int instance)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (!_rooms.TryGetValue(gameState.Room.Guid, out var events)) return false;
        lock (events)
        {
            foreach (var (_, running) in events.Running)
            {
                if (running.Id != instance) continue;
                foreach (var effect in running.Definition.Effects)
                    if (effect.Block == CustomEventBlock.Strikes) return true;
                return false;
            }
        }
        return false;
    }

    /// <summary>Whether the recipe may run in the room: world events on there, the recipe on there, not switched off here, and its area fits.</summary>
    private bool CanHappen(CustomEventDefinition definition, IRoom room, bool worldEvents)
        => worldEvents && definition.AppliesTo(room) && !_catalog.IsSwitchedOff(definition.Id)
           && RoomSizeRules.Holds(room.Width, room.Height, CustomEventRules.ReachOf(definition));

    private void Schedule(IGameState gameState, RoomEvents events, CustomEventDefinition definition, DateTimeOffset now)
    {
        var window = events.Windows.GetValueOrDefault(definition.Id, EventWindow.None);
        var asked = events.Asked.Contains(definition.Id);
        var full = events.Running.Count >= CustomEventLimits.MaxRunningPerRoom;
        var players = full ? 0 : asked ? int.MaxValue : now < events.QuietUntil ? 0 : gameState.Players.Count;
        var step = _schedule.Step(definition, masterEnabled: true, window, now, players, definition.TotalSeconds);
        events.Windows[definition.Id] = step.State;
        if (step.Action != ScheduleAction.Begin) return;
        events.Asked.Remove(definition.Id);
        Begin(gameState, events, definition, now);
    }

    private void Begin(IGameState gameState, RoomEvents events, CustomEventDefinition definition, DateTimeOffset now)
    {
        var room = gameState.Room;
        var area = CustomEventRules.AreaFor(definition, room.Width, room.Height, HeadsOf(gameState), _random);
        var running = new Running(events.NextId++, definition, area, now.AddSeconds(definition.WarningSeconds), now.AddSeconds(definition.TotalSeconds));
        events.Running[definition.Id] = running;
        var look = new CustomEventLook(definition.NameEn, Blank(definition.NamePt), Blank(definition.TextEn), Blank(definition.TextPt), definition.Icon,
            definition.Colour, definition.Sound, definition.TintColour, definition.TintAlpha, definition.Compass);
        gameState.CustomEvents[running.Id] = new WorldCustomEvent(running.Id, look, running.OnAt, running.EndsAt, area.X, area.Y, area.Radius);
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>One frame of a running event, guarded: what throws or is too slow ends it, and the room goes on.</summary>
    private IReadOnlyList<IPlayer> Run(IGameState gameState, RoomEvents events, Running running, DateTimeOffset now)
    {
        if (now >= running.EndsAt)
        {
            Finish(gameState, events, running, now);
            _catalog.Succeeded(running.Definition.Id);
            return [];
        }
        var started = _time.GetTimestamp();
        try
        {
            var died = Tick(gameState, running, now);
            running.SlowTicks = _time.GetElapsedTime(started) > CustomEventLimits.TickBudget ? running.SlowTicks + 1 : 0;
            if (running.SlowTicks >= CustomEventLimits.SlowTicksToFail)
                Fail(gameState, events, running, now, $"it went over its time budget of {CustomEventLimits.TickBudget.TotalMilliseconds} ms a tick {CustomEventLimits.SlowTicksToFail} ticks in a row", null);
            return died;
        }
        catch (Exception exception)
        {
            Fail(gameState, events, running, now, exception.Message, exception);
            return [];
        }
    }

    private IReadOnlyList<IPlayer> Tick(IGameState gameState, Running running, DateTimeOffset now)
    {
        if (now < running.OnAt) return [];
        var died = new List<IPlayer>();
        foreach (var effect in running.Effects)
        {
            var from = running.OnAt.AddSeconds(effect.Effect.FromSecond);
            var to = running.OnAt.AddSeconds(effect.Effect.EndSecond(running.Definition.DurationSeconds));
            switch (effect.Effect.Block)
            {
                case CustomEventBlock.Strikes:
                    died.AddRange(Strikes(gameState, running, effect, now));
                    break;
                case CustomEventBlock.FoodRain when now >= from && now < to:
                    Rain(gameState, running, effect, now);
                    break;
                case CustomEventBlock.AreaEffect when now >= from && now < to:
                    GiveAreaEffect(gameState, running, effect, now);
                    break;
            }
        }
        return died;
    }

    /// <summary>Marks the strikes that are due (past the cap of the room they are dropped) and makes the marked ones whose warning ran out fall.</summary>
    private IReadOnlyList<IPlayer> Strikes(IGameState gameState, Running running, EffectRun run, DateTimeOffset now)
    {
        var effect = run.Effect;
        run.Moments ??= new Queue<DateTimeOffset>(CustomEventRules.StrikeMoments(effect, running.Definition.DurationSeconds, running.OnAt, _random));
        var room = gameState.Room;
        while (run.Moments.TryPeek(out var moment) && moment <= now)
        {
            run.Moments.Dequeue();
            if (gameState.Strikes.Count >= _rules.Tuning.MaxActiveStrikes) continue;
            var spot = CustomEventRules.StrikeSpot(effect, running.Area, room.Width, room.Height, HeadsOf(gameState), _random, _rules.Tuning.StrikeAimSpread);
            var strike = new WorldStrike(spot.X, spot.Y, effect.StrikeRadius, now.AddMilliseconds(effect.WarningMilliseconds), effect.Look, running.Id);
            var id = Guid.NewGuid();
            gameState.Strikes[id] = strike;
            run.Marked.Add((id, strike));
        }
        var died = new List<IPlayer>();
        foreach (var (id, strike) in run.Marked.Where(marked => marked.Strike.StrikesAt <= now).ToArray())
        {
            run.Marked.RemoveAll(marked => marked.Id == id);
            gameState.Strikes.TryRemove(id, out _);
            died.AddRange(_gameStates.StrikeArea(gameState, strike.X, strike.Y, strike.Radius, strike.Kind, effect.HeadsToo));
        }
        return died;
    }

    /// <summary>Pours what the rain owes since the last frame inside the area, as long as the event and the room have room for food.</summary>
    private void Rain(IGameState gameState, Running running, EffectRun run, DateTimeOffset now)
    {
        var since = run.PouredAt is { } poured ? now - poured : TimeSpan.Zero;
        var (foods, carry) = CustomEventRules.FoodOwed(run.Effect.PerSecond, run.Carry, since);
        run.PouredAt = now;
        run.Carry = carry;
        var room = gameState.Room;
        for (var food = 0; food < foods && running.FoodDropped < CustomEventLimits.MaxFoodPerEvent; food++)
        {
            var spot = CustomEventRules.SpotIn(running.Area, room.Width, room.Height, _random);
            if (_gameStates.RainFood(gameState, spot.X, spot.Y, run.Effect.ValueFactor, CustomEventLimits.MaxRoomFoodShare) is null) return;
            running.FoodDropped++;
        }
    }

    /// <summary>A few times a second, every living snake whose head is inside has the effect for a little longer; leaving ends it soon after.</summary>
    private void GiveAreaEffect(IGameState gameState, Running running, EffectRun run, DateTimeOffset now)
    {
        if (now < run.NextRefresh) return;
        run.NextRefresh = now + CustomEventLimits.AreaRefresh;
        var room = gameState.Room;
        foreach (var player in gameState.Players.Values.Where(player => player.IsAlive).ToArray())
        {
            var head = new Point(player.CurrentPosition.X, player.CurrentPosition.Y);
            if (CustomEventRules.Contains(running.Area, head, room.Width, room.Height))
                _gameStates.RefreshPowerUp(gameState, player, run.Effect.Effect!, run.Effect.Amount, now + CustomEventLimits.AreaEffectLife);
        }
    }

    private void Fail(IGameState gameState, RoomEvents events, Running running, DateTimeOffset now, string reason, Exception? exception)
    {
        Finish(gameState, events, running, now);
        var switchedOff = _catalog.Failed(running.Definition.Id, reason);
        _failed?.Invoke(new CustomEventFailure(gameState.Room.Guid, running.Definition.Id, reason, exception, switchedOff));
    }

    /// <summary>Over, by its time or a failure: everything it put on the map goes (food that fell stays, as any food), the next is scheduled.</summary>
    private void Finish(IGameState gameState, RoomEvents events, Running running, DateTimeOffset now)
    {
        Clear(gameState, running);
        events.Running.Remove(running.Definition.Id);
        events.QuietUntil = now.AddSeconds(CustomEventLimits.QuietGapSeconds);
        if (_catalog.Find(running.Definition.Id) is { } definition) events.Windows[definition.Id] = _schedule.Scheduled(definition, now);
    }

    private static void Clear(IGameState gameState, Running running)
    {
        foreach (var effect in running.Effects)
            foreach (var (id, _) in effect.Marked) gameState.Strikes.TryRemove(id, out _);
        gameState.CustomEvents.TryRemove(running.Id, out _);
    }

    /// <summary>The event of a recipe that is off in the room now, or gone, ends at once with nothing more.</summary>
    private static void Stop(IGameState gameState, RoomEvents events, string id)
    {
        if (!events.Running.Remove(id, out var running)) return;
        Clear(gameState, running);
    }

    private void StopRemoved(IGameState gameState, RoomEvents events)
    {
        foreach (var id in events.Running.Keys.Where(id => _catalog.Find(id) is null).ToArray()) Stop(gameState, events, id);
    }

    /// <summary>A room without players forgets its custom events and takes them off its map.</summary>
    private void Forget(IGameState gameState)
    {
        if (!_rooms.TryRemove(gameState.Room.Guid, out var events)) return;
        lock (events)
            foreach (var id in events.Running.Keys.ToArray()) Stop(gameState, events, id);
    }

    private static IReadOnlyList<Point> HeadsOf(IGameState gameState)
        => gameState.Players.Values.Where(player => player.IsAlive).Select(player => new Point(player.CurrentPosition.X, player.CurrentPosition.Y)).ToArray();
}
