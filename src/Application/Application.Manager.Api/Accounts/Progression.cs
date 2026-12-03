using Domain.Game.Accounts;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>
/// How much experience playing gives and what level it makes (docs/PROGRESSION.md), by the numbers of <see cref="ProgressionOptions"/> (the settings group
/// <c>progression</c> of the gameplay config; the defaults when none is given). Everything is whole numbers of what a game server reports of a life, so what
/// an account had before experience existed can be worked out from its stats by the same rule.
/// </summary>
public static class XpRules
{
    /// <summary>The counters that are feats of an event: the same as for coins.</summary>
    public static IReadOnlyList<string> Feats => CoinRules.Feats;

    private static readonly ProgressionOptions Defaults = new();

    /// <summary>The experience of one life, from what a game server reported of it.</summary>
    public static int ForLife(IReadOnlyDictionary<string, long>? counters, ProgressionOptions? rules = null)
    {
        rules ??= Defaults;
        long Of(string key) => Math.Max(0, counters?.GetValueOrDefault(key) ?? 0);
        var xp = Of(StatKeys.Foods) / Math.Max(1, rules.FoodsPerXp) + Of(StatKeys.Kills) * rules.PerKill + Feats.Sum(Of) * rules.PerFeat
                 + Of(StatKeys.PlaySeconds) / Math.Max(1, rules.SecondsPerXp);
        return (int)Math.Min(rules.MaxPerLife, xp);
    }

    /// <summary>The experience an account has at the moment it reaches a level: 0 for the first, then 100, 300, 600... with the defaults.</summary>
    public static long XpToReach(int level, ProgressionOptions? rules = null) => (rules ?? Defaults).XpToReach(level);

    /// <summary>The level of an account with this much experience, 1 to the highest.</summary>
    public static int LevelOf(long xp, ProgressionOptions? rules = null)
    {
        rules ??= Defaults;
        var level = 1;
        while (level < rules.MaxLevel && xp >= rules.XpToReach(level + 1)) level++;
        return level;
    }

    /// <summary>Where an account with this much experience stands.</summary>
    public static Standing StandingOf(long xp, ProgressionOptions? rules = null)
    {
        rules ??= Defaults;
        var total = Math.Max(0, xp);
        var level = LevelOf(total, rules);
        var from = rules.XpToReach(level);
        return level >= rules.MaxLevel ? new Standing(total, level, 0, 0) : new Standing(total, level, total - from, rules.XpToReach(level + 1) - from);
    }
}

/// <summary>
/// Where an account stands: its experience, its level, how far it is into the level and how much the level takes. At the highest level
/// <see cref="IntoLevel"/> and <see cref="ForNext"/> are both 0: there is no next.
/// </summary>
public sealed record Standing(long Xp, int Level, long IntoLevel, long ForNext);

/// <summary>
/// What is kept of the progress of an account: its experience, the day it last got the daily experience, and the experience rule mechanics gave it on the
/// UTC day <see cref="RuleXpOn"/> (<see cref="RulePayouts"/>).
/// </summary>
public sealed record Progress(long Xp, DateOnly? LastDailyOn = null, DateOnly? RuleXpOn = null, long RuleXpToday = 0)
{
    public static Progress None { get; } = new(0);
}

/// <summary>Where the progress of accounts is kept: the database, or memory when there is none.</summary>
public interface IProgressStore
{
    /// <summary>The progress of the account; <see cref="Progress.None"/> when it never earned any.</summary>
    Progress Get(Guid accountId);

    /// <summary>The experience of each of the accounts that has any. An account that is not in the answer has none.</summary>
    IReadOnlyDictionary<Guid, long> XpOf(IReadOnlyCollection<Guid> accountIds);

    /// <summary>
    /// Changes the progress in one atomic step: <paramref name="change"/> is given what is kept and answers what to keep, or null to leave
    /// it as it is. It may be asked more than once (when two changes of one account meet), so it must only read what it is given. Answers
    /// the progress as it now is. Throws when it cannot be saved, and then nothing changed.
    /// </summary>
    Progress Change(Guid accountId, Func<Progress, Progress?> change);

    /// <summary>What rule mechanics paid on the UTC day, over every account; <paramref name="cap"/> is the cap of a day, for those that reached it.</summary>
    RulePaidCount RuleXpPaidOn(DateOnly day, long cap);
}

/// <summary>Progress in memory, gone at restart: what a manager without a database has.</summary>
public sealed class MemoryProgressStore : IProgressStore
{
    private readonly Dictionary<Guid, Progress> _progress = [];
    private readonly object _lock = new();

