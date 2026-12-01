namespace Library.Commons.Game.Domain.Entities;

/// <summary>
/// Points of a room filed by the cell they lie in, so the few near a spot are found without a look at all of them. Rebuilt from the
/// points every step by a counting sort into arrays made once (docs/SURVIVAL_MODE.md, section 6): a step makes no garbage. The world
/// wraps, so the cells past an edge are the ones on the other side. A cell is at least as big as asked, and there are at least 3 on each
/// side, so the 3 x 3 cells round a spot hold everything within a cell of it and never the same cell twice.
/// </summary>
public sealed class SwarmGrid
{
    private readonly int[] _start;
    private readonly int[] _cursor;
    private int[] _items;
    private int[] _cellOf;

    public SwarmGrid(double width, double height, double cell, int capacity)
    {
        if (cell <= 0) throw new ArgumentOutOfRangeException(nameof(cell), cell, "Must be greater than zero.");
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "The room must have a size.");
        Columns = Math.Max(3, (int)Math.Floor(width / cell));
        Rows = Math.Max(3, (int)Math.Floor(height / cell));
        CellWidth = width / Columns;
        CellHeight = height / Rows;
        _start = new int[Columns * Rows + 1];
        _cursor = new int[Columns * Rows];
        _items = new int[Math.Max(1, capacity)];
        _cellOf = new int[Math.Max(1, capacity)];
    }

    public double CellWidth { get; }
    public double CellHeight { get; }
    public int Columns { get; }
    public int Rows { get; }

    /// <summary>How many points were filed by the last <see cref="Build"/>.</summary>
    public int Count { get; private set; }

    /// <summary>Files the first <paramref name="count"/> points. The arrays grow only when there are more points than ever before.</summary>
    public void Build(float[] xs, float[] ys, int count)
    {
        if (count > _items.Length)
        {
            _items = new int[count * 2];
            _cellOf = new int[count * 2];
        }
        Array.Clear(_start);
        for (var index = 0; index < count; index++)
        {
            var cell = CellIndex(ColumnOf(xs[index]), RowOf(ys[index]));
            _cellOf[index] = cell;
            _start[cell + 1]++;
        }
        for (var cell = 0; cell < _cursor.Length; cell++)
        {
            _start[cell + 1] += _start[cell];
            _cursor[cell] = _start[cell];
        }
        for (var index = 0; index < count; index++) _items[_cursor[_cellOf[index]]++] = index;
        Count = count;
    }

    /// <summary>The column a coordinate falls in; one past an edge is on the other side.</summary>
    public int ColumnOf(double x) => Wrap((int)Math.Floor(x / CellWidth), Columns);

    public int RowOf(double y) => Wrap((int)Math.Floor(y / CellHeight), Rows);

    /// <summary>The indexes of the points filed in a cell; a column or row past an edge is the one on the other side.</summary>
    public ReadOnlySpan<int> ItemsIn(int column, int row)
    {
        var cell = CellIndex(Wrap(column, Columns), Wrap(row, Rows));
        return new ReadOnlySpan<int>(_items, _start[cell], _start[cell + 1] - _start[cell]);
    }

    private int CellIndex(int column, int row) => row * Columns + column;

    private static int Wrap(int value, int size) => ((value % size) + size) % size;
}
