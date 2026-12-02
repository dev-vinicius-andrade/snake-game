using Application.Game.Server.Hubs;
using Domain.Game.Keeping;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace Application.Game.Server.Keeping;

/// <summary>
/// When the server is told to stop (SIGTERM: a deploy, maintenance), every living person's life goes into keeping before anything else stops, and each
/// player is told plainly whether it was kept (docs/GAME_DESIGN.md, 5c). Registered after the game loop, so it is stopped first, while the loop still
/// runs the rooms' commands and the hub still reaches the players. A server killed without the signal runs none of this: it simply keeps nothing, and
/// every kept life already at the manager is whole (each is one row).
/// </summary>
public sealed class KeepLivesOnShutdown(
    IPlayerRoomService playerRooms,
    IRoomInputQueue queue,
    LifeKeeper keeper,
    IHubContext<GameHub, IGameHubSendEvents> hub,
    Serilog.ILogger logger) : IHostedService
{
    /// <summary>The longest the rooms are given to hand over their people.</summary>
    public static readonly TimeSpan RoomTimeout = TimeSpan.FromSeconds(3);

    /// <summary>The longest the manager is tried for each life (it may be restarting itself during a deploy).</summary>
    public static readonly TimeSpan DepositTimeout = TimeSpan.FromSeconds(12);

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        var rooms = await Task.WhenAll(playerRooms.GetRoomsPlayers().Keys.Select(KeepRoomAsync));
        var departed = rooms.SelectMany(room => room.Departed).ToArray();
        var kept = await Task.WhenAll(departed.Select(departure => keeper.DepositAsync(departure, DepositTimeout, CancellationToken.None)));
        var tells = departed.Select((departure, index) => TellAsync(departure.Player.Id, kept[index]))
            .Concat(rooms.SelectMany(room => room.NotKept).Select(connection => TellAsync(connection, false)));
        await Task.WhenAll(tells);
        logger.Information("The server is stopping: {Kept} lives kept, {Lost} not", kept.Count(ok => ok), kept.Count(ok => !ok) + rooms.Sum(room => room.NotKept.Count));
    }

    private async Task<KeptRoom> KeepRoomAsync(Guid roomId)
    {
        var command = new KeepLivesCommand();
        try
        {
            queue.Enqueue(roomId, command);
            return await command.Completion.WaitAsync(RoomTimeout);
        }
        catch (Exception failure)
        {
            logger.Warning(failure, "The lives of room {RoomId} could not be kept", roomId);
            return new KeptRoom([], []);
        }
    }

    private async Task TellAsync(string connectionId, bool kept)
    {
        try
        {
            await hub.Clients.Client(connectionId).ServerRestarting(new ServerRestartingEvent { Kept = kept });
        }
        catch (Exception failure)
        {
            logger.Warning(failure, "Could not tell {ConnectionId} that the server is restarting", connectionId);
        }
    }
}
