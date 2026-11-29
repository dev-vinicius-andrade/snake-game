using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Entities;

public enum FoodChangeKind
{
    Added,
    Removed,
    Moved
}

/// <summary>
/// One thing that happened to a food of a room: it appeared at <c>To</c>, went from <c>From</c>, or was moved from one to the other.
/// The places are the ones of that moment; the food itself may have moved on since.
/// </summary>
public readonly record struct FoodChange(FoodChangeKind Kind, IFood Food, double FromX, double FromY, double ToX, double ToY);

/// <summary>
/// The foods of a room, under their guids like any dictionary, and also filed by where they lie, on a grid of cells. Every snake looks
/// for food under its head (and, with a magnet, around it) on every tick: with the grid it looks at the few foods near it instead of
/// at every food of the room. Whoever adds or removes a food does it as on a dictionary and the grid follows; only a food that is
/// moved has to be told of (<see cref="Moved"/>). Safe to use from several threads, as the dictionary it replaces was: the food
/// generator adds foods while the loop of the room plays.
/// It also keeps the last changes in order (<see cref="ChangesSince"/>), so a player can be told what changed since it was last told
/// instead of having every food of its view compared again.
/// </summary>
public sealed class FoodField : IDictionary<Guid, IFood>
{
    /// <summary>The side of a cell, in world units: a few times the reach of a head, so a look under a head touches one to four cells.</summary>
    public const double Cell = 160;

    /// <summary>How many changes are kept. A player is told 30 times a second, so it only ever needs the last few dozen.</summary>
    public const int ChangesKept = 4096;

    /// <summary>Where a food is filed: its cell, and the place it was last known to lie at (the place the changes speak of).</summary>
    private readonly record struct Filed((int X, int Y) Cell, double X, double Y);

    private readonly ConcurrentDictionary<Guid, IFood> _foods = new();
    private readonly Dictionary<(int X, int Y), List<IFood>> _cells = new();
    private readonly Dictionary<Guid, Filed> _filed = new();
    /// <summary>The prizes among the foods: every player is told of them wherever they lie, so they are asked for on their own.</summary>
    private readonly Dictionary<Guid, IFood> _prizes = new();
    private readonly object _gate = new();

    /// <summary>The last changes, the change number n at index (n - 1) modulo the size.</summary>
    private readonly FoodChange[] _changes = new FoodChange[ChangesKept];
    /// <summary>How many changes there ever were.</summary>
    private long _version;
    /// <summary>The oldest version the changes can still be told from; later than the kept ones allow after the foods were all cleared.</summary>
    private long _toldFrom;

    private static (int X, int Y) CellAt(double x, double y) => ((int)Math.Floor(x / Cell), (int)Math.Floor(y / Cell));

    /// <summary>Goes up with every food that is added, removed or moved. The same number means the same foods at the same places.</summary>
    public long Version => Interlocked.Read(ref _version);

    /// <summary>
    /// Adds to <paramref name="into"/> the changes made after <paramref name="version"/>, in order, and returns the version they lead to.
    /// Returns -1, and adds nothing, when that is too long ago to tell (or the foods were all cleared since): the foods must then be read anew.
    /// </summary>
    public long ChangesSince(long version, List<FoodChange> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        lock (_gate)
        {
            if (version > _version || version < _toldFrom || _version - version > ChangesKept) return -1;
            for (var number = version + 1; number <= _version; number++) into.Add(_changes[(number - 1) % ChangesKept]);
            return _version;
        }
    }

    /// <summary>
    /// Runs <paramref name="read"/> while nothing can change the foods and returns the version they are at: what was read is exactly
    /// the foods of that version, so the changes after it can be told on top of it.
    /// </summary>
    public long Read(Action read)
    {
        ArgumentNullException.ThrowIfNull(read);
        lock (_gate)
        {
            read();
            return _version;
        }
    }

    private void Note(FoodChangeKind kind, IFood food, double fromX, double fromY, double toX, double toY)
    {
        _changes[_version % ChangesKept] = new FoodChange(kind, food, fromX, fromY, toX, toY);
        Interlocked.Increment(ref _version);
    }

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
        var (x, y) = (food.Position.X, food.Position.Y);
        var cell = CellAt(x, y);
        lock (_gate)
        {
            if (!_filed.TryGetValue(food.Guid, out var was) || (was.X == x && was.Y == y)) return;
            if (was.Cell == cell) _filed[food.Guid] = was with { X = x, Y = y };
            else
            {
                Unfile(food.Guid, was);
                File(food, x, y);
            }
            Note(FoodChangeKind.Moved, food, was.X, was.Y, x, y);
        }
    }

    private void File(IFood food, double x, double y)
    {
        var cell = CellAt(x, y);
        if (!_cells.TryGetValue(cell, out var foods)) _cells[cell] = foods = new List<IFood>(4);
        foods.Add(food);
        _filed[food.Guid] = new Filed(cell, x, y);
        if (food.Kind == FoodKind.Prize) _prizes[food.Guid] = food;
    }

    private void Unfile(Guid id, Filed filed)
    {
        _filed.Remove(id);
        _prizes.Remove(id);
        if (!_cells.TryGetValue(filed.Cell, out var foods)) return;
        var index = foods.FindIndex(food => food.Guid == id);
        if (index < 0) return;
        // The order within a cell means nothing: the last one takes the place of the one that goes.
        foods[index] = foods[^1];
        foods.RemoveAt(foods.Count - 1);
        if (foods.Count == 0) _cells.Remove(filed.Cell);
    }

    /// <summary>Takes the food out, if it is there. To be called with the gate held.</summary>
    private bool Take(Guid key)
    {
        if (!_foods.TryRemove(key, out var food)) return false;
        if (!_filed.TryGetValue(key, out var was)) return true;
        Unfile(key, was);
        Note(FoodChangeKind.Removed, food, was.X, was.Y, was.X, was.Y);
        return true;
    }

    private void Put(Guid key, IFood food, bool replace)
    {
        ArgumentNullException.ThrowIfNull(food);
        var (x, y) = (food.Position.X, food.Position.Y);
        lock (_gate)
        {
            if (_foods.ContainsKey(key))
            {
                if (!replace) throw new ArgumentException("A food with this id is in the room already.", nameof(key));
                Take(key);
            }
            _foods[key] = food;
            File(food, x, y);
            Note(FoodChangeKind.Added, food, x, y, x, y);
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
            return Take(key);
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
            // Not told food by food: whoever was told of the foods before has to read them anew.
            _toldFrom = Interlocked.Increment(ref _version);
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
