namespace Application.Manager.Api.Accounts;

/// <summary>A badge on the list of all badges: the achievement, how many accounts hold it, and when the account asked for unlocked it (null when it did not).</summary>
public sealed record ListedBadge(AchievementEntry Entry, int Holders, DateTimeOffset? UnlockedAt);

/// <summary>Every badge of the game, for one account or for nobody.</summary>
/// <param name="Players">How many players there are (<see cref="PlayerDirectory"/>): what the holders of a badge are a share of.</param>
/// <param name="Worn">The id of the badge the account wears (<see cref="BadgeService"/>); null when it has none.</param>
public sealed record BadgeList(int Players, IReadOnlyList<ListedBadge> Badges, string? Worn);

/// <summary>
/// The list of every badge there is (docs/ACHIEVEMENTS.md): each achievement that is on, in the order of the game, with how many accounts
/// hold it (bot snakes counted: they are players), so the site can say how rare it is. For an account, also what it holds and which one
/// it wears. Nothing here is about any other account.
/// </summary>
public sealed class BadgeCatalog
{
    private readonly AchievementService _achievements;
    private readonly BadgeService _badges;
    private readonly PlayerDirectory _players;
    private readonly IStatsStore _stats;

    public BadgeCatalog(AchievementService achievements, BadgeService badges, PlayerDirectory players, IStatsStore stats)
    {
        ArgumentNullException.ThrowIfNull(achievements);
        ArgumentNullException.ThrowIfNull(badges);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(stats);
        _achievements = achievements;
        _badges = badges;
        _players = players;
        _stats = stats;
    }

    /// <summary>The list for the account; for nobody when it is null (every badge, none held).</summary>
    public BadgeList For(Guid? accountId)
    {
        var holders = _badges.Holders();
        var unlocked = accountId is Guid id ? _stats.Get(id).Unlocked : null;
        var badges = _achievements.Entries()
            .Select(entry => new ListedBadge(entry, holders.GetValueOrDefault(entry.Id), UnlockedAt(unlocked, entry.Id)))
            .ToList()
            .AsReadOnly();
        var worn = accountId is Guid wearer ? _badges.Of(wearer)?.Id : null;
        return new BadgeList(_players.Page(1, 1).Total, badges, worn);
    }

    private static DateTimeOffset? UnlockedAt(IReadOnlyDictionary<string, DateTimeOffset>? unlocked, string id)
        => unlocked is not null && unlocked.TryGetValue(id, out var at) ? at : null;
}
