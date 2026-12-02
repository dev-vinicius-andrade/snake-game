using Application.Manager.Api.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// Kept lives in the database (<c>kept_lives</c>). Ending one is a write guarded by <see cref="KeptLifeRow.Version"/>: of two managers or two requests
/// ending the same life at once (two tabs, a replayed request, the cleanup), one wins and the other is told it lost, so a life is taken once and its
/// report applied once. Without the table every call throws, and <see cref="KeptLifeService"/> turns that into "nothing kept".
/// </summary>
public sealed class EfKeptLifeStore(IDbContextFactory<SnakeDbContext> factory) : IKeptLifeStore
{
    public void Add(KeptLifeRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        using var context = factory.CreateDbContext();
        context.KeptLives.Add(new KeptLifeRow
        {
            Id = record.Id, OwnerKey = record.Owner, Origin = record.Origin, Kind = record.Kind, Document = record.Document, AccountId = record.AccountId,
            AbandonReport = record.AbandonReport, KeptAt = record.KeptAt, ExpiresAt = record.ExpiresAt, Outcome = (int)KeptOutcome.Kept, Version = 1,
        });
        context.SaveChanges();
    }

    public IReadOnlyList<KeptLifeRecord> Open(string owner)
    {
        using var context = factory.CreateDbContext();
        return context.KeptLives.AsNoTracking().Where(row => row.OwnerKey == owner && row.Outcome == (int)KeptOutcome.Kept).AsEnumerable()
            .OrderByDescending(row => row.KeptAt).Select(ToRecord).ToList();
    }

    public bool End(Guid id, KeptOutcome outcome, DateTimeOffset at)
    {
        using var context = factory.CreateDbContext();
        var row = context.KeptLives.SingleOrDefault(kept => kept.Id == id);
        if (row is null || row.Outcome != (int)KeptOutcome.Kept) return false;
        row.Outcome = (int)outcome;
        row.EndedAt = at;
        row.Version++;
        try
        {
            context.SaveChanges();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    public IReadOnlyList<KeptLifeRecord> Due(DateTimeOffset now, int max)
    {
        using var context = factory.CreateDbContext();
        return context.KeptLives.AsNoTracking().Where(row => row.Outcome == (int)KeptOutcome.Kept).AsEnumerable()
            .Where(row => row.ExpiresAt <= now).OrderBy(row => row.ExpiresAt).Take(max).Select(ToRecord).ToList();
    }

    public KeptLifeCounts Count(DateTimeOffset now, DateTimeOffset since)
    {
        using var context = factory.CreateDbContext();
        var rows = context.KeptLives.AsNoTracking().Select(row => new { row.Kind, row.Outcome, row.ExpiresAt, row.EndedAt }).AsEnumerable().ToList();
        var inKeeping = KeptLifeKinds.All.ToDictionary(kind => kind, kind => rows.Count(row => row.Outcome == (int)KeptOutcome.Kept && row.Kind == kind && row.ExpiresAt > now));
        return new KeptLifeCounts(inKeeping,
            rows.Count(row => row.Outcome == (int)KeptOutcome.Taken && row.EndedAt >= since),
            rows.Count(row => row.Outcome == (int)KeptOutcome.Expired && row.EndedAt >= since));
    }

    public int Prune(DateTimeOffset before)
    {
        using var context = factory.CreateDbContext();
        var old = context.KeptLives.Where(row => row.Outcome != (int)KeptOutcome.Kept).AsEnumerable().Where(row => row.EndedAt < before).ToList();
        context.KeptLives.RemoveRange(old);
        context.SaveChanges();
        return old.Count;
    }

    private static KeptLifeRecord ToRecord(KeptLifeRow row)
        => new(row.Id, row.OwnerKey, row.Origin, row.Kind, row.Document, row.AccountId, row.AbandonReport, row.KeptAt, row.ExpiresAt);
}
