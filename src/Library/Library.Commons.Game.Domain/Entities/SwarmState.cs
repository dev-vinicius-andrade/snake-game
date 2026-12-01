namespace Library.Commons.Game.Domain.Entities;

/// <summary>The kinds of enemy of a survival room (docs/SURVIVAL_MODE.md, section 2). Only the Mite so far.</summary>
public enum EnemyKind : byte
{
    /// <summary>The swarm: a small chaser with one hit point that bites once and breaks.</summary>
    Mite = 0
}

/// <summary>
/// The swarm of a survival room (docs/SURVIVAL_MODE.md): the enemies as plain arrays, one entry per enemy, sized to the cap and made once,
/// so a step of the swarm makes no garbage. An enemy is not a snake and not a player: it has no name, no connection, no path, and its id
/// is a whole number of its own. The living enemies are the first <see cref="Count"/> entries, in the order of their ids. The rest of the
/// arrays are what a step works with: the snakes it chases and the points of their bodies, filed on grids, and what touched what.
/// </summary>
public sealed class SwarmState
{
    public SwarmState(int capacity, double width, double height, double cell)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Must be at least 1.");
        X = new float[capacity];
        Y = new float[capacity];
        DirX = new float[capacity];
        DirY = new float[capacity];
        Hp = new short[capacity];
        MaxHp = new short[capacity];
        Kind = new EnemyKind[capacity];
        Id = new int[capacity];
        ContactEnemy = new int[capacity];
        ContactTarget = new int[capacity];
        ContactSegment = new int[capacity];
        Width = width;
        Height = height;
        Grid = new SwarmGrid(width, height, cell, capacity);
        BodyGrid = new SwarmGrid(width, height, cell, 256);
    }

    public double Width { get; }
    public double Height { get; }
    public int Capacity => X.Length;

    /// <summary>The middle of each enemy, in world units.</summary>
    public float[] X { get; }
    public float[] Y { get; }

    /// <summary>The way each enemy is heading, a vector of length 1.</summary>
    public float[] DirX { get; }
    public float[] DirY { get; }

    /// <summary>Hit points left; 0 or less is dead, and gone at the end of the step.</summary>
    public short[] Hp { get; }
    public short[] MaxHp { get; }
    public EnemyKind[] Kind { get; }
    public int[] Id { get; }

    /// <summary>How many enemies there are: the first entries of the arrays.</summary>
    public int Count { get; private set; }

    /// <summary>The id the next enemy gets. Ids only go up, so the arrays stay in their order.</summary>
    public int NextId { get; private set; } = 1;

    /// <summary>The enemies filed by where they are, as the last step left them.</summary>
    public SwarmGrid Grid { get; }

    /// <summary>The points of the bodies of the snakes, filed by where they are, for the bites.</summary>
    public SwarmGrid BodyGrid { get; }

    /// <summary>Ticks of the room seen; the swarm moves every second one.</summary>
    public long Ticks { get; set; }

    /// <summary>Steps the swarm made: one per two ticks. The snapshots send half the enemies each by the parity of it.</summary>
    public long Steps { get; set; }

    /// <summary>Seconds the run has gone on: the time of the curve of the swarm.</summary>
    public double RunSeconds { get; set; }

    /// <summary>Spawns owed and not made yet (a fraction of one, or what the spawn rate let pile up).</summary>
    public double SpawnCredit { get; set; }

    /// <summary>Spawns that the cap did not let be made.</summary>
    public long Skipped { get; set; }

    /// <summary>Enemies that died in the run, by shots, rams or their own bite.</summary>
    public long Fallen { get; set; }

    /// <summary>The snakes the swarm chases this step: the middle of each head, half its width, and the snake.</summary>
    public float[] TargetX { get; private set; } = new float[4];
    public float[] TargetY { get; private set; } = new float[4];
    public float[] TargetRadius { get; private set; } = new float[4];
    public Guid[] TargetGuid { get; private set; } = new Guid[4];
    public int TargetCount { get; private set; }

    /// <summary>The middle of every body segment of those snakes but the head, whose snake (an index of the targets) and which segment.</summary>
    public float[] BodyX { get; private set; } = new float[256];
    public float[] BodyY { get; private set; } = new float[256];
    public int[] BodyOwner { get; private set; } = new int[256];
    public int[] BodySegment { get; private set; } = new int[256];
    public int BodyCount { get; private set; }

    /// <summary>What each enemy touched this step: the enemy, the snake (an index of the targets) and the segment, -1 for the head.</summary>
    public int[] ContactEnemy { get; }
    public int[] ContactTarget { get; }
    public int[] ContactSegment { get; }
    public int ContactCount { get; set; }

    /// <summary>When each snake was last bitten, in seconds of the run.</summary>
    public Dictionary<Guid, double> BittenAt { get; } = new();

    /// <summary>A guid that stands for the enemy with this id where the rules keep guids (what a piercing shot went through).</summary>
    public static Guid GuidOf(int id) => new(id, 0x5357, 0x524d, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>Adds an enemy at the end. The index it got, or -1 when the arrays are full.</summary>
    public int Add(EnemyKind kind, float x, float y, short hp, float dirX, float dirY)
    {
        if (Count >= Capacity) return -1;
        var index = Count++;
        X[index] = x;
        Y[index] = y;
        DirX[index] = dirX;
        DirY[index] = dirY;
        Hp[index] = hp;
        MaxHp[index] = hp;
        Kind[index] = kind;
        Id[index] = NextId++;
        return index;
    }

    /// <summary>Takes the dead out, keeping the living in their order. The grid is out of date until it is built again.</summary>
    public int Compact()
    {
        var kept = 0;
        for (var index = 0; index < Count; index++)
        {
            if (Hp[index] <= 0) continue;
            if (kept != index) Move(index, kept);
            kept++;
        }
        var removed = Count - kept;
        Count = kept;
        return removed;
    }

    /// <summary>A new run: no enemies, the clock at zero. Ids go on from where they were.</summary>
    public void Reset()
    {
        Count = 0;
        ContactCount = 0;
        RunSeconds = 0;
        SpawnCredit = 0;
        Skipped = 0;
        Fallen = 0;
        BittenAt.Clear();
        Grid.Build(X, Y, 0);
    }

    public void ClearTargets()
    {
        TargetCount = 0;
        BodyCount = 0;
    }

    public int AddTarget(Guid snake, float x, float y, float radius)
    {
        if (TargetCount == TargetX.Length)
        {
            TargetX = Grown(TargetX);
            TargetY = Grown(TargetY);
            TargetRadius = Grown(TargetRadius);
            TargetGuid = Grown(TargetGuid);
        }
        var index = TargetCount++;
        TargetX[index] = x;
        TargetY[index] = y;
        TargetRadius[index] = radius;
        TargetGuid[index] = snake;
        return index;
    }

    public void AddBodyPoint(int target, int segment, float x, float y)
    {
        if (BodyCount == BodyX.Length)
        {
            BodyX = Grown(BodyX);
            BodyY = Grown(BodyY);
            BodyOwner = Grown(BodyOwner);
            BodySegment = Grown(BodySegment);
        }
        var index = BodyCount++;
        BodyX[index] = x;
        BodyY[index] = y;
        BodyOwner[index] = target;
        BodySegment[index] = segment;
    }

    private void Move(int from, int to)
    {
        X[to] = X[from];
        Y[to] = Y[from];
        DirX[to] = DirX[from];
        DirY[to] = DirY[from];
        Hp[to] = Hp[from];
        MaxHp[to] = MaxHp[from];
        Kind[to] = Kind[from];
        Id[to] = Id[from];
    }

    private static T[] Grown<T>(T[] array)
    {
        var grown = new T[array.Length * 2];
        Array.Copy(array, grown, array.Length);
        return grown;
    }
}
