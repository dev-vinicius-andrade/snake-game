using Application.Manager.Api.Accounts;
using Domain.Game.Rules;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// Skills in the database (<c>skill_allocations</c>, one row per account that spent a point). A change is one save, and
/// <see cref="SkillAllocationRow.Version"/> is a concurrency token: when two changes of one account run at once, the one that loses starts
/// again from what the winner saved, so a point is never spent twice.
/// </summary>
public sealed class EfSkillStore(IDbContextFactory<SnakeDbContext> factory) : ISkillStore
{
    private const int Attempts = 8;

    public IReadOnlyDictionary<string, int> Get(Guid accountId)
    {
        using var context = factory.CreateDbContext();
        return SkillRanks.Parse(context.SkillAllocations.AsNoTracking().SingleOrDefault(row => row.AccountId == accountId)?.Ranks);
    }

    public IReadOnlyDictionary<string, int> Change(Guid accountId, Func<IReadOnlyDictionary<string, int>, IReadOnlyDictionary<string, int>?> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return ChangeOnce(accountId, change);
            }
            catch (Exception exception) when (attempt < Attempts && exception is DbUpdateException)
            {
                // Another change of this account was saved first: look again at what it left.
            }
        }
    }

    private IReadOnlyDictionary<string, int> ChangeOnce(Guid accountId, Func<IReadOnlyDictionary<string, int>, IReadOnlyDictionary<string, int>?> change)
    {
        using var context = factory.CreateDbContext();
        var row = context.SkillAllocations.SingleOrDefault(kept => kept.AccountId == accountId);
        var kept = SkillRanks.Parse(row?.Ranks);
        if (change(kept) is not { } wanted) return kept;
        var text = SkillRanks.Format(wanted) ?? "";
        if (row is null)
            context.SkillAllocations.Add(new SkillAllocationRow { AccountId = accountId, Ranks = text, Version = 1 });
        else
        {
            row.Ranks = text;
            row.Version++;
        }
        context.SaveChanges();
        return SkillRanks.Parse(text);
    }
}
