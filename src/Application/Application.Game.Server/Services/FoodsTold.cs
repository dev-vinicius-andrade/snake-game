using System.Collections.Concurrent;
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

    public void Forget(string connectionId) => _heard.TryRemove(connectionId, out _);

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
