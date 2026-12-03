using System.Globalization;
using Application.Manager.Api.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// Puts the cosmetics of the code in the <c>cosmetics</c> table that are not there yet. Nothing already in the table is touched: from then
/// on the table is the source, and an administrator may have changed it (docs/COSMETICS.md). Safe to run any number of times.
/// </summary>
public static class CosmeticCatalogSeed
{
    public static void Sync(IDbContextFactory<SnakeDbContext> factory, IReadOnlyList<CosmeticItem> items)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(items);
        using var context = factory.CreateDbContext();
        var known = context.Cosmetics.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        var next = context.Cosmetics.Any() ? context.Cosmetics.Max(row => row.SortOrder) + 1 : 0;
        foreach (var item in items.Where(item => !known.Contains(item.Id)))
            context.Cosmetics.Add(new CosmeticRow
            {
                Id = item.Id, Kind = item.Kind, Price = item.Price, Colors = string.Join(',', item.Colors), Step = item.Step, Enabled = item.Enabled, SortOrder = next++,
                Style = item.Style, UnlockedBy = item.UnlockedBy, AvailableUntil = item.AvailableUntil, IsUnique = item.Unique,
            });
        if (!context.ChangeTracker.HasChanges()) return;
        try
        {
            context.SaveChanges();
        }
        catch (DbUpdateException)
        {
            // Another instance added the same rows first: they are there now, which is all this needs.
        }
    }
}

/// <summary>
/// The cosmetics of the game in the database (<c>cosmetics</c> and <c>cosmetic_texts</c>), changeable from the admin page. What was read is
/// kept for <see cref="RefreshEvery"/>; a change made here is seen at once, one made on another manager when the time is up.
/// </summary>
public sealed class EfCosmeticCatalog(IDbContextFactory<SnakeDbContext> factory, TimeProvider time) : ICosmeticCatalog
{
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(5);

    private readonly object _lock = new();
    private IReadOnlyList<CosmeticItem>? _cached;
    private DateTimeOffset _readAt;

    public bool IsWritable => true;

    public IReadOnlyList<CosmeticItem> All()
    {
        lock (_lock)
        {
            if (_cached is null || time.GetUtcNow() - _readAt >= RefreshEvery)
                Read();
            return _cached!;
        }
    }

    /// <summary>The kind of a cosmetic that exists stays what it is: somebody may wear it as that kind.</summary>
    public CosmeticChange Save(CosmeticItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_lock)
        {
            using var context = factory.CreateDbContext();
            using var transaction = context.Database.BeginTransaction();
            var row = context.Cosmetics.SingleOrDefault(existing => existing.Id == item.Id);
            if (row is null)
            {
                var next = context.Cosmetics.Any() ? context.Cosmetics.Max(existing => existing.SortOrder) + 1 : 0;
                row = new CosmeticRow { Id = item.Id, Kind = item.Kind, SortOrder = next };
                context.Cosmetics.Add(row);
            }
            row.Price = item.Price;
            row.Colors = string.Join(',', item.Colors);
            row.Step = item.Step;
            row.Enabled = item.Enabled;
            row.Style = item.Style;
            row.UnlockedBy = item.UnlockedBy;
            row.AvailableUntil = item.AvailableUntil;
            row.IsUnique = item.Unique;
            context.SaveChanges();
            context.CosmeticTexts.Where(text => text.CosmeticId == item.Id).ExecuteDelete();
            foreach (var (locale, name) in item.Names ?? new Dictionary<string, string>())
                context.CosmeticTexts.Add(new CosmeticTextRow { CosmeticId = item.Id, Locale = locale, Name = name.Trim() });
            context.SaveChanges();
            transaction.Commit();
            _cached = null;
            return CosmeticChange.Saved;
        }
    }

    public CosmeticChange Delete(string id)
    {
        lock (_lock)
        {
            using var context = factory.CreateDbContext();
            if (!context.Cosmetics.Any(row => row.Id == id)) return CosmeticChange.NotFound;
            if (context.OwnedCosmetics.Any(row => row.CosmeticId == id) || context.EquippedCosmetics.Any(row => row.CosmeticId == id)) return CosmeticChange.InUse;
            context.CosmeticClaims.Where(row => row.CosmeticId == id).ExecuteDelete();
            context.CosmeticTexts.Where(row => row.CosmeticId == id).ExecuteDelete();
            context.Cosmetics.Where(row => row.Id == id).ExecuteDelete();
            _cached = null;
            return CosmeticChange.Deleted;
        }
    }

    private void Read()
    {
        using var context = factory.CreateDbContext();
        var texts = context.CosmeticTexts.AsNoTracking().ToLookup(row => row.CosmeticId);
        _cached = context.Cosmetics.AsNoTracking().OrderBy(row => row.SortOrder).ToList()
            .Select(row => new CosmeticItem(row.Id, row.Kind, row.Price, row.Colors.Split(',', StringSplitOptions.RemoveEmptyEntries), row.Step, row.Enabled,
                texts[row.Id].ToDictionary(text => text.Locale, text => text.Name), row.Style, row.UnlockedBy, row.AvailableUntil, row.IsUnique))
            .ToList()
            .AsReadOnly();
        _readAt = time.GetUtcNow();
    }
}

/// <summary>
/// Wallets in the database. A change is one transaction, and <see cref="WalletRow.Version"/> is a concurrency token: when two changes of
/// one wallet run at once, the one that loses starts again from what the winner saved, so no coin is counted twice or lost.
/// </summary>
public sealed class EfWalletStore(IDbContextFactory<SnakeDbContext> factory) : IWalletStore
{
    private const int Attempts = 8;
    private const string DayFormat = "yyyy-MM-dd";

