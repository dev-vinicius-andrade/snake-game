using System.Collections.Concurrent;
using Domain.Game.Rules;
using Domain.Game.Settings.Formulas;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Domain.Game.Services;

/// <summary>Why a rule mechanic was ended in a room, for the log.</summary>
public sealed record RuleFailure(Guid Room, string RuleId, string Reason, Exception? Exception, bool SwitchedOff);

/// <summary>
/// Runs the rule mechanics of a room (docs/RULE_MECHANICS.md), once a frame from the room's game loop: it answers the moments the game told of
/// (<see cref="RuleMoments"/>) in the order they came, comes every <c>everySeconds</c> to each living snake for the Tick rules, watches heads enter
/// the areas of running events for the EnterEvent rules, and lets the strikes its rules marked fall. A rule runs only in a room it applies to
/// (Trial only where switched on, <c>rule:&lt;id&gt;</c>), at most <c>mostPerLife</c> times a life of a snake and not again for that snake within its
/// cooldown; its chance is rolled after its condition holds. Effects go through the paths the game already has (<see cref="IRuleWorld"/>), inside a
/// <see cref="RuleMoments.Quiet"/>: an effect never fires a trigger. Each firing is guarded and its work counted (not timed, so a server slow for a
/// while ends no rule): one that throws ends its rule in the room, and so does the busiest rule when all of them do more than
/// <see cref="RuleMechanicLimits.WorkBudget"/> a frame for
/// <see cref="RuleMechanicLimits.SlowTicksToFail"/> frames; <see cref="RuleMechanicLimits.FailuresToSwitchOff"/> failures in a row switch a rule off
/// on the server until the revision changes. With no rule it does one check and nothing else; with rules it allocates nothing in a frame whose
/// effects allocate nothing.
/// </summary>
public sealed class RuleRunner
{
    /// <summary>Under which instance the minted mass of a firing is counted in the ledger: each firing alone, so only the room's caps bind across them.</summary>
    private const int LedgerInstance = int.MinValue;

    /// <summary>The key of the maze's area among the areas a head can enter (custom events have their instance ids, 1 and up).</summary>
    private const int MazeKey = -1;

    /// <summary>The most areas a head can be inside at once that are told apart (2 custom events and the maze fit).</summary>
    private const int MostAreas = 8;

    private static readonly FormulaInputDescriptor[][] Inputs =
        Enum.GetValues<RuleTrigger>().OrderBy(trigger => (int)trigger).Select(trigger => RuleMechanicInputs.AllOf(trigger).ToArray()).ToArray();

    private readonly RuleMechanicCatalog _catalog;
    private readonly RuleMoments _moments;
    private readonly IGameStateService _gameStates;
    private readonly IRuleWorld _world;
    private readonly EventMassLedger _ledger;
    private readonly TimeProvider _time;
    private readonly Func<double> _random;
    private readonly CustomEventRunner? _customEvents;
    private readonly WorldEventRules? _worldEvents;
    private readonly Action<RuleFailure>? _failed;
    private readonly ConcurrentDictionary<Guid, RoomRules> _rooms = new();

    /// <summary>What the rules keep about one snake: how often each fired in its life, when each may fire again, when each Tick comes, which areas its head is in.</summary>
    private sealed class SnakeRules(IPlayer player, int rules)
    {
        public IPlayer Player { get; } = player;
        public Guid Guid { get; } = player.Guid;
        public int[] Fired { get; } = new int[rules];
        public DateTimeOffset[] ReadyAt { get; } = new DateTimeOffset[rules];
        public DateTimeOffset[] NextTick { get; } = new DateTimeOffset[rules];
        public int[] Inside { get; } = new int[MostAreas];
        public int InsideCount { get; set; }
    }

    /// <summary>An area a head can enter this frame: a custom event's circle or the maze.</summary>
    private struct Area
    {
        public int Key;
        public bool Circle;
        public double X;
        public double Y;
        public double Radius;
        public double Width;
        public double Height;
        public double Strikes;
        public DateTimeOffset EndsAt;
    }

