using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Domain.Game.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Server.Entities.Hub.Events;

namespace Application.Game.Server.Services;

/// <summary>
/// What each connection was last told of the foods of its view. With it a player is sent the foods that appeared and where the ones that
/// went were, instead of the whole list of its view each time one fruit is eaten: on a big room the lists were half of what a player was sent.
/// </summary>
public sealed class FoodsTold
{
    private sealed record Heard(int Signature, IReadOnlyDictionary<Guid, SnapshotFood>? Foods);

    private readonly ConcurrentDictionary<string, Heard> _heard = new();

    /// <summary>
    /// What to send a connection about the foods, or null when they are as it last heard.
    /// </summary>
    /// <param name="signature">Tells one set of foods from another; the foods are only looked at when it changed.</param>
    /// <param name="foodsNow">The foods of the view of the connection now, under their guids.</param>
    /// <param name="asChanges">Whether the connection takes changes. One that does not is sent every food each time.</param>
    public FoodsEvent? News(string connectionId, int signature, Func<IReadOnlyDictionary<Guid, SnapshotFood>> foodsNow, bool asChanges)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionId);
        ArgumentNullException.ThrowIfNull(foodsNow);
        _heard.TryGetValue(connectionId, out var heard);
        if (heard is not null && heard.Signature == signature) return null;
        var now = foodsNow();
        _heard[connectionId] = new Heard(signature, asChanges ? now : null);
        if (!asChanges || heard?.Foods is not { } before) return Everything(now);
        return Changes(before, now) ?? Everything(now);
    }

    public void Forget(string connectionId)
    {
        _heard.TryRemove(connectionId, out _);
        _seen.TryRemove(connectionId, out _);
    }

    /// <summary>The foods a connection was told of: those of this view of this room, as they were at this version of its foods.</summary>
    private sealed record Seen(FoodField Field, long Version, ViewArea Area);

    private readonly ConcurrentDictionary<string, Seen> _seen = new();

    /// <summary>What a food was to a player before the changes it is being told of, and what it is after them.</summary>
    private struct FoodState
    {
        public IFood Food;
        public bool WasTold;
        public int WasX, WasY;
        public bool Exists;
        public double X, Y;
    }

    [ThreadStatic] private static List<FoodChange>? _changes;
    [ThreadStatic] private static Dictionary<Guid, FoodState>? _states;

    /// <summary>
    /// What to send a connection about the foods of its view, or null when nothing changed for it. The room keeps the changes of its
    /// foods in order (<see cref="FoodField.ChangesSince"/>): a connection that takes changes is told what those did to its view, so a
    /// fruit eaten somewhere costs one look per player, not a comparison of every food of every view. When the view moved to another
    /// place, the foods that came into it and went out of it are told on top. A connection that does not take changes, has no view, or
    /// sees the whole room goes the older way, by <see cref="News"/>.
    /// </summary>
    public FoodsEvent? NewsOf(string connectionId, IGameState gameState, ViewArea? area, bool asChanges)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionId);
        ArgumentNullException.ThrowIfNull(gameState);
        if (!asChanges || area is not { } view || gameState.Foods is not FoodField field || SnapshotBuilder.CoversTheRoom(view))
        {
            _seen.TryRemove(connectionId, out _);
            return News(connectionId, SnapshotBuilder.FoodsSignature(gameState, area), () => SnapshotBuilder.FoodsById(gameState, area), asChanges);
        }
        if (!_seen.TryGetValue(connectionId, out var seen) || !ReferenceEquals(seen.Field, field)) return EverythingOf(connectionId, gameState, field, view);
        if (seen.Area == view && seen.Version == field.Version) return null;

        var changes = _changes ??= new List<FoodChange>(64);
        var states = _states ??= new Dictionary<Guid, FoodState>(64);
        changes.Clear();
        states.Clear();
        long version;
        if (seen.Area == view)
        {
            version = field.ChangesSince(seen.Version, changes);
            if (version < 0) return EverythingOf(connectionId, gameState, field, view);
            Apply(changes, seen.Area, states);
        }
        else
        {
            // The view moved: the changes as the old view saw them, then every food of the old and of the new view, read at one
            // version of the foods so nothing is told twice or missed.
            var lost = false;
            version = field.Read(() =>
            {
                if (field.ChangesSince(seen.Version, changes) < 0)
                {
                    lost = true;
                    return;
                }
                Apply(changes, seen.Area, states);
                foreach (var food in SnapshotBuilder.FoodsToldOf(gameState, seen.Area)) NoteAsItIs(states, food, wasTold: true);
                foreach (var food in SnapshotBuilder.FoodsToldOf(gameState, view)) NoteAsItIs(states, food, wasTold: false);
            });
            if (lost) return EverythingOf(connectionId, gameState, field, view);
        }
        _seen[connectionId] = new Seen(field, version, view);
        return ToldFrom(states, view);
    }

    private FoodsEvent EverythingOf(string connectionId, IGameState gameState, FoodField field, ViewArea view)
    {
        var foods = new List<SnapshotFood>();
        var version = field.Read(() =>
        {
            foreach (var food in SnapshotBuilder.FoodsToldOf(gameState, view)) foods.Add(SnapshotBuilder.ToFood(food, food.Position.X, food.Position.Y));
        });
        _heard.TryRemove(connectionId, out _);
        _seen[connectionId] = new Seen(field, version, view);
        return new FoodsEvent { Foods = foods };
    }

    private static bool IsTold(ViewArea view, IFood food, double x, double y) => food.Kind == FoodKind.Prize || view.Sees(x, y);

    /// <summary>What the changes did to each food they touched: what it was to the view before the first of them, and where it is after the last.</summary>
    private static void Apply(List<FoodChange> changes, ViewArea was, Dictionary<Guid, FoodState> states)
    {
        foreach (var change in changes)
        {
            ref var state = ref CollectionsMarshal.GetValueRefOrAddDefault(states, change.Food.Guid, out var known);
            if (!known && change.Kind != FoodChangeKind.Added && IsTold(was, change.Food, change.FromX, change.FromY))
            {
                state.WasTold = true;
                state.WasX = (int)Math.Round(change.FromX);
                state.WasY = (int)Math.Round(change.FromY);
            }
            state.Food = change.Food;
            state.Exists = change.Kind != FoodChangeKind.Removed;
            state.X = change.ToX;
            state.Y = change.ToY;
        }
    }

    /// <summary>A food no change touched, where it lies now: told before if it was in the old view, not told if it is only in the new one.</summary>
    private static void NoteAsItIs(Dictionary<Guid, FoodState> states, IFood food, bool wasTold)
    {
        ref var state = ref CollectionsMarshal.GetValueRefOrAddDefault(states, food.Guid, out var known);
        if (known) return;
        state.Food = food;
        state.Exists = true;
        state.X = food.Position.X;
        state.Y = food.Position.Y;
        state.WasTold = wasTold;
        state.WasX = (int)Math.Round(state.X);
        state.WasY = (int)Math.Round(state.Y);
    }

    /// <summary>
    /// The message for what became of each food: gone from where the player has it, there where it is now, or nothing when it is where
    /// the player has it. Null when no food changed for the player. The client takes away before it adds, so each food is told once.
    /// </summary>
    private static FoodsEvent? ToldFrom(Dictionary<Guid, FoodState> states, ViewArea view)
    {
        List<SnapshotFood>? add = null;
        List<int>? del = null;
        foreach (var (_, state) in states)
        {
            var isTold = state.Exists && IsTold(view, state.Food, state.X, state.Y);
            if (state.WasTold && isTold && state.WasX == (int)Math.Round(state.X) && state.WasY == (int)Math.Round(state.Y)) continue;
            if (state.WasTold)
            {
                del ??= new List<int>();
                del.Add(state.WasX);
                del.Add(state.WasY);
            }
            if (isTold) (add ??= new List<SnapshotFood>()).Add(SnapshotBuilder.ToFood(state.Food, state.X, state.Y));
        }
        return add is null && del is null ? null : new FoodsEvent { Add = add, Del = del };
    }

    /// <summary>
    /// One message that does what <paramref name="waiting"/> and then <paramref name="next"/> would: for a connection too slow to be sent
    /// each one. Changes cannot be skipped the way a whole list can.
    /// </summary>
    public static FoodsEvent Merged(FoodsEvent waiting, FoodsEvent next)
    {
        ArgumentNullException.ThrowIfNull(waiting);
        ArgumentNullException.ThrowIfNull(next);
        if (next.Foods is not null) return next;
        var waitingIsAList = waiting.Foods is not null;
        var coming = new List<SnapshotFood>(waiting.Foods ?? waiting.Add ?? []);
        var gone = new List<int>(waiting.Del ?? []);
        var del = next.Del ?? [];
        for (var i = 0; i + 1 < del.Count; i += 2)
            TakeAway(coming, gone, del[i], del[i + 1], waitingIsAList);
        coming.AddRange(next.Add ?? []);
        return waitingIsAList
            ? new FoodsEvent { Foods = coming }
            : new FoodsEvent { Add = NullWhenEmpty(coming), Del = NullWhenEmpty(gone) };
    }

    /// <summary>A food that was on its way to the player and is gone again is not told of at all; any other is told as gone.</summary>
    private static void TakeAway(List<SnapshotFood> coming, List<int> gone, int x, int y, bool comingIsEverything)
    {
        var index = coming.FindIndex(food => food.X == x && food.Y == y);
        if (index >= 0)
        {
            coming.RemoveAt(index);
            return;
        }
        if (comingIsEverything) return;
        gone.Add(x);
        gone.Add(y);
    }

    private static FoodsEvent Everything(IReadOnlyDictionary<Guid, SnapshotFood> now) => new() { Foods = now.Values.ToList() };

    /// <summary>Null when telling the changes would take as much as telling every food.</summary>
    private static FoodsEvent? Changes(IReadOnlyDictionary<Guid, SnapshotFood> before, IReadOnlyDictionary<Guid, SnapshotFood> now)
    {
        var add = new List<SnapshotFood>();
        var del = new List<int>();
        foreach (var (guid, was) in before)
        {
            if (now.TryGetValue(guid, out var stays) && stays == was) continue;
            del.Add(was.X);
            del.Add(was.Y);
        }
        foreach (var (guid, food) in now)
            if (!before.TryGetValue(guid, out var was) || was != food) add.Add(food);
        if (add.Count + del.Count / 2 >= now.Count) return null;
        return new FoodsEvent { Add = NullWhenEmpty(add), Del = NullWhenEmpty(del) };
    }

    private static List<T>? NullWhenEmpty<T>(List<T> list) => list.Count == 0 ? null : list;
}
