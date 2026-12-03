using Application.Game.Server.Hubs;
using Application.Game.Server.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace Application.Game.Server.Stats;

/// <summary>
/// Sends <c>AchievementsUnlocked</c> to the game hub connections of the account. A player that is already gone has none, and is skipped.
/// </summary>
public sealed class HubAchievementsNotifier(IHubContext<GameHub, IGameHubSendEvents> hub, AccountConnections connections) : IAchievementsNotifier
{
    public Task NotifyAsync(Guid accountId, IReadOnlyList<string> achievementIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(achievementIds);
        var targets = connections.Of(accountId);
        if (achievementIds.Count == 0 || targets.Count == 0)
            return Task.CompletedTask;
        return hub.Clients.Clients(targets).AchievementsUnlocked(new AchievementsUnlockedEvent { Ids = achievementIds.ToArray() });
    }

    public Task NotifyCoinsAsync(Guid accountId, CoinsGiven coins, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(coins);
        var targets = connections.Of(accountId);
        if (coins.Earned <= 0 || targets.Count == 0)
            return Task.CompletedTask;
        return hub.Clients.Clients(targets).CoinsEarned(new CoinsEarnedEvent { Earned = coins.Earned, Balance = coins.Balance, Life = coins.Life, Achievements = coins.Achievements, Daily = coins.Daily, Rules = coins.Rules });
    }

    public Task NotifyXpAsync(Guid accountId, XpGiven xp, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(xp);
        var targets = connections.Of(accountId);
        if (xp.Earned <= 0 || targets.Count == 0)
            return Task.CompletedTask;
        return hub.Clients.Clients(targets).XpEarned(new XpEarnedEvent
        {
            Earned = xp.Earned, Total = xp.Total, Level = xp.Level, IntoLevel = xp.IntoLevel, ForNext = xp.ForNext, LeveledUp = xp.LeveledUp, Rules = xp.Rules,
        });
    }
}
