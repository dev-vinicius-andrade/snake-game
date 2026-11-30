using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>A place on the ranking: the name other players see (never the tag, never the account id) and the score.</summary>
/// <param name="Badge">The icon of the badge of the account (<see cref="BadgeService"/>); null without one, and for a snake without an account.</param>
/// <param name="BadgeId">The id of the achievement the badge is, for its name; null without a badge.</param>
/// <param name="Player">The key the player is looked at by (<see cref="PlayerDirectory.KeyOf"/>); null for a snake without an account.</param>
/// <param name="Level">The level of the account (docs/PROGRESSION.md); null for a snake without an account.</param>
public sealed record LeaderboardEntry(int Rank, string Name, long Score, string? Badge = null, string? BadgeId = null, string? Player = null, int? Level = null);

/// <summary>
/// The rankings of the lobby (docs/ACHIEVEMENTS.md), <see cref="Size"/> places each.
/// <list type="bullet">
/// <item>Of all time: the <see cref="StatKeys.BestScore"/> of every account (people and bot snakes alike: nothing tells them apart here),
/// and the best score of each snake that played without an account, by its name.</item>
/// <item>Of today (UTC): the best score of the day of every snake, with or without an account.</item>
/// </list>
/// A snake without an account is not listed under a name an account has. Anyone may read the rankings, so the answer is kept for
/// <see cref="KeptFor"/> and the stores are asked at most that often, however many lobbies are open.
/// </summary>
public sealed class LeaderboardService
{
    /// <summary>How many places a ranking has.</summary>
    public const int Size = 10;

    /// <summary>How long an answer is given again before the stores are asked anew.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromSeconds(30);

    private readonly IAccountStore _accounts;
    private readonly IStatsStore _stats;
    private readonly IScoreBoardStore? _scores;
    private readonly BadgeService? _badges;
    private readonly ProgressionService? _progression;
    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private Kept? _kept;

    /// <param name="scores">The score boards; left out, the rankings are the accounts of all time only and nobody of today.</param>
    /// <param name="badges">Where the badges come from; left out, nobody has one.</param>
    /// <param name="progression">Where the levels come from; left out, nobody has one.</param>
    public LeaderboardService(IAccountStore accounts, IStatsStore stats, TimeProvider time, IScoreBoardStore? scores = null, BadgeService? badges = null,
        ProgressionService? progression = null)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(time);
        _accounts = accounts;
        _stats = stats;
        _time = time;
        _scores = scores;
        _badges = badges;
        _progression = progression;
    }

    /// <summary>The top <see cref="Size"/> scores of all time, highest first; players with the same score share its rank.</summary>
    public IReadOnlyList<LeaderboardEntry> Top() => Rankings().AllTime;

    /// <summary>The top <see cref="Size"/> scores of today (UTC), highest first; players with the same score share its rank.</summary>
    public IReadOnlyList<LeaderboardEntry> Today() => Rankings().Today;

    private Kept Rankings()
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            if (_kept is { } kept && now - kept.At < KeptFor)
                return kept;
            return _kept = new Kept(Ranked(OfAccounts().Concat(Listed(ScoreBoard.AllTime))), Ranked(Listed(ScoreBoard.DayOf(now))), now);
        }
    }

    private IEnumerable<Scored> OfAccounts()
    {
        foreach (var top in _stats.Top(StatKeys.BestScore, Size))
        {
            // Stats of an account that is gone have no name to show.
            if (_accounts.Find(top.AccountId) is { } account) yield return new Scored(account.PublicName, top.Value, top.AccountId);
        }
    }

    /// <summary>A board, without the snakes that played with no account under a name an account has.</summary>
    private IEnumerable<Scored> Listed(string period)
    {
        var board = _scores?.Top(period, ScoreBoard.Kept) ?? [];
        var nameless = board.Where(entry => !ScoreBoard.IsOfAccount(entry)).Select(entry => entry.Name).ToList();
        var taken = nameless.Count == 0 ? [] : _accounts.NamesInUse(nameless).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return board.Where(entry => ScoreBoard.IsOfAccount(entry) || !taken.Contains(entry.Name)).Select(entry => new Scored(entry.Name, entry.Score, ScoreBoard.AccountOf(entry)));
    }

    private IReadOnlyList<LeaderboardEntry> Ranked(IEnumerable<Scored> scored)
    {
        var best = scored.OrderByDescending(entry => entry.Score).Take(Size).ToList();
        var accounts = best.Where(entry => entry.AccountId is not null).Select(entry => entry.AccountId!.Value).ToList();
        var badges = _badges?.Of(accounts);
        var levels = _progression?.LevelsOf(accounts);
        var entries = new List<LeaderboardEntry>(Size);
        foreach (var top in best)
        {
            var rank = entries.Count > 0 && entries[^1].Score == top.Score ? entries[^1].Rank : entries.Count + 1;
            var badge = top.AccountId is Guid account ? badges?.GetValueOrDefault(account) : null;
            entries.Add(new LeaderboardEntry(rank, top.Name, top.Score, badge?.Icon, badge?.Id, top.AccountId is Guid id ? PlayerDirectory.KeyOf(id) : null,
                top.AccountId is Guid leveled && levels is not null ? levels.GetValueOrDefault(leveled, 1) : null));
        }
        return entries.AsReadOnly();
    }

    private readonly record struct Scored(string Name, long Score, Guid? AccountId = null);

    private sealed record Kept(IReadOnlyList<LeaderboardEntry> AllTime, IReadOnlyList<LeaderboardEntry> Today, DateTimeOffset At);
}