    private readonly record struct MarkedStrike(Guid Id, WorldStrike Strike, bool HeadsToo, CompiledRule Rule);

    private sealed class RoomRules
    {
        public RuleSet? Set;
        public RoomGameplay? Gameplay;
        public bool AppliesKnown;
        public bool[] Applies = [];
        public bool[] Ended = [];
        /// <summary>The work of each rule in this frame (<see cref="RuleMechanicLimits.WorkBudget"/>).</summary>
        public long[] Work = [];
        public int SlowFrames;
        public RuleMoment[] Spare = new RuleMoment[16];
        public readonly Dictionary<Guid, SnakeRules> Snakes = new();
        public readonly List<SnakeRules> Tracked = new();
        public readonly List<MarkedStrike> Strikes = new();
        public readonly Area[] Areas = new Area[MostAreas];
        public int AreaCount;
        public List<IPlayer>? Died;

        /// <summary>Something outside a firing failed: every rule of the room ended until the revision changes.</summary>
        public bool Failed;

        public void Reset(RuleSet set)
        {
            Set = set;
            Failed = false;
            Applies = new bool[set.All.Length];
            Ended = new bool[set.All.Length];
            Work = new long[set.All.Length];
            AppliesKnown = false;
            SlowFrames = 0;
            Snakes.Clear();
            Tracked.Clear();
        }
    }

    /// <param name="random">Gives numbers from 0 up to 1: chances, where food falls. Defaults to the shared generator.</param>
    /// <param name="customEvents">Tells whether a custom event marks strikes, for the EnterEvent rules; without it none does.</param>
    /// <param name="failed">Told of every rule ended in a room.</param>
    /// <param name="worldEvents">The world events in force, for the most strikes a room holds at once; the defaults without them.</param>
    public RuleRunner(RuleMechanicCatalog catalog, RuleMoments moments, IGameStateService gameStates, IRuleWorld world, EventMassLedger ledger,
        TimeProvider time, Func<double>? random = null, CustomEventRunner? customEvents = null, Action<RuleFailure>? failed = null, WorldEventRules? worldEvents = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(moments);
        ArgumentNullException.ThrowIfNull(gameStates);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(time);
        _catalog = catalog;
        _moments = moments;
        _gameStates = gameStates;
        _world = world;
        _ledger = ledger;
        _time = time;
        _random = random ?? Random.Shared.NextDouble;
        _customEvents = customEvents;
        _failed = failed;
        _worldEvents = worldEvents;
    }

    /// <summary>Answers the moments of the room since the last frame and moves its rules on. Returns the snakes the effects killed, to be told and removed with the others.</summary>
    public IReadOnlyList<IPlayer> Update(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var set = _catalog.Current;
        var roomId = gameState.Room.Guid;
        if (set.IsEmpty || gameState.Players.Count == 0)
        {
            if (_rooms.TryRemove(roomId, out var stale)) Clear(gameState, stale);
            return [];
        }
        var room = _rooms.GetOrAdd(roomId, static _ => new RoomRules());
        if (!ReferenceEquals(room.Set, set)) room.Reset(set);
        if (room.Failed)
        {
            // Every rule of the room ended until the revision changes: the moments told are let go, nothing else is done.
            var told = _moments.Take(roomId, ref room.Spare);
            Array.Clear(room.Spare, 0, told);
            return [];
        }
        try
        {
            KnowWhereTheyApply(room, set, gameState.Room);
            Array.Clear(room.Work);
            var now = _time.GetUtcNow();
            using (RuleMoments.Quiet())
            {
                ForgetGone(gameState, room);
                Answer(gameState, room, set, now);
                if (set.WantsSnakes) Watch(gameState, room, set, now);
                Fall(gameState, room, now);
            }
            KeepToBudget(gameState, room, set);
        }
        catch (Exception exception)
        {
            // Something failed outside a firing and its own guards: the rules of the room end in it, and the room's frame goes on without them.
            FailRoom(gameState, room, set, exception);
        }
        var died = room.Died;
        room.Died = null;
        return died ?? (IReadOnlyList<IPlayer>)[];
    }

