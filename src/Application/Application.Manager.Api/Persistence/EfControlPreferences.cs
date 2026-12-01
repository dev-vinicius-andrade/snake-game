using Application.Manager.Api.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// Control preferences in the database (<c>account_preferences</c>, one row per account that saved some). A save is one write, and
/// <see cref="AccountPreferencesRow.Version"/> is a concurrency token: when two saves of one account meet, the one that loses looks again at what the
/// winner kept, so a newer document is never replaced by an older one. Without the table every call throws, and <see cref="ControlPreferenceService"/>
/// turns that into "nothing saved".
/// </summary>
public sealed class EfControlPreferenceStore(IDbContextFactory<SnakeDbContext> factory) : IControlPreferenceStore
{
    private const int Attempts = 8;

    public ControlPreferencesDocument? Get(Guid accountId)
    {
        using var context = factory.CreateDbContext();
        return ControlPreferenceRules.Read(context.AccountPreferences.AsNoTracking().SingleOrDefault(row => row.AccountId == accountId)?.Document);
    }

    public ControlPreferencesDocument Save(Guid accountId, ControlPreferencesDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return SaveOnce(accountId, document);
            }
            catch (DbUpdateException) when (attempt < Attempts)
            {
                // Another save of this account went first: look again at what it left.
            }
        }
    }

    public IReadOnlyList<(Guid AccountId, string Steering)> Steerings()
    {
        using var context = factory.CreateDbContext();
        return context.AccountPreferences.AsNoTracking().Select(row => new { row.AccountId, row.Steering }).AsEnumerable().Select(row => (row.AccountId, row.Steering)).ToList();
    }

    private ControlPreferencesDocument SaveOnce(Guid accountId, ControlPreferencesDocument document)
    {
        using var context = factory.CreateDbContext();
        var row = context.AccountPreferences.SingleOrDefault(kept => kept.AccountId == accountId);
        if (row is not null && row.UpdatedAt > document.UpdatedAt) return ControlPreferenceRules.Read(row.Document) ?? document;
        var text = ControlPreferenceRules.Write(document);
        if (row is null)
            context.AccountPreferences.Add(new AccountPreferencesRow { AccountId = accountId, Document = text, Steering = document.Steering, UpdatedAt = document.UpdatedAt, Version = 1 });
        else
        {
            row.Document = text;
            row.Steering = document.Steering;
            row.UpdatedAt = document.UpdatedAt;
            row.Version++;
        }
        context.SaveChanges();
        return ControlPreferenceRules.Read(text) ?? document;
    }
}
