using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>
/// The badge of an account (docs/ACHIEVEMENTS.md): the icon shown next to its name on the rankings and in a room. It is the icon of the
/// achievement it unlocked that comes last in the list of the game, which goes from the first steps to the hardest ones (an administrator
/// orders the list). An account that unlocked nothing has no badge, and neither has a snake without an account.
/// </summary>
public sealed class BadgeService
{
    /// <summary>The most accounts looked at in one request; the rest are ignored.</summary>
    public const int MaxAccounts = 500;

    private readonly AchievementService _achievements;
    private readonly IStatsStore _stats;

    public BadgeService(AchievementService achievements, IStatsStore stats)
    {
        ArgumentNullException.ThrowIfNull(achievements);
        ArgumentNullException.ThrowIfNull(stats);
        _achievements = achievements;
        _stats = stats;
    }

    /// <summary>The badge of the account; null when it has none.</summary>
    public PlayerBadge? Of(Guid accountId) => Of([accountId]).GetValueOrDefault(accountId);

    /// <summary>The badge of each account that has one.</summary>
    public IReadOnlyDictionary<Guid, PlayerBadge> Of(IReadOnlyCollection<Guid>? accountIds)
    {
        var entries = _achievements.Entries();
        var badges = new Dictionary<Guid, PlayerBadge>();
        foreach (var accountId in (accountIds ?? []).Distinct().Take(MaxAccounts))
        {
            var unlocked = _stats.Get(accountId).Unlocked;
            if (entries.LastOrDefault(entry => unlocked.ContainsKey(entry.Id) && !string.IsNullOrWhiteSpace(entry.Icon)) is { } best)
                badges[accountId] = new PlayerBadge(best.Id, best.Icon);
        }
        return badges;
    }
}
