using System.Globalization;
using Application.Manager.Api.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// Progress in the database (<c>progress</c>). A change is one save, and <see cref="ProgressRow.Version"/> is a concurrency token: when two
/// changes of one account run at once, the one that loses starts again from what the winner saved, so no experience is counted twice or lost.
/// </summary>
public sealed class EfProgressStore(IDbContextFactory<SnakeDbContext> factory) : IProgressStore
{
    private const int Attempts = 8;
    private const string DayFormat = "yyyy-MM-dd";

    public Progress Get(Guid accountId)
    {
        using var context = factory.CreateDbContext();
        return Of(context.Progress.AsNoTracking().SingleOrDefault(row => row.AccountId == accountId));
    }

    public IReadOnlyDictionary<Guid, long> XpOf(IReadOnlyCollection<Guid> accountIds)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        if (accountIds.Count == 0) return new Dictionary<Guid, long>();
        var ids = accountIds.Distinct().ToList();
        using var context = factory.CreateDbContext();
        return context.Progress.AsNoTracking().Where(row => ids.Contains(row.AccountId)).ToDictionary(row => row.AccountId, row => row.Xp);
    }

    public Progress Change(Guid accountId, Func<Progress, Progress?> change)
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

    private Progress ChangeOnce(Guid accountId, Func<Progress, Progress?> change)
    {
        using var context = factory.CreateDbContext();
        var row = context.Progress.SingleOrDefault(kept => kept.AccountId == accountId);
        var kept = Of(row);
        if (change(kept) is not { } wanted) return kept;
        if (row is null)
            context.Progress.Add(new ProgressRow
            {
                AccountId = accountId, Xp = wanted.Xp, LastDailyOn = Day(wanted.LastDailyOn), RuleXpOn = Day(wanted.RuleXpOn), RuleXpToday = wanted.RuleXpToday, Version = 1,
            });
        else
        {
            row.Xp = wanted.Xp;
            row.LastDailyOn = Day(wanted.LastDailyOn);
            row.RuleXpOn = Day(wanted.RuleXpOn);
            row.RuleXpToday = wanted.RuleXpToday;
            row.Version++;
        }
        context.SaveChanges();
        return wanted;
    }

    public RulePaidCount RuleXpPaidOn(DateOnly day, long cap)
    {
        var on = Day(day);
        using var context = factory.CreateDbContext();
        var paid = context.Progress.AsNoTracking().Where(row => row.RuleXpOn == on && row.RuleXpToday > 0).Select(row => row.RuleXpToday).ToList();
        return new RulePaidCount(paid.Count, paid.Sum(), paid.Count(today => today >= cap));
    }

    private static Progress Of(ProgressRow? row)
        => row is null
            ? Progress.None
            : new Progress(row.Xp, ParseDay(row.LastDailyOn), ParseDay(row.RuleXpOn), row.RuleXpToday);

    private static DateOnly? ParseDay(string? text)
        => DateOnly.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static string? Day(DateOnly? day) => day?.ToString(DayFormat, CultureInfo.InvariantCulture);
}