    /// <summary>Every rule of the room ends in it until the revision changes, and the strikes they marked are taken off its map.</summary>
    private void FailRoom(IGameState gameState, RoomRules room, RuleSet set, Exception exception)
    {
        room.Failed = true;
        foreach (var marked in room.Strikes) gameState.Strikes.TryRemove(marked.Id, out _);
        room.Strikes.Clear();
        var reason = $"the rules of the room failed: {exception.Message}";
        foreach (var rule in set.All) End(gameState, room, rule, reason, exception);
    }

    /// <summary>Ends each of <paramref name="rules"/> that applies in the room: a part of the frame they all needed failed.</summary>
    private void EndAll(IGameState gameState, RoomRules room, CompiledRule[] rules, string reason, Exception exception)
    {
        foreach (var rule in rules)
            if (room.Applies[rule.Index]) End(gameState, room, rule, reason, exception);
    }

    /// <summary>A room that closed: what its rules kept goes.</summary>
    public void Forget(Guid roomId)
    {
        _rooms.TryRemove(roomId, out _);
        _moments.Forget(roomId);
    }

    /// <summary>The strikes the rules marked in the room are taken off its map, and what the rules kept of it goes.</summary>
    private void Clear(IGameState gameState, RoomRules room)
    {
        foreach (var marked in room.Strikes) gameState.Strikes.TryRemove(marked.Id, out _);
        room.Strikes.Clear();
        _moments.Forget(gameState.Room.Guid);
    }

    /// <summary>Which rules apply in the room, worked out again only when its choices or the revision changed.</summary>
    private static void KnowWhereTheyApply(RoomRules room, RuleSet set, IRoom where)
    {
        var gameplay = where.Gameplay;
        if (room.AppliesKnown && ReferenceEquals(room.Gameplay, gameplay)) return;
        for (var index = 0; index < set.All.Length; index++) room.Applies[index] = set.All[index].Definition.AppliesTo(where);
        room.Gameplay = gameplay;
        room.AppliesKnown = true;
    }

    /// <summary>Forgets the snakes that left the room: a new life is a new snake.</summary>
    private static void ForgetGone(IGameState gameState, RoomRules room)
    {
        for (var index = room.Tracked.Count - 1; index >= 0; index--)
        {
            var snake = room.Tracked[index];
            if (gameState.Players.ContainsKey(snake.Guid)) continue;
            room.Snakes.Remove(snake.Guid);
            room.Tracked[index] = room.Tracked[^1];
            room.Tracked.RemoveAt(room.Tracked.Count - 1);
        }
    }

    private SnakeRules StateOf(RoomRules room, IPlayer player)
    {
        if (room.Snakes.TryGetValue(player.Guid, out var snake)) return snake;
        snake = new SnakeRules(player, room.Applies.Length);
        room.Snakes[player.Guid] = snake;
        room.Tracked.Add(snake);
        return snake;
    }

    /// <summary>The moments the game told of, in the order they came.</summary>
    private void Answer(IGameState gameState, RoomRules room, RuleSet set, DateTimeOffset now)
    {
        var count = _moments.Take(gameState.Room.Guid, ref room.Spare);
        var moments = room.Spare;
        for (var index = 0; index < count; index++)
        {
            ref var moment = ref moments[index];
            var rules = set.ByTrigger[(int)moment.Trigger];
            if (rules.Length == 0) continue;
            var self = moment.Self;
            if (moment.Late)
            {
                try
                {
                    self = _world.Describe(moment.Snake);
                    if (moment.Trigger == RuleTrigger.Spawn) moment.A = _world.CameBack(moment.Snake) ? 1 : 0;
                }
                catch (Exception exception)
                {
                    // The rules of the trigger needed the snake as it is now: they end in the room, the other moments are answered.
                    EndAll(gameState, room, rules, $"its moment could not be read: {exception.Message}", exception);
                    continue;
                }
            }
            foreach (var rule in rules) Fire(gameState, room, set, rule, moment.Snake, moment.Other, self, moment.A, moment.B, moment.C, now);
        }
        Array.Clear(moments, 0, count);
    }

