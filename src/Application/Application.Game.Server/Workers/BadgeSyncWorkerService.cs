using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Workers;

/// <summary>
/// Asks the manager every few seconds for the badges of the accounts playing here (people and bot snakes alike) and puts each on its
/// snake, so the ranking of the room shows it next to the name. A badge earned while playing shows up the next time. While the manager
/// does not answer, the snakes keep the badge they had.
/// </summary>
public class BadgeSyncWorkerService(IRoomsService rooms, IGameStateService gameStates, IManagementApiService management, Serilog.ILogger logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await SyncAsync();
    }

    public async Task SyncAsync()
    {
        try
        {
            var players = rooms.GetRooms().Select(room => gameStates.GetGameState(room)).Where(state => state is not null)
                .SelectMany(state => state!.Players.Values.ToArray()).Where(player => player.AccountId is not null).ToArray();
            if (players.Length == 0) return;
            var badges = await management.GetBadgesAsync(players.Select(player => player.AccountId!.Value).Distinct().ToArray());
            if (badges is null) return;
            foreach (var player in players)
            {
                var badge = badges.GetValueOrDefault(player.AccountId!.Value);
                (player.Badge, player.BadgeId) = (badge?.Icon, string.IsNullOrEmpty(badge?.Id) ? null : badge.Id);
            }
        }
        catch (Exception exception)
        {
            logger.Warning(exception, "Could not ask for the badges of the players");
        }
    }
}
