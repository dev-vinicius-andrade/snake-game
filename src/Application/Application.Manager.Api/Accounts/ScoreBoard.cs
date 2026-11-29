using System.Globalization;
using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>The best score under one key in one period of a score board. See <see cref="ScoreBoard"/> for periods and keys.</summary>
public sealed record ScoreEntry(string Period, string Key, string Name, long Score, DateTimeOffset ReachedAt);

/// <summary>
/// The score boards of the lobby (docs/ACHIEVEMENTS.md): one of all time and one per day (UTC). A board keeps the best score of each key,
/// and only the highest <see cref="Kept"/>. An account is one key whatever its name; a snake without an account (a guest, or a bot that
/// has none) is known by its name, case not mattering.
/// </summary>
public static class ScoreBoard
{
    public const string AllTime = "all";

    /// <summary>How many places a board keeps; the lobby shows the first ten.</summary>
    public const int Kept = 100;

    /// <summary>The longest name a snake without an account is listed under.</summary>
    public const int MaxNameLength = 32;

    private const string AccountPrefix = "a:";
    private const string NamePrefix = "n:";

    public static string DayOf(DateTimeOffset moment) => moment.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string KeyOfAccount(Guid accountId) => AccountPrefix + accountId.ToString("N");

    public static string KeyOfName(string name) => NamePrefix + name.Trim().ToLowerInvariant();

    public static bool IsOfAccount(ScoreEntry entry) => entry.Key.StartsWith(AccountPrefix, StringComparison.Ordinal);

    /// <summary>The account of the entry; null for a snake that played without one.</summary>
    public static Guid? AccountOf(ScoreEntry entry)
        => IsOfAccount(entry) && Guid.TryParseExact(entry.Key.AsSpan(AccountPrefix.Length), "N", out var id) ? id : null;

    /// <summary>The name as it is listed, or null for one that cannot be: empty, or longer than <see cref="MaxNameLength"/>.</summary>
    public static string? Clean(string? name)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxNameLength ? null : trimmed;
    }

    /// <summary>
    /// The boards with the reported scores in: per period and key the highest score stays (the first to reach it, when equal), each board
    /// is cut to its best <see cref="Kept"/>, and every period that is not one of <paramref name="livePeriods"/> is dropped.
    /// </summary>
    public static IReadOnlyList<ScoreEntry> With(IEnumerable<ScoreEntry> current, IEnumerable<ScoreEntry> reported, IReadOnlyCollection<string> livePeriods)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(reported);
        ArgumentNullException.ThrowIfNull(livePeriods);
        var best = new Dictionary<(string, string), ScoreEntry>();
        foreach (var entry in current.Concat(reported).Where(entry => entry.Score > 0 && livePeriods.Contains(entry.Period)))
            if (!best.TryGetValue((entry.Period, entry.Key), out var had) || entry.Score > had.Score)
                best[(entry.Period, entry.Key)] = entry;
        return best.Values.GroupBy(entry => entry.Period, StringComparer.Ordinal).SelectMany(board => InOrder(board).Take(Kept)).ToList().AsReadOnly();
    }

    /// <summary>Highest first; the same score in the order it was reached.</summary>
    public static IEnumerable<ScoreEntry> InOrder(IEnumerable<ScoreEntry> board)
        => board.OrderByDescending(entry => entry.Score).ThenBy(entry => entry.ReachedAt).ThenBy(entry => entry.Key, StringComparer.Ordinal);
}

/// <summary>Where the score boards are kept: memory without a database (gone at restart), else the table <c>scores</c>.</summary>
public interface IScoreBoardStore
{
    /// <summary>Puts the reported scores in (<see cref="ScoreBoard.With"/>) and drops the periods that are not live any more.</summary>
    void Apply(IReadOnlyCollection<ScoreEntry> reported, IReadOnlyCollection<string> livePeriods);

    /// <summary>The best of a period, highest first, at most <paramref name="count"/>.</summary>
    IReadOnlyList<ScoreEntry> Top(string period, int count);
}

public sealed class MemoryScoreBoardStore : IScoreBoardStore
{
    private readonly object _lock = new();
    private IReadOnlyList<ScoreEntry> _entries = [];

    public void Apply(IReadOnlyCollection<ScoreEntry> reported, IReadOnlyCollection<string> livePeriods)
    {
        lock (_lock) _entries = ScoreBoard.With(_entries, reported, livePeriods);
    }

    public IReadOnlyList<ScoreEntry> Top(string period, int count)
    {
        lock (_lock)
            return ScoreBoard.InOrder(_entries.Where(entry => entry.Period == period)).Take(Math.Max(0, count)).ToList().AsReadOnly();
    }
}

/// <summary>
/// Takes the scores of the lives a game server saw end and puts them on the boards. A snake on an account (a person or a bot) goes on the
/// board of the day under its account, by the name the account shows; its place of all time comes from its stats. A snake without an
/// account goes on both boards under its name, unless the name cannot be listed.
/// </summary>
public sealed class ScoreIntake
{
    /// <summary>The most scores looked at in one request; the rest are ignored.</summary>
    public const int MaxScores = 500;

    /// <summary>The highest score taken, the same as for the stats.</summary>
    public const long MaxScore = StatsReport.MaxMaximum;

    private readonly IAccountStore _accounts;
    private readonly IScoreBoardStore _boards;
    private readonly TimeProvider _time;
    private readonly IWordFilter? _words;

    public ScoreIntake(IAccountStore accounts, IScoreBoardStore boards, TimeProvider time, IWordFilter? words = null)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(boards);
        ArgumentNullException.ThrowIfNull(time);
        _accounts = accounts;
        _boards = boards;
        _time = time;
        _words = words;
    }

    /// <summary>Returns how many of the scores were taken.</summary>
    public int Take(IReadOnlyCollection<ReportedScore>? scores)
    {
        var now = _time.GetUtcNow();
        var today = ScoreBoard.DayOf(now);
        var taken = (scores ?? []).Take(MaxScores).Where(score => score is { Score: > 0 and <= MaxScore })
            .Select(score => EntriesOf(score, today, now)).Where(entries => entries.Count > 0).ToList();
        if (taken.Count > 0)
            _boards.Apply(taken.SelectMany(entries => entries).ToList(), [ScoreBoard.AllTime, today, ScoreBoard.DayOf(now.AddDays(-1))]);
        return taken.Count;
    }

    private IReadOnlyList<ScoreEntry> EntriesOf(ReportedScore score, string today, DateTimeOffset now)
        => score.AccountId is Guid accountId ? OfAccount(accountId, score.Score, today, now) : OfName(score.Name, score.Score, today, now);

    private IReadOnlyList<ScoreEntry> OfAccount(Guid accountId, long score, string today, DateTimeOffset now)
        => _accounts.Find(accountId) is { } account ? [new ScoreEntry(today, ScoreBoard.KeyOfAccount(accountId), account.PublicName, score, now)] : [];

    private IReadOnlyList<ScoreEntry> OfName(string? name, long score, string today, DateTimeOffset now)
    {
        if (ScoreBoard.Clean(name) is not { } listed || _words?.IsBlocked(listed) == true) return [];
        var key = ScoreBoard.KeyOfName(listed);
        return [new ScoreEntry(today, key, listed, score, now), new ScoreEntry(ScoreBoard.AllTime, key, listed, score, now)];
    }
}
