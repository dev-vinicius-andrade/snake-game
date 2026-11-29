using Application.Game.Server.Stats;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Workers;

/// <summary>
/// Sends the best scores of the lives that ended to the manager every few seconds, away from the game loop. What the manager did not
/// take waits for the next time.
/// </summary>
public class ScoreReportWorkerService(ScoreReports reports, IManagementApiService management, Serilog.ILogger logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await SendAsync();
    }

    public async Task SendAsync()
    {
        var scores = reports.Take();
        if (scores.Count == 0) return;
        try
        {
            if (await management.SendScoresAsync(scores)) return;
        }
        catch (Exception exception)
        {
            logger.Warning(exception, "Could not send the scores to the manager");
        }
        foreach (var score in scores) reports.Report(score.Name, score.AccountId, score.Score);
    }
}