    /// <summary>Every living snake: the Tick rules that are due, and the areas of events its head entered.</summary>
    private void Watch(IGameState gameState, RoomRules room, RuleSet set, DateTimeOffset now)
    {
        if (room.Tracked.Count != gameState.Players.Count)
            foreach (var player in gameState.Players.Values) StateOf(room, player);
        var ticks = set.ByTrigger[(int)RuleTrigger.Tick];
        if (!AnyRunning(room, ticks)) ticks = [];
        var entries = set.ByTrigger[(int)RuleTrigger.EnterEvent];
        if (!AnyRunning(room, entries)) entries = [];
        if (entries.Length > 0)
        {
            try
            {
                FindAreas(gameState, room, now);
            }
            catch (Exception exception)
            {
                room.AreaCount = 0;
                EndAll(gameState, room, entries, $"the areas of the room could not be read: {exception.Message}", exception);
                entries = [];
            }
        }
        for (var index = 0; index < room.Tracked.Count; index++)
        {
            var snake = room.Tracked[index];
            if (!snake.Player.IsAlive) continue;
            if (ticks.Length > 0) Tick(gameState, room, set, ticks, snake, now);
            if (entries.Length == 0) continue;
            try
            {
                Enter(gameState, room, set, entries, snake, now);
            }
            catch (Exception exception)
            {
                // The snake could not be read where the areas are: the EnterEvent rules end in the room, the Tick rules go on.
                EndAll(gameState, room, entries, $"a snake could not be read for it: {exception.Message}", exception);
                entries = [];
            }
        }
    }

    /// <summary>
    /// Whether any of <paramref name="rules"/> is not ended in the room nor switched off on the server (both until the revision changes): when none is, what
    /// they need is not worked out.
    /// </summary>
    private static bool AnyRunning(RoomRules room, CompiledRule[] rules)
    {
        foreach (var rule in rules)
            if (!room.Ended[rule.Index] && rule.SwitchedOff is null) return true;
        return false;
    }

    private void Tick(IGameState gameState, RoomRules room, RuleSet set, CompiledRule[] rules, SnakeRules snake, DateTimeOffset now)
    {
        var described = false;
        var self = default(RuleSnake);
        var (inZone, toEdge) = (0.0, 0.0);
        foreach (var rule in rules)
        {
            try
            {
                ref var next = ref snake.NextTick[rule.Index];
                if (next == default)
                {
                    // First seen: due when the snake's age is next a whole number of periods.
                    var age = _world.Describe(snake.Player).AliveSeconds;
                    var every = rule.Every.TotalSeconds;
                    next = now.AddSeconds(every - age % every);
                    continue;
                }
                if (now < next) continue;
                next += rule.Every;
                if (next <= now) next = now + rule.Every;
                if (!described)
                {
                    self = _world.Describe(snake.Player);
                    (inZone, toEdge) = ZoneOf(gameState, _world.HeadOf(snake.Player));
                    described = true;
                }
                Fire(gameState, room, set, rule, snake.Player, null, self, inZone, toEdge, 0, now);
            }
            catch (Exception exception)
            {
                // The snake could not be read for the rule (outside its firing's own guard): the rule ends in the room, the frame goes on.
                if (room.Applies[rule.Index]) End(gameState, room, rule, $"a snake could not be read for it: {exception.Message}", exception);
            }
        }
    }

    /// <summary>Whether a head is inside the safe zone (1 when there is none) and how far it is from its rim (the most when there is none).</summary>
    private static (double InZone, double ToEdge) ZoneOf(IGameState gameState, Point head)
    {
        if (gameState.Zone is not { } zone) return (1, Inputs[(int)RuleTrigger.Tick][^1].Max);
        var room = gameState.Room;
        var dx = Wrapped(head.X - zone.X, room.Width);
        var dy = Wrapped(head.Y - zone.Y, room.Height);
        var distance = Math.Sqrt(dx * dx + dy * dy);
        return (distance <= zone.Radius ? 1 : 0, Math.Abs(zone.Radius - distance));
    }

