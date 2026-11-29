using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>A place on the ranking: the name other players see (never the tag, never the account id) and the score.</summary>
public sealed record LeaderboardEntry(int Rank, string Name, long Score);

/// <summary>
/// The highest scores ever reached, one per account: the <see cref="StatKeys.BestScore"/> the game servers reported (docs/ACHIEVEMENTS.md).
/// Signed-in players only: a guest's score is not kept anywhere, and a bot snake has no account. Anyone may read it, so the answer is kept
/// for <see cref="KeptFor"/> and the store is asked at most that often, however many lobbies are open.
/// </summary>
public sealed class LeaderboardService
{
    /// <summary>How many places the ranking has.</summary>
    public const int Size = 10;

    /// <summary>How long an answer is given again before the store is asked anew.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromSeconds(30);

    private readonly IAccountStore _accounts;
    private readonly IStatsStore _stats;
    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private Kept? _kept;

    public LeaderboardService(IAccountStore accounts, IStatsStore stats, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(time);
        _accounts = accounts;
        _stats = stats;
        _time = time;
    }

    /// <summary>The top <see cref="Size"/> scores of all time, highest first; players with the same score share its rank.</summary>
    public IReadOnlyList<LeaderboardEntry> Top()
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            if (_kept is { } kept && now - kept.At < KeptFor)
                return kept.Entries;
            var entries = Read();
            _kept = new Kept(entries, now);
            return entries;
        }
    }

    private IReadOnlyList<LeaderboardEntry> Read()
    {
        var entries = new List<LeaderboardEntry>(Size);
        foreach (var top in _stats.Top(StatKeys.BestScore, Size))
        {
            // Stats of an account that is gone have no name to show.
            if (_accounts.Find(top.AccountId) is not { } account) continue;
            var rank = entries.Count > 0 && entries[^1].Score == top.Value ? entries[^1].Rank : entries.Count + 1;
            entries.Add(new LeaderboardEntry(rank, account.PublicName, top.Value));
        }
        return entries.AsReadOnly();
    }

    private sealed record Kept(IReadOnlyList<LeaderboardEntry> Entries, DateTimeOffset At);
}
