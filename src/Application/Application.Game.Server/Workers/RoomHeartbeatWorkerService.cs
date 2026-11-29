using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Workers;

/// <summary>
/// Tells the manager every few seconds which rooms this server has, how many people are in them, and how many snakes a person that
/// joins plays with (the people and the bots, docs/BOTS.md): the lobby shows the snakes.
/// </summary>
public class RoomHeartbeatWorkerService(
    IRoomsService rooms, IPlayerRoomService playerRooms, IManagementApiService management, Serilog.ILogger logger, BotRunner? bots = null) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await SendAsync();
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task SendAsync()
    {
        try
        {
            var snapshots = rooms.GetRooms().Select(Snapshot).ToArray();
            await management.SendHeartbeatAsync(snapshots);
        }
        catch (Exception exception)
        {
            logger.Warning(exception, "Could not send the room heartbeat");
        }
    }

    private RoomSnapshot Snapshot(IRoom room)
    {
        var people = (int)playerRooms.CountPlayers(room);
        return new RoomSnapshot(room, people, people + (bots?.BotsFor(room, people) ?? 0), playerRooms.CapacityOf(room));
    }
}
