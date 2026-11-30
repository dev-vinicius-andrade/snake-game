using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>
/// The badge of an account (docs/ACHIEVEMENTS.md): the icon shown next to its name on the rankings and in a room. It is **the hardest
/// achievement the account unlocked**: the one of the highest tier (<see cref="AchievementTiers"/>), and among those of that tier the
/// one the fewest accounts have (bot snakes count: they are players), then the one that comes later in the list of the game. An
/// account that unlocked nothing has no badge, and neither has a snake without an account.
/// </summary>
public sealed class BadgeService
{
    /// <summary>The most accounts looked at in one request; the rest are ignored.</summary>
    public const int MaxAccounts = 500;

    /// <summary>How long the count of who has what is used before it is counted again: rarity moves slowly.</summary>
    public static readonly TimeSpan CountsKeptFor = TimeSpan.FromSeconds(60);

    private readonly AchievementService _achievements;
    private readonly IStatsStore _stats;
    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private (IReadOnlyDictionary<string, int> Counts, DateTimeOffset At)? _counted;

    public BadgeService(AchievementService achievements, IStatsStore stats, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(achievements);
        ArgumentNullException.ThrowIfNull(stats);
        _achievements = achievements;
        _stats = stats;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The badge of the account; null when it has none.</summary>
    public PlayerBadge? Of(Guid accountId) => Of([accountId]).GetValueOrDefault(accountId);

    /// <summary>The badge of each account that has one.</summary>
    public IReadOnlyDictionary<Guid, PlayerBadge> Of(IReadOnlyCollection<Guid>? accountIds)
    {
        var badges = new Dictionary<Guid, PlayerBadge>();
        var wanted = (accountIds ?? []).Distinct().Take(MaxAccounts).ToArray();
        if (wanted.Length == 0) return badges;
        var candidates = _achievements.Entries().Select((entry, place) => new Candidate(entry, place))
            .Where(candidate => !string.IsNullOrWhiteSpace(candidate.Entry.Icon)).ToArray();
        var counts = Counts();
        foreach (var accountId in wanted)
        {
            var unlocked = _stats.Get(accountId).Unlocked;
            var rarest = candidates.Where(candidate => unlocked.ContainsKey(candidate.Entry.Id))
                .OrderByDescending(candidate => AchievementTiers.Rank(candidate.Entry.EffectiveTier))
                .ThenBy(candidate => counts.GetValueOrDefault(candidate.Entry.Id, 1))
                .ThenByDescending(candidate => candidate.Place)
                .FirstOrDefault();
            if (rarest is not null) badges[accountId] = new PlayerBadge(rarest.Entry.Id, rarest.Entry.Icon);
        }
        return badges;
    }

    /// <summary>How many accounts hold each achievement, by id, as last counted (<see cref="CountsKeptFor"/>). One nobody holds is not in it.</summary>
    public IReadOnlyDictionary<string, int> Holders() => Counts();

    private IReadOnlyDictionary<string, int> Counts()
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            if (_counted is { } counted && now - counted.At < CountsKeptFor) return counted.Counts;
            var counts = _stats.UnlockCounts();
            _counted = (counts, now);
            return counts;
        }
    }

    private sealed record Candidate(AchievementEntry Entry, int Place);
}
