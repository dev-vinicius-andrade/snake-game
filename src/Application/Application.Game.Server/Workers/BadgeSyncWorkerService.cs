using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Workers;

/// <summary>
/// Asks the manager every few seconds for the badges of the accounts playing here (people and bot snakes alike) and puts each on its
/// snake, so the ranking of the room shows it next to the name. A badge earned while playing shows up the next time. A snake that just
/// came is not kept waiting for that: it is asked for at the next step. While the manager does not answer, the snakes keep the badge
/// they had.
/// </summary>
public class BadgeSyncWorkerService(IRoomsService rooms, IGameStateService gameStates, IManagementApiService management, Serilog.ILogger logger) : BackgroundService
{
    /// <summary>How often it looks for snakes that just came.</summary>
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(2);

    /// <summary>Every this many steps (20 seconds) it asks for everyone, so a badge earned while playing shows up.</summary>
    public const int StepsPerSync = 10;

    /// <summary>The snakes whose badge was asked for.</summary>
    private HashSet<Guid> _asked = [];
    private int _steps;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Step);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await StepAsync();
    }

    /// <summary>One step: asks the manager when it is time to, or at once when a snake with an account came since it last asked.</summary>
    public Task StepAsync()
    {
        _steps++;
        return _steps >= StepsPerSync || PlayersWithAccounts().Any(player => !_asked.Contains(player.Guid)) ? SyncAsync() : Task.CompletedTask;
    }

    private IPlayer[] PlayersWithAccounts()
        => rooms.GetRooms().Select(room => gameStates.GetGameState(room)).Where(state => state is not null)
            .SelectMany(state => state!.Players.Values.ToArray()).Where(player => player.AccountId is not null).ToArray();

    public async Task SyncAsync()
    {
        try
        {
            _steps = 0;
            var players = PlayersWithAccounts();
            // Asked for, whatever the manager answers: one that does not answer is asked again at the next round, not every step.
            _asked = players.Select(player => player.Guid).ToHashSet();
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
