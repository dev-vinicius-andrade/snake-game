namespace Application.Manager.Api.Rooms;

/// <summary>A public room as anyone may see it: no id, no code and no server, so it cannot be used to get in.</summary>
public sealed record OpenRoom(string? Name, int Players, int MaxPlayers);

/// <summary>
/// What the lobby shows of the rooms that are open now (docs/ROOMS.md). Private rooms are in the totals only: their name and their invite code
/// are never in <see cref="List"/>. Players are people; a game server leaves its bot snakes out of the number it sends.
/// </summary>
/// <param name="Rooms">How many rooms are open, private ones included.</param>
/// <param name="Players">How many people are in them, private rooms included.</param>
/// <param name="List">The public rooms, fullest first, at most <see cref="MaxListed"/>.</param>
public sealed record OpenRoomsSummary(int Rooms, int Players, IReadOnlyList<OpenRoom> List)
{
    /// <summary>The most rooms listed: the lobby shows a short list, and the answer stays small however many rooms there are.</summary>
    public const int MaxListed = 20;

    public static OpenRoomsSummary From(IReadOnlyList<RegisteredRoom> rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        var list = rooms
            .Select(room => room.Summary)
            .Where(summary => !summary.IsPrivate)
            .OrderByDescending(summary => summary.Players)
            .ThenBy(summary => summary.CreatedAt)
            .Take(MaxListed)
            .Select(summary => new OpenRoom(summary.Name, Math.Max(0, summary.Players), summary.MaxPlayers))
            .ToList()
            .AsReadOnly();
        return new OpenRoomsSummary(rooms.Count, rooms.Sum(room => Math.Max(0, room.Summary.Players)), list);
    }
}
