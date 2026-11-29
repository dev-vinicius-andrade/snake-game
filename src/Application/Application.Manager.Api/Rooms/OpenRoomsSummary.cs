using Library.Commons.Api.Entities.Requests.Room;

namespace Application.Manager.Api.Rooms;

/// <summary>A public room as anyone may see it: no id, no code and no server, so it cannot be used to get in.</summary>
public sealed record OpenRoom(string? Name, int Players, int MaxPlayers);

/// <summary>
/// What the lobby shows of the rooms that are open now (docs/ROOMS.md). Private rooms are in the totals only: their name and their invite code
/// are never in <see cref="List"/>. Players are the snakes a person that joins plays with, people and bot snakes alike, when the game server
/// tells them (<see cref="RoomSummary.Snakes"/>), else the people. The made-up rooms of <see cref="SimulatedRooms"/> are counted and listed
/// like the public ones.
/// </summary>
/// <param name="Rooms">How many rooms are open, private ones included.</param>
/// <param name="Players">How many play in them, private rooms included.</param>
/// <param name="List">The public rooms, fullest first, at most <see cref="MaxListed"/>.</param>
public sealed record OpenRoomsSummary(int Rooms, int Players, IReadOnlyList<OpenRoom> List)
{
    /// <summary>The most rooms listed: the lobby shows a short list, and the answer stays small however many rooms there are.</summary>
    public const int MaxListed = 20;

    /// <param name="simulated">Made-up rooms to count and list with the real ones; none when left out.</param>
    public static OpenRoomsSummary From(IReadOnlyList<RegisteredRoom> rooms, IReadOnlyList<OpenRoom>? simulated = null)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        var madeUp = simulated ?? [];
        var list = rooms
            .Select(room => room.Summary)
            .Where(summary => !summary.IsPrivate)
            .OrderBy(summary => summary.CreatedAt)
            .Select(summary => new OpenRoom(summary.Name, Playing(summary), Math.Max(0, summary.Capacity ?? summary.MaxPlayers)))
            .Concat(madeUp)
            .OrderByDescending(room => room.Players)
            .Take(MaxListed)
            .ToList()
            .AsReadOnly();
        var players = rooms.Sum(room => Playing(room.Summary)) + madeUp.Sum(room => room.Players);
        return new OpenRoomsSummary(rooms.Count + madeUp.Count, players, list);
    }

    private static int Playing(RoomSummary summary) => Math.Max(0, summary.Snakes ?? summary.Players);
}
