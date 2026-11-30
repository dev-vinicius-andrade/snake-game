using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>
/// How much experience playing gives and what level it makes (docs/PROGRESSION.md). Everything is whole numbers of what a game server
/// reports of a life, so what an account had before experience existed can be worked out from its stats by the same rule.
/// </summary>
public static class XpRules
{
    /// <summary>The most one life gives, whatever happened in it.</summary>
    public const int MaxPerLife = 400;

    /// <summary>Foods eaten for one experience.</summary>
    public const int FoodsPerXp = 2;
    public const int PerKill = 15;
    public const int PerFeat = 30;

    /// <summary>Seconds played for one experience: 5 a minute.</summary>
    public const int SecondsPerXp = 12;
    public const int PerAchievement = 100;

    /// <summary>For the first life reported in a UTC day.</summary>
    public const int Daily = 100;

    /// <summary>The highest level. Experience is still counted beyond what it takes.</summary>
    public const int MaxLevel = 30;

    /// <summary>Going from a level to the next takes this much times the level.</summary>
    public const int XpPerLevelStep = 100;

    /// <summary>The counters that are feats of an event: the same as for coins.</summary>
    public static IReadOnlyList<string> Feats => CoinRules.Feats;

    /// <summary>The experience of one life, from what a game server reported of it.</summary>
    public static int ForLife(IReadOnlyDictionary<string, long>? counters)
    {
        long Of(string key) => Math.Max(0, counters?.GetValueOrDefault(key) ?? 0);
        var xp = Of(StatKeys.Foods) / FoodsPerXp + Of(StatKeys.Kills) * PerKill + Feats.Sum(Of) * PerFeat + Of(StatKeys.PlaySeconds) / SecondsPerXp;
        return (int)Math.Min(MaxPerLife, xp);
    }

    /// <summary>The experience an account has at the moment it reaches a level: 0 for the first, then 100, 300, 600...</summary>
    public static long XpToReach(int level)
    {
        var reached = Math.Clamp(level, 1, MaxLevel);
        return (long)XpPerLevelStep * reached * (reached - 1) / 2;
    }

    /// <summary>The level of an account with this much experience, 1 to <see cref="MaxLevel"/>.</summary>
    public static int LevelOf(long xp)
    {
        var level = 1;
        while (level < MaxLevel && xp >= XpToReach(level + 1)) level++;
        return level;
    }

    /// <summary>Where an account with this much experience stands.</summary>
    public static Standing StandingOf(long xp)
    {
        var total = Math.Max(0, xp);
        var level = LevelOf(total);
        var from = XpToReach(level);
        return level >= MaxLevel ? new Standing(total, level, 0, 0) : new Standing(total, level, total - from, XpToReach(level + 1) - from);
    }
}

/// <summary>
/// Where an account stands: its experience, its level, how far it is into the level and how much the level takes. At the highest level
/// <see cref="IntoLevel"/> and <see cref="ForNext"/> are both 0: there is no next.
/// </summary>
public sealed record Standing(long Xp, int Level, long IntoLevel, long ForNext);

/// <summary>What is kept of the progress of an account: its experience and the day it last got the daily experience.</summary>
public sealed record Progress(long Xp, DateOnly? LastDailyOn = null)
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
}

/// <summary>The experience a report gave, where the account now stands, and whether the report took it to a new level.</summary>
public sealed record XpEarned(long Earned, Standing Standing, bool LeveledUp);

/// <summary>
/// Experience and levels of accounts (docs/PROGRESSION.md). People and bot snakes earn by the same rule, time played included: the stats
/// of every account are public, so a level that did not follow from them would tell the two apart.
/// </summary>
public sealed class ProgressionService
{
    private readonly IProgressStore _progress;
    private readonly TimeProvider _time;

    public ProgressionService(IProgressStore progress, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(time);
        _progress = progress;
        _time = time;
    }

    /// <summary>Where the account stands.</summary>
    public Standing StandingOf(Guid accountId) => XpRules.StandingOf(_progress.Get(accountId).Xp);

    /// <summary>The level of each of the accounts; one that never earned experience is at the first.</summary>
    public IReadOnlyDictionary<Guid, int> LevelsOf(IReadOnlyCollection<Guid> accountIds)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        var xp = _progress.XpOf(accountIds);
        return accountIds.Distinct().ToDictionary(id => id, id => XpRules.LevelOf(xp.GetValueOrDefault(id)));
    }

    /// <summary>
    /// Gives the account the experience of a life that was just counted: that of the life, of the achievements it unlocked, and of the
    /// first life of the day. Call it once per report applied.
    /// </summary>
    public XpEarned Earn(Guid accountId, IReadOnlyDictionary<string, long>? counters, int unlocked)
    {
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var played = XpRules.ForLife(counters) + Math.Max(0, unlocked) * XpRules.PerAchievement;
        long earned = 0;
        var before = 1;
        var progress = _progress.Change(accountId, kept =>
        {
            earned = played + (kept.LastDailyOn == today ? 0 : XpRules.Daily);
            before = XpRules.LevelOf(kept.Xp);
            return new Progress(kept.Xp + earned, today);
        });
        var standing = XpRules.StandingOf(progress.Xp);
        return new XpEarned(earned, standing, standing.Level > before);
    }
}
