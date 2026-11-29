using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Entities;

/// <summary>
/// The foods of a room, under their guids like any dictionary, and also filed by where they lie, on a grid of cells. Every snake looks
/// for food under its head (and, with a magnet, around it) on every tick: with the grid it looks at the few foods near it instead of
/// at every food of the room. Whoever adds or removes a food does it as on a dictionary and the grid follows; only a food that is
/// moved has to be told of (<see cref="Moved"/>). Safe to use from several threads, as the dictionary it replaces was: the food
/// generator adds foods while the loop of the room plays.
/// </summary>
public sealed class FoodField : IDictionary<Guid, IFood>
{
    /// <summary>The side of a cell, in world units: a few times the reach of a head, so a look under a head touches one to four cells.</summary>
    public const double Cell = 160;

    private readonly ConcurrentDictionary<Guid, IFood> _foods = new();
    private readonly Dictionary<(int X, int Y), List<IFood>> _cells = new();
    /// <summary>The cell each food is filed in: where it was when filed, which is not where it is once somebody moved it.</summary>
    private readonly Dictionary<Guid, (int X, int Y)> _filed = new();
    /// <summary>The prizes among the foods: every player is told of them wherever they lie, so they are asked for on their own.</summary>
    private readonly Dictionary<Guid, IFood> _prizes = new();
    private readonly object _gate = new();

    private static (int X, int Y) CellOf(IFood food) => CellAt(food.Position.X, food.Position.Y);

    private static (int X, int Y) CellAt(double x, double y) => ((int)Math.Floor(x / Cell), (int)Math.Floor(y / Cell));

    /// <summary>
    /// Adds to <paramref name="into"/> every food whose cell touches the square of half side <paramref name="reach"/> around the point:
    /// all the foods within reach, and some a little farther. The caller checks the distance it cares about.
    /// </summary>
    public void Near(double x, double y, double reach, List<IFood> into) => Near(x, y, reach, reach, into);

    /// <summary>The same for a rectangle: half its width and half its height from the point.</summary>
    public void Near(double x, double y, double reachX, double reachY, List<IFood> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(reachX) || !double.IsFinite(reachY)) return;
        var (fromX, fromY) = CellAt(x - reachX, y - reachY);
        var (toX, toY) = CellAt(x + reachX, y + reachY);
        lock (_gate)
        {
            // A reach that covers more cells than there are filled ones: walking the filled ones is the shorter way.
            if (((long)toX - fromX + 1) * ((long)toY - fromY + 1) > _cells.Count)
            {
                foreach (var (cell, foods) in _cells)
                    if (cell.X >= fromX && cell.X <= toX && cell.Y >= fromY && cell.Y <= toY) into.AddRange(foods);
                return;
            }
            for (var cellX = fromX; cellX <= toX; cellX++)
                for (var cellY = fromY; cellY <= toY; cellY++)
                    if (_cells.TryGetValue((cellX, cellY), out var foods)) into.AddRange(foods);
        }
    }

    /// <summary>Adds the prizes of the room to <paramref name="into"/>.</summary>
    public void Prizes(List<IFood> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        lock (_gate)
        {
            if (_prizes.Count > 0) into.AddRange(_prizes.Values);
        }
    }

    /// <summary>Files a food again after its position was changed. A food that is not in the room any more is left alone.</summary>
    public void Moved(IFood food)
    {
        ArgumentNullException.ThrowIfNull(food);
        var now = CellOf(food);
        lock (_gate)
        {
            if (!_filed.TryGetValue(food.Guid, out var was) || was == now) return;
            Unfile(food.Guid, was);
            File(food, now);
        }
    }

    private void File(IFood food, (int X, int Y) cell)
    {
        if (!_cells.TryGetValue(cell, out var foods)) _cells[cell] = foods = new List<IFood>(4);
        foods.Add(food);
        _filed[food.Guid] = cell;
        if (food.Kind == FoodKind.Prize) _prizes[food.Guid] = food;
    }

    private void Unfile(Guid id, (int X, int Y) cell)
    {
        _filed.Remove(id);
        _prizes.Remove(id);
        if (!_cells.TryGetValue(cell, out var foods)) return;
        var index = foods.FindIndex(food => food.Guid == id);
        if (index < 0) return;
        // The order within a cell means nothing: the last one takes the place of the one that goes.
        foods[index] = foods[^1];
        foods.RemoveAt(foods.Count - 1);
        if (foods.Count == 0) _cells.Remove(cell);
    }

    private void Put(Guid key, IFood food, bool replace)
    {
        ArgumentNullException.ThrowIfNull(food);
        lock (_gate)
        {
            if (_foods.ContainsKey(key))
            {
                if (!replace) throw new ArgumentException("A food with this id is in the room already.", nameof(key));
                if (_filed.TryGetValue(key, out var was)) Unfile(key, was);
            }
            _foods[key] = food;
            File(food, CellOf(food));
        }
    }

    public IFood this[Guid key]
    {
        get => _foods[key];
        set => Put(key, value, replace: true);
    }

    public void Add(Guid key, IFood value) => Put(key, value, replace: false);

    public void Add(KeyValuePair<Guid, IFood> item) => Put(item.Key, item.Value, replace: false);

    public bool Remove(Guid key)
    {
        lock (_gate)
        {
            if (!_foods.TryRemove(key, out _)) return false;
            if (_filed.TryGetValue(key, out var was)) Unfile(key, was);
            return true;
        }
    }

    public bool Remove(KeyValuePair<Guid, IFood> item)
        => _foods.TryGetValue(item.Key, out var food) && ReferenceEquals(food, item.Value) && Remove(item.Key);

    public void Clear()
    {
        lock (_gate)
        {
            _foods.Clear();
            _cells.Clear();
            _filed.Clear();
            _prizes.Clear();
        }
    }

    public bool ContainsKey(Guid key) => _foods.ContainsKey(key);

    public bool Contains(KeyValuePair<Guid, IFood> item) => _foods.TryGetValue(item.Key, out var food) && ReferenceEquals(food, item.Value);

    public bool TryGetValue(Guid key, [MaybeNullWhen(false)] out IFood value) => _foods.TryGetValue(key, out value);

    public ICollection<Guid> Keys => _foods.Keys;

    public ICollection<IFood> Values => _foods.Values;

    public int Count => _foods.Count;

    public bool IsReadOnly => false;

    public void CopyTo(KeyValuePair<Guid, IFood>[] array, int arrayIndex) => ((ICollection<KeyValuePair<Guid, IFood>>)_foods).CopyTo(array, arrayIndex);

    public IEnumerator<KeyValuePair<Guid, IFood>> GetEnumerator() => _foods.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
