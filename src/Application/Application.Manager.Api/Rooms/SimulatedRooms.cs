namespace Application.Manager.Api.Rooms;

/// <summary>
/// Made-up rooms the lobby adds to the real ones, so the game does not read as empty to a visitor (docs/ROOMS.md). Bound from the
/// <c>LobbyConfiguration:SimulatedRooms</c> section. Nobody can join one: the lobby only shows numbers. They read as rooms that are full
/// or nearly so: a game fills a room before it opens the next, so a few full rooms and one filling up (the real one, where the visitor
/// goes) is what a busy game looks like, and many rooms with a few players each is not.
/// </summary>
public sealed record SimulatedRoomsOptions
{
    public const string SectionName = "LobbyConfiguration:SimulatedRooms";

    /// <summary>Off: the lobby shows the real rooms only.</summary>
    public bool Enabled { get; init; }

    /// <summary>The fewest made-up rooms shown at a time.</summary>
    public int MinRooms { get; init; } = 1;

    /// <summary>The most made-up rooms shown at a time.</summary>
    public int MaxRooms { get; init; } = 3;

    /// <summary>The fewest players a made-up room shows.</summary>
    public int MinPlayers { get; init; } = 24;

    /// <summary>The most players a made-up room shows; not above <see cref="RoomCapacity"/>.</summary>
    public int MaxPlayers { get; init; } = 30;

    /// <summary>The capacity a made-up room shows.</summary>
    public int RoomCapacity { get; init; } = 30;
}

/// <summary>
/// Works out the made-up rooms of a moment. The numbers come from the time alone, so every visitor sees the same ones and asking again
/// changes nothing; they drift slowly, a player at a time, as rooms do.
/// </summary>
public sealed class SimulatedRooms
{
    /// <summary>How long the number of rooms takes to go from one random value to the next.</summary>
    public static readonly TimeSpan RoomsPeriod = TimeSpan.FromMinutes(30);

    /// <summary>How long the players of a room take to go from one random value to the next.</summary>
    public static readonly TimeSpan PlayersPeriod = TimeSpan.FromMinutes(4);

    private const int RoomsSlot = -1;
    private readonly SimulatedRoomsOptions _options;

    public SimulatedRooms(SimulatedRoomsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <summary>The made-up rooms at <paramref name="now"/>; none when switched off.</summary>
    public IReadOnlyList<OpenRoom> At(DateTimeOffset now)
    {
        if (!_options.Enabled) return [];
        var rooms = Between(_options.MinRooms, _options.MaxRooms, Drift(RoomsSlot, now, RoomsPeriod));
        return Enumerable.Range(0, rooms)
            .Select(slot => new OpenRoom(null, Between(_options.MinPlayers, _options.MaxPlayers, Drift(slot, now, PlayersPeriod)), Math.Max(0, _options.RoomCapacity)))
            .ToList()
            .AsReadOnly();
    }

    private static int Between(int lowest, int highest, double share)
    {
        var low = Math.Max(0, lowest);
        return low + (int)Math.Round(Math.Max(0, highest - low) * share);
    }

    /// <summary>A number from 0 to 1 that goes smoothly from one random value to the next every <paramref name="period"/>.</summary>
    private static double Drift(int slot, DateTimeOffset now, TimeSpan period)
    {
        var periods = now.ToUnixTimeMilliseconds() / period.TotalMilliseconds;
        var step = (long)Math.Floor(periods);
        var along = periods - step;
        return Unit(slot, step) * (1 - along) + Unit(slot, step + 1) * along;
    }

    /// <summary>The same number from 0 to 1 for the same slot and step, wherever and whenever it is asked.</summary>
    private static double Unit(int slot, long step)
    {
        unchecked
        {
            var mixed = (ulong)step * 0x9E3779B97F4A7C15UL + (ulong)(slot + 7) * 0xBF58476D1CE4E5B9UL;
            mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
            mixed ^= mixed >> 31;
            return (mixed >> 11) / (double)(1UL << 53);
        }
    }
}
