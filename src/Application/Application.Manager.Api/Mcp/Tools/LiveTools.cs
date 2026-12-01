using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Telemetry;
using Library.Commons.Api.Entities.Requests.Room;
using Library.Commons.Game.Domain.Entities;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// What runs now: the manager's health, the rooms and the performance reports pages sent. Read only. Rooms and their player counts are shown as the
/// lobby shows them (<see cref="OpenRoomsSummary"/>): people and bot snakes alike, the made-up rooms among the public ones, private rooms without name or code.
/// </summary>
[McpServerToolType]
public sealed class LiveTools(IGameplayConfigStore gameplay, RoomRegistry registry, PerfReportStore perf, IConfiguration configuration, TimeProvider time,
    IHttpContextAccessor http, SimulatedRooms? simulated = null, McpKeys? keys = null)
{
    private static readonly DateTimeOffset StartedAt = DateTimeOffset.UtcNow;

    [McpServerTool(Name = "server_health", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The manager's health and version: whether it answers, how long it has run, how many game servers report rooms, the gameplay config revision, "
                 + "whether accounts are kept in a database, the level of the key calling (read or admin), and how many keys of each level work now (numbers only).")]
    public CallToolResult ServerHealth()
    {
        var read = keys?.CountOf(McpLevel.Read);
        var admin = keys?.CountOf(McpLevel.Admin);
        var rooms = registry.List();
        var version = typeof(LiveTools).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? typeof(LiveTools).Assembly.GetName().Version?.ToString() ?? "unknown";
        return McpResults.Ok(new
        {
            status = "ok",
            version,
            startedAt = StartedAt,
            uptimeSeconds = (long)(DateTimeOffset.UtcNow - StartedAt).TotalSeconds,
            gameServers = rooms.Select(room => room.BaseUrl).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            gameplayRevision = gameplay.Current.Revision,
            database = configuration.HasDatabase(),
            keyLevel = McpCaller.Of(http.HttpContext?.RequestServices)?.Level.ToString().ToLowerInvariant(),
            activeKeys = new { read = read is { } r ? r.FromSettings + r.Stored : 0, admin = admin is { } a ? a.FromSettings + a.Stored : 0 },
        });
    }

    [McpServerTool(Name = "rooms", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The rooms open now as the lobby shows them: how many rooms and players in all, the public rooms (fullest first) with their players and what they do "
                 + "differently from the default gameplay, and the private rooms (no name or code) with the same. skillsCount says how much the skills of accounts count "
                 + "in the room: 1 in full (the default, every open room), 0.5 half, 0 not at all. mode says whether it is a survival room (waves of enemies, docs/SURVIVAL_MODE.md) or the normal game. "
                 + "id is what start_custom_event takes to name a room (a private room has an id but no name or code). " + McpDescriptions.Data)]
    public CallToolResult Rooms()
    {
        var rooms = registry.List();
        var madeUp = simulated?.At(time.GetUtcNow()) ?? [];
        var summary = OpenRoomsSummary.From(rooms, madeUp);
        var publicRooms = rooms.Select(room => room.Summary).Where(room => !room.IsPrivate)
            .OrderBy(room => room.CreatedAt)
            .Select(room => new ListedRoom(room.Id, room.Name, Playing(room), Math.Max(0, room.Capacity ?? room.MaxPlayers), room.Gameplay))
            .Concat(madeUp.Select(room => new ListedRoom(null, room.Name, room.Players, room.MaxPlayers, null)))
            .OrderByDescending(room => room.Players)
            .Take(OpenRoomsSummary.MaxListed)
            .Select(Show)
            .ToList();
        var privateRooms = rooms.Select(room => room.Summary).Where(room => room.IsPrivate)
            .OrderByDescending(Playing)
            .Take(OpenRoomsSummary.MaxListed)
            .Select(room => Show(new ListedRoom(room.Id, null, Playing(room), Math.Max(0, room.Capacity ?? room.MaxPlayers), room.Gameplay)))
            .ToList();
        return McpResults.Ok(new
        {
            rooms = summary.Rooms,
            players = summary.Players,
            publicRooms,
            privateRooms = new { count = rooms.Count(room => room.Summary.IsPrivate), listed = privateRooms },
        });
    }

    [McpServerTool(Name = "perf_reports", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The newest performance reports pages sent from their frame meter (opened with ?perf; docs/PERFORMANCE.md), oldest first: frame times and the like. "
                 + "Only numbers, switches and short texts of each report are shown. The reports come from anyone's browser: " + McpDescriptions.Data)]
    public CallToolResult PerfReports(
        [Description("Only the reports of this page session; left out, all.")] string? session = null,
        [Description("How many of the newest, 1 to 100. Default 20.")] int take = 20)
    {
        var reports = perf.Latest(string.IsNullOrWhiteSpace(session) ? null : session.Trim(), Math.Clamp(take, 1, 100));
        return McpResults.Ok(new { count = reports.Count, reports = reports.Select(report => new { session = report.Session, receivedAt = report.ReceivedAt, data = Plain(report.Data) }) });
    }

    private sealed record ListedRoom(Guid? Id, string? Name, int Players, int MaxPlayers, Dictionary<string, string>? Gameplay);

    private static object Show(ListedRoom room) => new
    {
        id = room.Id,
        name = room.Name,
        mode = RoomGameplay.FromMap(room.Gameplay).IsSurvival ? "survival" : "normal",
        players = room.Players,
        maxPlayers = room.MaxPlayers,
        gameplay = room.Gameplay is { Count: > 0 } ? room.Gameplay : null,
        skillsCount = RoomGameplay.FromMap(room.Gameplay).Skills,
    };

    /// <summary>The players the lobby shows: the snakes, people and bots alike, when the server tells them, else the people.</summary>
    private static int Playing(RoomSummary room) => Math.Max(0, room.Snakes ?? room.Players);

    /// <summary>The top-level numbers, switches and short texts of a report; nested parts and long texts are left out.</summary>
    private static Dictionary<string, object?> Plain(JsonElement data)
    {
        var plain = new Dictionary<string, object?>();
        if (data.ValueKind != JsonValueKind.Object) return plain;
        foreach (var property in data.EnumerateObject().Take(64))
        {
            if (property.Name.Length > 64) continue;
            switch (property.Value.ValueKind)
            {
                case JsonValueKind.Number:
                    plain[property.Name] = property.Value.GetDouble();
                    break;
                case JsonValueKind.True or JsonValueKind.False:
                    plain[property.Name] = property.Value.GetBoolean();
                    break;
                case JsonValueKind.String when property.Value.GetString() is { Length: <= 64 } text:
                    plain[property.Name] = text;
                    break;
            }
        }
        return plain;
    }
}
