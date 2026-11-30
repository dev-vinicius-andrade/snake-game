using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>
/// Stats and achievements of signed-in players (docs/ACHIEVEMENTS.md): adds up what a game server saw in one life and unlocks what that reaches,
/// and shows a player its profile. Expected failures are results with a <see cref="StatsErrors"/> code, never exceptions. Only the store throws
/// (when it cannot save).
/// </summary>
public sealed class AchievementService
{
    private readonly IAccountStore _accounts;
    private readonly IStatsStore _stats;
    private readonly TimeProvider _time;
    private readonly ILogger<AchievementService>? _logger;
    private readonly IReadOnlyList<AchievementDefinition> _fixed;
    private readonly IAchievementCatalog? _catalog;
    private readonly BotCareer? _career;
    private readonly CosmeticsService? _cosmetics;
    private readonly ProgressionService? _progression;

    /// <param name="definitions">The achievements that can be unlocked, when they are fixed; <see cref="Achievements.Defaults"/> when null.</param>
    /// <param name="catalog">Where the achievements are kept. When given, it decides what can be unlocked, and a change to it is seen at once.</param>
    /// <param name="career">When a bot snake stops playing; left out, none ever does.</param>
    /// <param name="cosmetics">Gives the coins of a life (docs/COSMETICS.md); left out, playing gives none.</param>
    /// <param name="progression">Gives the experience of a life (docs/PROGRESSION.md); left out, playing gives none.</param>
    public AchievementService(IAccountStore accounts, IStatsStore stats, TimeProvider time, IReadOnlyList<AchievementDefinition>? definitions = null,
        ILogger<AchievementService>? logger = null, IAchievementCatalog? catalog = null, BotCareer? career = null,
        CosmeticsService? cosmetics = null, ProgressionService? progression = null)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(time);
        _accounts = accounts;
        _stats = stats;
        _time = time;
        _logger = logger;
        _fixed = definitions ?? Achievements.Defaults;
        _catalog = catalog;
        _career = career;
        _cosmetics = cosmetics;
        _progression = progression;
    }

    /// <summary>The achievements that can be unlocked now: the ones the catalog has switched on, or the fixed list.</summary>
    public IReadOnlyList<AchievementDefinition> Definitions => _catalog?.Definitions() ?? _fixed;

    /// <summary>The same with the texts and the icon for the site: what the public list shows.</summary>
    public IReadOnlyList<AchievementEntry> Entries()
        => _catalog?.All().Where(entry => entry.Enabled).ToList().AsReadOnly()
           ?? _fixed.Select(definition => new AchievementEntry(definition.Id, definition.Icon, definition.Stat, definition.Threshold)).ToList().AsReadOnly();

    /// <summary>
    /// Adds one life's numbers to the account and answers with the achievements that unlocked. A report id already applied succeeds with
    /// nothing unlocked. Fails with <see cref="StatsErrors.UnknownAccount"/>, or <see cref="StatsErrors.InvalidStats"/> when there is no report id
    /// or a known value is out of range (unknown keys are ignored).
    /// </summary>
    public AccountResult<UnlockedAchievements> Report(Guid accountId, Guid? reportId, IReadOnlyDictionary<string, long>? counters,
        IReadOnlyDictionary<string, long>? maxima)
    {
        if (_accounts.Find(accountId) is not { } account)
            return AccountResult<UnlockedAchievements>.Failure(StatsErrors.UnknownAccount);
        if (reportId is not Guid id)
            return Refuse(accountId, Guid.Empty);
        var applied = _stats.Apply(accountId, id, counters, maxima, _time.GetUtcNow(), account.IsBot ? EarnedByBots() : Definitions);
        RetireWhenDone(account);
        if (applied.Status == StatsApplyStatus.Rejected) return Refuse(accountId, id);
        var isNew = applied.Status == StatsApplyStatus.Applied;
        var coins = isNew ? CoinsFor(account, counters, maxima, applied.Unlocked.Count) : null;
        var xp = isNew ? XpFor(account, counters, applied.Unlocked.Count) : null;
        return Unlocked(accountId, applied.Unlocked, coins, xp);
    }

    /// <summary>
    /// The coins of a life that was just counted. Never fails the report: the stats are saved by now, and a manager whose database has no
    /// wallets yet must go on counting them.
    /// </summary>
    private CoinsEarned? CoinsFor(Account account, IReadOnlyDictionary<string, long>? counters, IReadOnlyDictionary<string, long>? maxima, int unlocked)
    {
        if (_cosmetics is null) return null;
        try
        {
            return _cosmetics.Earn(account, counters, maxima, unlocked);
        }
        catch (Exception exception)
        {
            _logger?.LogError(exception, "Could not give account {AccountId} the coins of a life", account.Id);
            return null;
        }
    }

    /// <summary>
    /// The experience of a life that was just counted. Like the coins, it never fails the report: a manager whose database has no
    /// progress table yet must go on counting stats.
    /// </summary>
    private XpEarned? XpFor(Account account, IReadOnlyDictionary<string, long>? counters, int unlocked)
    {
        if (_progression is null) return null;
        try
        {
            return _progression.Earn(account.Id, counters, unlocked);
        }
        catch (Exception exception)
        {
            _logger?.LogError(exception, "Could not give account {AccountId} the experience of a life", account.Id);
            return null;
        }
    }

    /// <summary>
    /// A bot that did enough stops playing (<see cref="BotCareer"/>): its account is marked, and the game servers give its place to a new
    /// bot under a new name. What it earned stays, as with a player that quit.
    /// </summary>
    private void RetireWhenDone(Account account)
    {
        if (_career is null || !account.IsBot || account.BotRetiredAt is not null) return;
        if (!_career.IsOver(account.Id, _stats.Get(account.Id))) return;
        _accounts.Update(account with { BotRetiredAt = _time.GetUtcNow() });
        _logger?.LogInformation("Bot account {AccountId} ended its career", account.Id);
    }

    /// <summary>The stats a bot snake earns nothing for: the time played. A bot is in a room whenever a person is, so the hours come to it for nothing.</summary>
    public static IReadOnlyList<string> NotEarnedByBots { get; } = [StatKeys.PlaySeconds];

    /// <summary>
    /// A bot plays for hours without wanting to, so an achievement for time played (and the badge it gives) would be unfair next to a
    /// person who earned it: a bot never unlocks one. Its time is still counted like anyone's, so its stats read as a player's.
    /// </summary>
    private IReadOnlyList<AchievementDefinition> EarnedByBots()
        => Definitions.Where(definition => !NotEarnedByBots.Contains(definition.Stat)).ToList();

    /// <summary>The profile of the account, or null when there is no such account.</summary>
    public AccountProfile? Profile(Guid accountId)
    {
        var account = _accounts.Find(accountId);
        if (account is null)
            return null;
        var stats = _stats.Get(accountId);
        return new AccountProfile(account, EveryStat(stats), UnlockedInOrder(stats));
    }

    private AccountResult<UnlockedAchievements> Refuse(Guid accountId, Guid reportId)
    {
        _logger?.LogWarning("Stats report {ReportId} for account {AccountId} refused: no id or a value out of range", reportId, accountId);
        return AccountResult<UnlockedAchievements>.Failure(StatsErrors.InvalidStats);
    }

    private AccountResult<UnlockedAchievements> Unlocked(Guid accountId, IReadOnlyList<string> unlocked, CoinsEarned? coins, XpEarned? xp)
    {
        if (unlocked.Count > 0)
            _logger?.LogInformation("Account {AccountId} unlocked {Achievements}", accountId, unlocked);
        return AccountResult<UnlockedAchievements>.Success(new UnlockedAchievements(unlocked, coins, xp));
    }

    private static IReadOnlyDictionary<string, long> EveryStat(AccountStats stats)
        => StatKeys.Counters.Concat(StatKeys.Maxima).ToDictionary(key => key, stats.ValueOf, StringComparer.Ordinal).AsReadOnly();

    private IReadOnlyList<UnlockedAchievement> UnlockedInOrder(AccountStats stats)
    {
        var order = Definitions
            .Select((definition, index) => KeyValuePair.Create(definition.Id, index))
            .DistinctBy(entry => entry.Key, StringComparer.Ordinal)
            .ToDictionary(StringComparer.Ordinal);
        return stats.Unlocked
            .OrderBy(unlock => unlock.Value)
            .ThenBy(unlock => order.GetValueOrDefault(unlock.Key, int.MaxValue))
            .ThenBy(unlock => unlock.Key, StringComparer.Ordinal)
            .Select(unlock => new UnlockedAchievement(unlock.Key, unlock.Value))
            .ToList()
            .AsReadOnly();
    }
}
