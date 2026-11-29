using System.Collections.Concurrent;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Stats;

/// <summary>
/// Keeps the best scores of the lives that ended until they are sent to the manager (ScoreReportWorkerService), for the score boards of
/// the lobby. One score per snake: the best of an account, or of a name (case does not matter) without one. The game loop only writes
/// here, so it never waits.
/// </summary>
public sealed class ScoreReports : IScoreReporter
{
    /// <summary>A life that never got this far is not worth a place on a board.</summary>
    public const long MinScore = 10;

    /// <summary>The most snakes waiting to be sent; with the manager away for long, new ones are dropped and the known ones still improve.</summary>
    public const int Capacity = 2000;

    private readonly ConcurrentDictionary<string, ReportedScore> _waiting = new(StringComparer.Ordinal);

    public void Report(string name, Guid? accountId, long score)
    {
        if (score < MinScore || string.IsNullOrWhiteSpace(name)) return;
        var key = accountId is Guid account ? "a:" + account.ToString("N") : "n:" + name.Trim().ToLowerInvariant();
        if (_waiting.Count >= Capacity && !_waiting.ContainsKey(key)) return;
        var reported = new ReportedScore(name.Trim(), accountId, score);
        _waiting.AddOrUpdate(key, reported, (_, waiting) => waiting.Score >= score ? waiting : reported);
    }

    /// <summary>What is waiting, which is then forgotten.</summary>
    public IReadOnlyCollection<ReportedScore> Take()
    {
        var taken = new List<ReportedScore>();
        foreach (var key in _waiting.Keys)
            if (_waiting.TryRemove(key, out var score)) taken.Add(score);
        return taken;
    }
}
