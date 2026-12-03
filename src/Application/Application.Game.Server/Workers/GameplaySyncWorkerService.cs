using System.Diagnostics;
using Application.Game.Server.Services;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Workers;

/// <summary>
/// Keeps the gameplay config of this server the manager's (docs/GAME_SETTINGS.md). Two ways at once: a request held open at the manager
/// (<see cref="IManagementApiService.WaitForGameplayRevisionAsync"/>) that answers as soon as the revision moves on, so a change lands in well under a second; and,
/// as the fallback, the config asked for every few seconds. Either applies it when its revision is new; only one applies at a time.
/// </summary>
public class GameplaySyncWorkerService(IManagementApiService management, GameplayApplier applier, Serilog.ILogger logger,
    TimeSpan? interval = null, TimeSpan? retryAfter = null) : BackgroundService
{
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(5);

    /// <summary>An answer sooner than this that tells nothing new is waited out, so a manager that does not hold the request is not asked in a loop.</summary>
    private static readonly TimeSpan ShortestWait = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _applying = new(1, 1);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(PollAsync(stoppingToken), WatchAsync(stoppingToken));

    private async Task PollAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval ?? DefaultInterval);
        try
        {
            do
            {
                await SyncAsync(stoppingToken);
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task WatchAsync(CancellationToken stoppingToken)
    {
        string? told = null;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var after = told ?? applier.Revision;
                var clock = Stopwatch.StartNew();
                string? revision;
                try
                {
                    revision = await management.WaitForGameplayRevisionAsync(after, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.Warning(exception, "Could not wait for a new gameplay revision");
                    revision = null;
                }
                if (revision is null)
                {
                    // The manager could not be asked, or does not hold such requests: the poll carries on alone for a while.
                    await Task.Delay(retryAfter ?? DefaultInterval, stoppingToken);
                    continue;
                }
                if (revision != applier.Revision) await SyncAsync(stoppingToken);
                // Waited on from now on, even when it could not be applied (the poll tries it again), so a refused revision is not fetched in a loop.
                told = revision;
                if (revision == after && clock.Elapsed < ShortestWait) await Task.Delay(retryAfter ?? DefaultInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task SyncAsync(CancellationToken stoppingToken)
    {
        await _applying.WaitAsync(stoppingToken);
        try
        {
            applier.Apply(await management.GetGameplayJsonAsync());
        }
        catch (Exception exception)
        {
            logger.Warning(exception, "Could not fetch the gameplay config");
        }
        finally
        {
            _applying.Release();
        }
    }
}
