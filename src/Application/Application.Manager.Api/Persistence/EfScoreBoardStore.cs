using Application.Manager.Api.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// The score boards in the table <c>scores</c>. The table is small (a few boards of at most <see cref="ScoreBoard.Kept"/> rows), so a
/// change reads it whole, works out what stays (<see cref="ScoreBoard.With"/>) and saves the difference in one transaction. When two
/// changes meet, the one that loses starts again from what the other saved.
/// </summary>
public sealed class EfScoreBoardStore(IDbContextFactory<SnakeDbContext> factory) : IScoreBoardStore
{
    private const int Attempts = 4;

    public void Apply(IReadOnlyCollection<ScoreEntry> reported, IReadOnlyCollection<string> livePeriods)
    {
        ArgumentNullException.ThrowIfNull(reported);
        ArgumentNullException.ThrowIfNull(livePeriods);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                ApplyOnce(reported, livePeriods);
                return;
            }
            catch (DbUpdateException) when (attempt < Attempts)
            {
                // Another change was saved first: look again at what it left.
            }
        }
    }

    public IReadOnlyList<ScoreEntry> Top(string period, int count)
    {
        using var context = factory.CreateDbContext();
        var board = context.Scores.AsNoTracking().Where(row => row.Period == period).ToList().Select(ToEntry);
        return ScoreBoard.InOrder(board).Take(Math.Max(0, count)).ToList().AsReadOnly();
    }

    private void ApplyOnce(IReadOnlyCollection<ScoreEntry> reported, IReadOnlyCollection<string> livePeriods)
    {
        using var context = factory.CreateDbContext();
        var rows = context.Scores.ToList();
        var staying = ScoreBoard.With(rows.Select(ToEntry), reported, livePeriods).ToDictionary(entry => (entry.Period, entry.Key));
        foreach (var row in rows)
        {
            if (staying.Remove((row.Period, row.Key), out var entry)) Copy(entry, row);
            else context.Scores.Remove(row);
        }
        context.Scores.AddRange(staying.Values.Select(entry => Copy(entry, new ScoreRow { Period = entry.Period, Key = entry.Key })));
        context.SaveChanges();
    }

    private static ScoreRow Copy(ScoreEntry entry, ScoreRow row)
    {
        row.Name = entry.Name;
        row.Score = entry.Score;
        row.ReachedAt = entry.ReachedAt.ToUniversalTime();
        return row;
    }

    private static ScoreEntry ToEntry(ScoreRow row) => new(row.Period, row.Key, row.Name, row.Score, row.ReachedAt);
}
