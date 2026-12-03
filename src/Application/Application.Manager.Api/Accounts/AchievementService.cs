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
           ?? _fixed.Select(AchievementEntry.From).ToList().AsReadOnly();

    /// <summary>
    /// Adds one life's numbers to the account and answers with the achievements that unlocked. A report id already applied succeeds with
    /// nothing unlocked. Fails with <see cref="StatsErrors.UnknownAccount"/>, or <see cref="StatsErrors.InvalidStats"/> when there is no report id
    /// or a known value is out of range (unknown keys are ignored). <paramref name="ruleCoins"/> and <paramref name="ruleXp"/> are what rule mechanics gave
    /// in the life (docs/RULE_MECHANICS.md): paid with the rest, once, held to their caps whatever they say.
    /// </summary>
    public AccountResult<UnlockedAchievements> Report(Guid accountId, Guid? reportId, IReadOnlyDictionary<string, long>? counters,
        IReadOnlyDictionary<string, long>? maxima, long ruleCoins = 0, long ruleXp = 0)
    {
        if (_accounts.Find(accountId) is not { } account)
            return AccountResult<UnlockedAchievements>.Failure(StatsErrors.UnknownAccount);
        if (reportId is not Guid id)
            return Refuse(accountId, Guid.Empty);
        var applied = _stats.Apply(accountId, id, counters, maxima, _time.GetUtcNow(), ReachedByStats(account));
        RetireWhenDone(account);
        if (applied.Status == StatsApplyStatus.Rejected) return Refuse(accountId, id);
        var isNew = applied.Status == StatsApplyStatus.Applied;
        IReadOnlyList<string> unlocked = isNew ? [.. applied.Unlocked, .. ClaimUniques(account)] : applied.Unlocked;
        var coins = isNew ? CoinsFor(account, counters, maxima, unlocked.Count, ruleCoins) : null;
        var xp = isNew ? XpFor(account, counters, unlocked.Count, ruleXp) : null;
        return Unlocked(accountId, unlocked, coins, xp);
    }

    /// <summary>What a report unlocks by itself for the account: everything but the unique ones, which <see cref="ClaimUniques"/> gives.</summary>
    private IReadOnlyList<AchievementDefinition> ReachedByStats(Account account)
        => (account.IsBot ? EarnedByBots() : Definitions).Where(definition => !definition.IsUnique).ToList();

    /// <summary>The most accounts looked at to find who has the record of a title nobody holds yet.</summary>
    private const int RecordsLookedAt = 200;

    private readonly object _uniques = new();

    /// <summary>
    /// Gives the account the unique achievements its stats now earn (docs/ACHIEVEMENTS.md, Unique), and answers with their ids. One
    /// that is not a title goes to the first account whose stat reaches the threshold, and stays there. A title goes to the account
    /// with the highest value of its stat: it is taken from its holder when that is beaten (a tie keeps it where it is). Only people
    /// hold them: a bot snake never does. Never fails the report, whose stats are saved by now. One at a time on this manager; two
    /// managers giving the same one in the same instant is not guarded against.
    /// </summary>
    private IReadOnlyList<string> ClaimUniques(Account account)
    {
        if (account.IsBot) return [];
        var uniques = Definitions.Where(definition => definition.IsUnique).ToList();
        if (uniques.Count == 0) return [];
        try
        {
            lock (_uniques)
            {
                var stats = _stats.Get(account.Id);
                return uniques.Where(definition => Claim(account.Id, stats, definition)).Select(definition => definition.Id).ToList();
            }
        }
        catch (Exception exception)
        {
            _logger?.LogError(exception, "Could not give account {AccountId} its unique achievements", account.Id);
            return [];
        }
    }

    private bool Claim(Guid accountId, AccountStats stats, AchievementDefinition definition)
    {
        var value = stats.ValueOf(definition.Stat);
        if (value < definition.Threshold || stats.Unlocked.ContainsKey(definition.Id)) return false;
        var holders = _stats.HoldersOf(definition.Id);
        if (!definition.Title) return holders.Count == 0 && _stats.Grant(accountId, definition, _time.GetUtcNow());
        if (holders.Count == 0 ? SomebodyHasMore(accountId, definition.Stat, value) : holders.Any(holder => _stats.Get(holder).ValueOf(definition.Stat) >= value))
            return false;
        foreach (var holder in holders) _stats.Revoke(holder, definition.Id);
        return _stats.Grant(accountId, definition, _time.GetUtcNow());
    }

    /// <summary>Whether another person has a higher value of the maximum: the title is theirs to take with their next life, not this account's.</summary>
    private bool SomebodyHasMore(Guid accountId, string maximum, long value)
        => _stats.Top(maximum, RecordsLookedAt)
            .TakeWhile(top => top.Value > value)
            .Any(top => top.AccountId != accountId && _accounts.Find(top.AccountId) is { IsBot: false });

    /// <summary>
    /// The coins of a life that was just counted. Never fails the report: the stats are saved by now, and a manager whose database has no
    /// wallets yet must go on counting them.
    /// </summary>
    private CoinsEarned? CoinsFor(Account account, IReadOnlyDictionary<string, long>? counters, IReadOnlyDictionary<string, long>? maxima, int unlocked, long ruleCoins)
    {
        if (_cosmetics is null) return null;
        try
        {
            return _cosmetics.Earn(account, counters, maxima, unlocked, ruleCoins);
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
    private XpEarned? XpFor(Account account, IReadOnlyDictionary<string, long>? counters, int unlocked, long ruleXp)
    {
        if (_progression is null) return null;
        try
        {
            return _progression.Earn(account.Id, counters, unlocked, ruleXp);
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
    /// <remarks>
    /// Nor one of the <see cref="HighestTierOfBots"/> tier upward: a bot plays far more lives than a person, so the hard ones would end
    /// up mostly on bots, and the tiers that are meant to be rare would stop being. With the easier ones a bot still reads as a player.
    /// </remarks>
    private IReadOnlyList<AchievementDefinition> EarnedByBots()
        => Definitions
            .Where(definition => !definition.Conditions.Any(condition => NotEarnedByBots.Contains(condition.Stat)) && AchievementTiers.Rank(definition.Tier) <= AchievementTiers.Rank(HighestTierOfBots))
            .ToList();

    /// <summary>The hardest tier a bot snake unlocks.</summary>
    public const string HighestTierOfBots = AchievementTiers.Rare;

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