    public Wallet Get(Guid accountId)
    {
        using var context = factory.CreateDbContext();
        return Load(context, accountId).Wallet;
    }

    public bool IsOwned(string cosmeticId)
    {
        using var context = factory.CreateDbContext();
        return context.OwnedCosmetics.Any(row => row.CosmeticId == cosmeticId);
    }

    /// <summary>The claim is a row whose key is the cosmetic: of two accounts that add it at once, the database lets one.</summary>
    public bool Claim(string cosmeticId, Guid accountId)
    {
        using var context = factory.CreateDbContext();
        if (context.CosmeticClaims.SingleOrDefault(row => row.CosmeticId == cosmeticId) is { } held) return held.AccountId == accountId;
        context.CosmeticClaims.Add(new CosmeticClaimRow { CosmeticId = cosmeticId, AccountId = accountId, ClaimedAt = DateTimeOffset.UtcNow });
        try
        {
            context.SaveChanges();
            return true;
        }
        catch (DbUpdateException)
        {
            // Another account added it first.
            using var again = factory.CreateDbContext();
            return again.CosmeticClaims.Any(row => row.CosmeticId == cosmeticId && row.AccountId == accountId);
        }
    }

    public void Release(string cosmeticId, Guid accountId)
    {
        using var context = factory.CreateDbContext();
        context.CosmeticClaims.Where(row => row.CosmeticId == cosmeticId && row.AccountId == accountId).ExecuteDelete();
    }

    public bool IsClaimed(string cosmeticId)
    {
        using var context = factory.CreateDbContext();
        return context.CosmeticClaims.Any(row => row.CosmeticId == cosmeticId);
    }

    public Wallet Change(Guid accountId, Func<Wallet, Wallet?> change)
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
                // Another change of this wallet was saved first: look again at what it left.
            }
        }
    }

    private Wallet ChangeOnce(Guid accountId, Func<Wallet, Wallet?> change)
    {
        using var context = factory.CreateDbContext();
        var loaded = Load(context, accountId);
        if (change(loaded.Wallet) is not { } wanted) return loaded.Wallet;
        if (loaded.Head is null)
            context.Wallets.Add(new WalletRow
            {
                AccountId = accountId, Coins = wanted.Coins, LastDailyOn = Day(wanted.LastDailyOn), RuleCoinsOn = Day(wanted.RuleCoinsOn),
                RuleCoinsToday = wanted.RuleCoinsToday, Version = 1,
            });
        else
        {
            loaded.Head.Coins = wanted.Coins;
            loaded.Head.LastDailyOn = Day(wanted.LastDailyOn);
            loaded.Head.RuleCoinsOn = Day(wanted.RuleCoinsOn);
            loaded.Head.RuleCoinsToday = wanted.RuleCoinsToday;
            loaded.Head.Version++;
        }
        var now = DateTimeOffset.UtcNow;
        foreach (var id in wanted.Owned.Where(id => !loaded.Wallet.Owned.Contains(id)))
            context.OwnedCosmetics.Add(new OwnedCosmeticRow { AccountId = accountId, CosmeticId = id, BoughtAt = now });
        foreach (var row in loaded.Equipped)
        {
            if (!wanted.Equipped.TryGetValue(row.Kind, out var id)) context.EquippedCosmetics.Remove(row);
            else if (row.CosmeticId != id) row.CosmeticId = id;
        }
        foreach (var (kind, id) in wanted.Equipped.Where(pair => loaded.Equipped.All(row => row.Kind != pair.Key)))
            context.EquippedCosmetics.Add(new EquippedCosmeticRow { AccountId = accountId, Kind = kind, CosmeticId = id });
        context.SaveChanges();
        return wanted;
    }

    private static Loaded Load(SnakeDbContext context, Guid accountId)
    {
        var head = context.Wallets.SingleOrDefault(row => row.AccountId == accountId);
        var owned = context.OwnedCosmetics.Where(row => row.AccountId == accountId).Select(row => row.CosmeticId).ToHashSet(StringComparer.Ordinal);
        var equipped = context.EquippedCosmetics.Where(row => row.AccountId == accountId).ToList();
        var wallet = new Wallet(head?.Coins ?? 0, owned, equipped.ToDictionary(row => row.Kind, row => row.CosmeticId, StringComparer.Ordinal),
            ParseDay(head?.LastDailyOn), ParseDay(head?.RuleCoinsOn), head?.RuleCoinsToday ?? 0);
        return new Loaded(wallet, head, equipped);
    }

    public RulePaidCount RuleCoinsPaidOn(DateOnly day, long cap)
    {
        var on = Day(day);
        using var context = factory.CreateDbContext();
        var paid = context.Wallets.AsNoTracking().Where(row => row.RuleCoinsOn == on && row.RuleCoinsToday > 0).Select(row => row.RuleCoinsToday).ToList();
        return new RulePaidCount(paid.Count, paid.Sum(), paid.Count(today => today >= cap));
    }

    private static DateOnly? ParseDay(string? text)
        => DateOnly.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static string? Day(DateOnly? day) => day?.ToString(DayFormat, CultureInfo.InvariantCulture);

    private sealed record Loaded(Wallet Wallet, WalletRow? Head, List<EquippedCosmeticRow> Equipped);
}