    private static double Wrapped(double delta, double size)
        => size <= 0 ? delta : delta > size / 2 ? delta - size : delta < -size / 2 ? delta + size : delta;

    /// <summary>The areas of the room a head can enter now: each custom event with a circle, and the maze.</summary>
    private void FindAreas(IGameState gameState, RoomRules room, DateTimeOffset now)
    {
        room.AreaCount = 0;
        if (!gameState.CustomEvents.IsEmpty)
        {
            foreach (var (id, running) in gameState.CustomEvents)
            {
                if (!running.HasArea || room.AreaCount >= MostAreas) continue;
                room.Areas[room.AreaCount++] = new Area
                {
                    Key = id, Circle = true, X = running.X, Y = running.Y, Radius = running.Radius, EndsAt = running.EndsAt,
                    Strikes = _customEvents?.MarksStrikes(gameState, id) == true ? 1 : 0,
                };
            }
        }
        if (gameState.Maze is { } maze && room.AreaCount < MostAreas)
        {
            room.Areas[room.AreaCount++] = new Area
            {
                Key = MazeKey, X = maze.X, Y = maze.Y, Width = maze.Walls.BlockColumns * maze.Unit, Height = maze.Walls.BlockRows * maze.Unit, EndsAt = maze.EndsAt,
            };
        }
    }

    private void Enter(IGameState gameState, RoomRules room, RuleSet set, CompiledRule[] rules, SnakeRules snake, DateTimeOffset now)
    {
        Span<int> inside = stackalloc int[MostAreas];
        var count = 0;
        var head = _world.HeadOf(snake.Player);
        var where = gameState.Room;
        for (var index = 0; index < room.AreaCount; index++)
        {
            ref var area = ref room.Areas[index];
            var within = area.Circle
                ? CustomEventRules.Contains(new CustomEventArea(area.X, area.Y, area.Radius), head, where.Width, where.Height)
                : head.X >= area.X && head.X < area.X + area.Width && head.Y >= area.Y && head.Y < area.Y + area.Height;
            if (!within) continue;
            inside[count++] = area.Key;
            if (WasInside(snake, area.Key)) continue;
            var self = _world.Describe(snake.Player);
            var secondsLeft = Math.Max(0, (area.EndsAt - now).TotalSeconds);
            foreach (var rule in rules) Fire(gameState, room, set, rule, snake.Player, null, self, area.Strikes, secondsLeft, 0, now);
        }
        inside[..count].CopyTo(snake.Inside);
        snake.InsideCount = count;
    }

    private static bool WasInside(SnakeRules snake, int key)
    {
        for (var index = 0; index < snake.InsideCount; index++)
            if (snake.Inside[index] == key) return true;
        return false;
    }

    /// <summary>One rule for one moment: where it applies, its pace, its condition and chance, then its effects. Guarded, and its work counted.</summary>
    private void Fire(IGameState gameState, RoomRules room, RuleSet set, CompiledRule rule, IPlayer snake, IPlayer? other, RuleSnake self,
        double a, double b, double c, DateTimeOffset now)
    {
        var index = rule.Index;
        if (!room.Applies[index] || room.Ended[index] || rule.SwitchedOff is not null) return;
        var state = StateOf(room, snake);
        if (state.Fired[index] >= rule.MostPerLife || now < state.ReadyAt[index]) return;
        long work = 1;
        try
        {
            Span<double> slots = stackalloc double[set.SlotCount(rule.Trigger)];
            Fill(slots, rule.Trigger, self, a, b, c, set.Settings);
            if (rule.When is { } when)
            {
                work++;
                var holds = when.Evaluate(slots);
                if (!double.IsFinite(holds) || holds == 0) return;
            }
            if (rule.Chance < 1 && !(_random() < rule.Chance)) return;
            state.Fired[index]++;
            state.ReadyAt[index] = now + rule.Cooldown;
            foreach (var effect in rule.Effects)
            {
                work += RuleMechanicLimits.EffectWork + effect.Numbers.Length;
                Apply(gameState, room, rule, effect, effect.Target == RuleTarget.Self ? snake : other, slots, now);
            }
            rule.Succeeded();
        }
        catch (Exception exception)
        {
            End(gameState, room, rule, $"it failed: {exception.Message}", exception);
        }
        finally
        {
            room.Work[index] += work;
        }
    }

