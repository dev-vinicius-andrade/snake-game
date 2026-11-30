using System.Security.Cryptography;
using System.Text;
using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>A player on the list of all players: its place by best score, and what shows of it at a glance.</summary>
/// <param name="Key">What the player is asked for by (<see cref="PlayerDirectory.KeyOf"/>): not its account id, not its tag.</param>
/// <param name="Level">The level of the player (docs/PROGRESSION.md).</param>
public sealed record PlayerSummary(string Key, int Rank, string Name, long Score, int Achievements, PlayerBadge? Badge, int Level = 1);

public sealed record PlayerPage(int Total, int Page, int PageSize, IReadOnlyList<PlayerSummary> Players);

/// <summary>Everything anyone may see of a player: its place, its stats and what it unlocked. Nothing to sign in with, nothing of its account.</summary>
public sealed record PlayerDetail(PlayerSummary Summary, DateTimeOffset Since, IReadOnlyDictionary<string, long> Stats, IReadOnlyList<UnlockedAchievement> Achievements);

/// <summary>
/// The players of the game, for anyone to look at (docs/ACHIEVEMENTS.md): every account that ever scored, by best score, and what each
/// did. People and bot snakes alike, and nothing tells them apart. A player is asked for by a key made from its account id that cannot
/// be turned back into it; the id, the tag and the sign-in details never leave. The list is kept for <see cref="KeptFor"/>.
/// </summary>
public sealed class PlayerDirectory
{
    /// <summary>The most players the list holds: the ones with the highest best scores.</summary>
    public const int MaxPlayers = 5000;

    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    /// <summary>The longest text looked for in names.</summary>
    public const int MaxSearchLength = 32;

    public static readonly TimeSpan KeptFor = TimeSpan.FromSeconds(30);

    private readonly IAccountStore _accounts;
    private readonly IStatsStore _stats;
    private readonly AchievementService _achievements;
    private readonly BadgeService _badges;
    private readonly TimeProvider _time;
    private readonly ProgressionService? _progression;
    private readonly object _lock = new();
    private (IReadOnlyList<Listed> Players, IReadOnlyDictionary<string, Listed> ByKey, DateTimeOffset At)? _kept;

    /// <param name="progression">Where the levels come from; left out, everybody is at the first.</param>
    public PlayerDirectory(IAccountStore accounts, IStatsStore stats, AchievementService achievements, BadgeService badges, TimeProvider time,
        ProgressionService? progression = null)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(achievements);
        ArgumentNullException.ThrowIfNull(badges);
        ArgumentNullException.ThrowIfNull(time);
        _accounts = accounts;
        _stats = stats;
        _achievements = achievements;
        _badges = badges;
        _time = time;
        _progression = progression;
    }

    /// <summary>The key a player is asked for by: the same for the same account, and of no use to find the account.</summary>
    public static string KeyOf(Guid accountId)
        => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes("snake-player:" + accountId.ToString("N"))), 0, 8).ToLowerInvariant();

    /// <summary>A page of the players, best score first. <paramref name="search"/> keeps the ones with it in their name; their rank stays the one of the whole list.</summary>
    public PlayerPage Page(int page = 1, int pageSize = DefaultPageSize, string? search = null)
    {
        var size = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);
        var wanted = (search ?? "").Trim();
        if (wanted.Length > MaxSearchLength) wanted = wanted[..MaxSearchLength];
        var found = wanted.Length == 0 ? Listing().Players : Listing().Players.Where(player => player.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        var number = Math.Clamp(page, 1, Math.Max(1, (found.Count + size - 1) / size));
        var shown = found.Skip((number - 1) * size).Take(size).ToList();
        var ids = shown.Select(player => player.AccountId).ToList();
        var badges = _badges.Of(ids);
        var levels = _progression?.LevelsOf(ids);
        var players = shown.Select(player => Summary(player, badges.GetValueOrDefault(player.AccountId), levels?.GetValueOrDefault(player.AccountId) ?? 1)).ToList().AsReadOnly();
        return new PlayerPage(found.Count, number, size, players);
    }

    /// <summary>The player of the key; null when there is none.</summary>
    public PlayerDetail? Find(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || !Listing().ByKey.TryGetValue(key.Trim().ToLowerInvariant(), out var player)) return null;
        if (_achievements.Profile(player.AccountId) is not { } profile) return null;
        return new PlayerDetail(Summary(player, _badges.Of(player.AccountId), _progression?.StandingOf(player.AccountId).Level ?? 1), BotAccountService.PlayingSince(profile.Account), profile.Stats, profile.Achievements);
    }

    private PlayerSummary Summary(Listed player, PlayerBadge? badge, int level)
        => new(player.Key, player.Rank, player.Name, player.Score, _stats.Get(player.AccountId).Unlocked.Count, badge, level);

    private (IReadOnlyList<Listed> Players, IReadOnlyDictionary<string, Listed> ByKey) Listing()
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            if (_kept is { } kept && now - kept.At < KeptFor) return (kept.Players, kept.ByKey);
            var players = new List<Listed>();
            foreach (var top in _stats.Top(StatKeys.BestScore, MaxPlayers))
            {
                // Stats of an account that is gone have no name to show.
                if (_accounts.Find(top.AccountId) is not { } account) continue;
                var rank = players.Count > 0 && players[^1].Score == top.Value ? players[^1].Rank : players.Count + 1;
                players.Add(new Listed(top.AccountId, KeyOf(top.AccountId), rank, account.PublicName, top.Value));
            }
            var byKey = players.ToDictionary(player => player.Key, StringComparer.Ordinal);
            _kept = (players, byKey, now);
            return (players, byKey);
        }
    }

    private sealed record Listed(Guid AccountId, string Key, int Rank, string Name, long Score);
}
