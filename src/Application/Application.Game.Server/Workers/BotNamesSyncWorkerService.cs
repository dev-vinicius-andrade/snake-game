using Domain.Game.Rules;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Workers;

/// <summary>
/// Asks the manager, at the start and every few minutes, which of the names bots play under are the name of an account, and keeps
/// them in <see cref="ReservedNames"/>: a bot never plays under the name of a real player. While the manager does not answer, what
/// was known stays.
/// </summary>
public class BotNamesSyncWorkerService(IManagementApiService management, BotOptions options, ReservedNames reserved, Serilog.ILogger logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await SyncAsync();
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task SyncAsync()
    {
        try
        {
            var inUse = await management.GetNamesInUseAsync(options.NamesInForce().ToArray());
            if (inUse is not null) reserved.Set(inUse);
        }
        catch (Exception exception)
        {
            logger.Warning(exception, "Could not ask which bot names accounts have");
        }
    }
}