    /// <summary>The inputs into their slots, each kept in its range, then the settings.</summary>
    private static void Fill(Span<double> slots, RuleTrigger trigger, RuleSnake self, double a, double b, double c, double[] settings)
    {
        var inputs = Inputs[(int)trigger];
        slots[0] = Kept(self.Mass, inputs[0]);
        slots[1] = Kept(self.Length, inputs[1]);
        slots[2] = Kept(self.AliveSeconds, inputs[2]);
        slots[3] = Kept(self.Boosting, inputs[3]);
        if (inputs.Length > 4) slots[4] = Kept(a, inputs[4]);
        if (inputs.Length > 5) slots[5] = Kept(b, inputs[5]);
        if (inputs.Length > 6) slots[6] = Kept(c, inputs[6]);
        settings.AsSpan().CopyTo(slots[inputs.Length..]);
    }

    private static double Kept(double value, FormulaInputDescriptor input) => double.IsNaN(value) ? input.Min : Math.Clamp(value, input.Min, input.Max);

    private void Apply(IGameState gameState, RoomRules room, CompiledRule rule, CompiledRuleEffect effect, IPlayer? target, ReadOnlySpan<double> slots, DateTimeOffset now)
    {
        if (target is null) return;
        var numbers = effect.Numbers;
        switch (effect.Kind)
        {
            case RuleEffectKind.GiveMass when target.IsAlive:
            {
                var mass = (long)numbers[0].Evaluate(slots);
                if (mass <= 0) return;
                var roomId = gameState.Room.Guid;
                var granted = _ledger.Grant(roomId, LedgerInstance, mass, now);
                _ledger.Ended(roomId, LedgerInstance);
                if (granted > 0) _world.GiveMass(gameState, target, granted);
                return;
            }
            case RuleEffectKind.TakeMass when target.IsAlive:
            {
                var mass = (long)numbers[0].Evaluate(slots);
                if (mass > 0 && _world.TakeMass(gameState, target, mass, effect.CanKill)) (room.Died ??= []).Add(target);
                return;
            }
            case RuleEffectKind.PowerUp when target.IsAlive && effect.PowerUp is { } kind:
            {
                var seconds = (int)numbers[0].Evaluate(slots);
                var amount = numbers.Length > 1 ? numbers[1].Evaluate(slots) : 0;
                if (seconds <= 0 || (!kind.IsSwitch && amount <= 0)) return;
                _world.GivePowerUp(gameState, target, kind.Effect, amount, seconds);
                return;
            }
            case RuleEffectKind.DropFood:
            {
                var count = (int)numbers[0].Evaluate(slots);
                var value = (long)numbers[1].Evaluate(slots);
                room.Work[rule.Index] += (long)RuleMechanicLimits.EffectWork * DropFood(gameState, _world.HeadOf(target), count, value);
                return;
            }
            case RuleEffectKind.Strike:
            {
                if (gameState.Strikes.Count >= (_worldEvents?.Tuning ?? WorldEventTuningOptions.Defaults).MaxActiveStrikes) return;
                var head = _world.HeadOf(target);
                var strike = new WorldStrike(head.X, head.Y, numbers[0].Evaluate(slots), now.AddMilliseconds(numbers[1].Evaluate(slots)));
                var id = Guid.NewGuid();
                gameState.Strikes[id] = strike;
                room.Strikes.Add(new MarkedStrike(id, strike, effect.HeadsToo, rule));
                return;
            }
            case RuleEffectKind.GiveCoins when target.IsAlive:
                _world.CountRuleCoins(target, (long)numbers[0].Evaluate(slots));
                return;
            case RuleEffectKind.GiveXp when target.IsAlive:
                _world.CountRuleXp(target, (long)numbers[0].Evaluate(slots));
                return;
        }
    }