    public Progress Get(Guid accountId)
    {
        lock (_lock) return _progress.GetValueOrDefault(accountId, Progress.None);
    }

    public IReadOnlyDictionary<Guid, long> XpOf(IReadOnlyCollection<Guid> accountIds)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        lock (_lock)
            return accountIds.Distinct().Where(_progress.ContainsKey).ToDictionary(id => id, id => _progress[id].Xp);
    }

    public Progress Change(Guid accountId, Func<Progress, Progress?> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            var kept = _progress.GetValueOrDefault(accountId, Progress.None);
            return _progress[accountId] = change(kept) ?? kept;
        }
    }

    public RulePaidCount RuleXpPaidOn(DateOnly day, long cap)
    {
        lock (_lock)
        {
            var paid = _progress.Values.Where(progress => progress.RuleXpOn == day && progress.RuleXpToday > 0).Select(progress => progress.RuleXpToday).ToList();
            return new RulePaidCount(paid.Count, paid.Sum(), paid.Count(today => today >= cap));
        }
    }
}

/// <summary>
/// The experience a report gave, where the account now stands, whether the report took it to a new level, and the part of what it gave that rule mechanics
/// gave (<see cref="RulePayouts"/>).
/// </summary>
public sealed record XpEarned(long Earned, Standing Standing, bool LeveledUp, long Rules = 0);

/// <summary>
/// Experience and levels of accounts (docs/PROGRESSION.md). People and bot snakes earn by the same rule, time played included: the stats
/// of every account are public, so a level that did not follow from them would tell the two apart.
/// </summary>
public sealed class ProgressionService
{
    private readonly IProgressStore _progress;
    private readonly TimeProvider _time;
    private readonly AccountSettings _settings;

    /// <param name="settings">Where the numbers of experience and levels are read, at each call; the defaults when left out.</param>
    public ProgressionService(IProgressStore progress, TimeProvider time, AccountSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(time);
        _progress = progress;
        _time = time;
        _settings = settings ?? AccountSettings.Defaults;
    }

    /// <summary>The numbers of experience and levels in force now.</summary>
    public ProgressionOptions Rules => _settings.Progression;

    /// <summary>Where the account stands.</summary>
    public Standing StandingOf(Guid accountId) => XpRules.StandingOf(_progress.Get(accountId).Xp, Rules);

    /// <summary>The level of each of the accounts; one that never earned experience is at the first.</summary>
    public IReadOnlyDictionary<Guid, int> LevelsOf(IReadOnlyCollection<Guid> accountIds)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        var xp = _progress.XpOf(accountIds);
        var rules = Rules;
        return accountIds.Distinct().ToDictionary(id => id, id => XpRules.LevelOf(xp.GetValueOrDefault(id), rules));
    }

    /// <summary>
    /// Gives the account the experience of a life that was just counted: that of the life, of the achievements it unlocked, of the first life of the day,
    /// and what rule mechanics gave in it (<paramref name="ruleXp"/>, held to their caps by <see cref="RulePayouts"/>). Call it once per report applied.
    /// </summary>
    public XpEarned Earn(Guid accountId, IReadOnlyDictionary<string, long>? counters, int unlocked, long ruleXp = 0)
    {
        var today = Today;
        var rules = Rules;
        var played = XpRules.ForLife(counters, rules) + (long)Math.Max(0, unlocked) * rules.PerAchievement;
        long earned = 0;
        long ofRules = 0;
        var before = 1;
        var progress = _progress.Change(accountId, kept =>
        {
            var payout = RulePayouts.Pay(ruleXp, RuleMechanicLimits.MaxXpPerLife, RuleMechanicLimits.MaxXpPerAccountDay, kept.RuleXpOn, kept.RuleXpToday, today);
            ofRules = payout.Paid;
            earned = played + ofRules + (kept.LastDailyOn == today ? 0 : rules.Daily);
            before = XpRules.LevelOf(kept.Xp, rules);
            var changed = kept with { Xp = kept.Xp + earned, LastDailyOn = today };
            return ofRules > 0 ? changed with { RuleXpOn = payout.Day, RuleXpToday = payout.PaidThatDay } : changed;
        });
        var standing = XpRules.StandingOf(progress.Xp, rules);
        return new XpEarned(earned, standing, standing.Level > before, ofRules);
    }

    /// <summary>What rule mechanics paid in experience today (UTC), over every account (docs/RULE_MECHANICS.md).</summary>
    public RulePaidCount RuleXpPaidToday() => _progress.RuleXpPaidOn(Today, RuleMechanicLimits.MaxXpPerAccountDay);

    private DateOnly Today => DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
}