    /// <summary>
    /// Food falls at random spots around the head, through the food field, until the room holds 1.5 times its normal food. The foods tried, for the work of
    /// the rule.
    /// </summary>
    private int DropFood(IGameState gameState, Point head, int count, long value)
    {
        var room = gameState.Room;
        for (var food = 0; food < count; food++)
        {
            var angle = _random() * 2 * Math.PI;
            var distance = RuleMechanicLimits.DropFoodSpread * Math.Sqrt(_random());
            var x = WrappedInto(head.X + Math.Cos(angle) * distance, room.Width);
            var y = WrappedInto(head.Y + Math.Sin(angle) * distance, room.Height);
            if (_gameStates.RainFood(gameState, x, y, value, RuleMechanicLimits.MaxRoomFoodShare) is null) return food + 1;
        }
        return Math.Max(count, 0);
    }

    private static double WrappedInto(double value, double size) => size > 0 ? (value % size + size) % size : value;

    /// <summary>The strikes the rules marked whose warning ran out fall, as the strikes of custom events do.</summary>
    private void Fall(IGameState gameState, RoomRules room, DateTimeOffset now)
    {
        for (var index = room.Strikes.Count - 1; index >= 0; index--)
        {
            var marked = room.Strikes[index];
            if (marked.Strike.StrikesAt > now) continue;
            room.Strikes.RemoveAt(index);
            gameState.Strikes.TryRemove(marked.Id, out _);
            try
            {
                var strike = marked.Strike;
                var died = _gameStates.StrikeArea(gameState, strike.X, strike.Y, strike.Radius, strike.Kind, marked.HeadsToo);
                if (died.Count > 0) (room.Died ??= []).AddRange(died);
            }
            catch (Exception exception)
            {
                // A strike marked under an older revision has no rule to end any more.
                if (room.Set is { } set && marked.Rule.Index < set.All.Length && ReferenceEquals(set.All[marked.Rule.Index], marked.Rule))
                    End(gameState, room, marked.Rule, $"its strike failed: {exception.Message}", exception);
            }
        }
    }

    /// <summary>
    /// All the rules of the room over the work budget for too many frames in a row: the busiest of this frame is ended in the room. Work is counted, not
    /// timed, so the same rules in the same frames come to the same answer however busy the server is.
    /// </summary>
    private void KeepToBudget(IGameState gameState, RoomRules room, RuleSet set)
    {
        var total = 0L;
        var busiest = -1;
        for (var index = 0; index < room.Work.Length; index++)
        {
            total += room.Work[index];
            if (busiest < 0 || room.Work[index] > room.Work[busiest]) busiest = index;
        }
        if (total <= RuleMechanicLimits.WorkBudget)
        {
            room.SlowFrames = 0;
            return;
        }
        if (++room.SlowFrames < RuleMechanicLimits.SlowTicksToFail || busiest < 0) return;
        room.SlowFrames = 0;
        End(gameState, room, set.All[busiest],
            $"the rules of the room went over their work budget of {RuleMechanicLimits.WorkBudget} a frame {RuleMechanicLimits.SlowTicksToFail} frames in a row, this one the busiest", null);
    }

    /// <summary>The rule ends in the room until the revision changes; its failure counts toward switching it off on the server.</summary>
    private void End(IGameState gameState, RoomRules room, CompiledRule rule, string reason, Exception? exception)
    {
        if (room.Ended[rule.Index]) return;
        room.Ended[rule.Index] = true;
        var switchedOff = rule.Failed(reason);
        _failed?.Invoke(new RuleFailure(gameState.Room.Guid, rule.Definition.Id, reason, exception, switchedOff));
    }
}
