using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Library.Commons.Game.Domain.Interfaces.Services;

public interface IManagementApiService
{
    /// <param name="joinTicket">For a signed-in player: the one-time ticket it shows the game hub to be known as its account; null for a guest.</param>
    Task<bool> PlayerJoinRoomAsync(string playerConnectionId, string playerName, IRoom room, string? joinTicket = null);
    Task<bool> PlayerJoinFailedAsync(string playerConnectionId, string reason);
    Task<bool> RoomCreatedAsync(string requesterId, IRoom room);
    Task<bool> RoomCreateFailedAsync(string requesterId, string reason);

    /// <summary>Tells the manager which rooms this server has, so it can list them and find them by code.</summary>
    Task<bool> SendHeartbeatAsync(IReadOnlyCollection<RoomSnapshot> rooms);

    /// <summary>The gameplay config (perks and prize) as the manager serves it, as JSON; null when it could not be fetched.</summary>
    Task<string?> GetGameplayJsonAsync();

    /// <summary>Those of <paramref name="names"/> that are the name of an account; null when the manager could not be asked.</summary>
    Task<IReadOnlyCollection<string>?> GetNamesInUseAsync(IReadOnlyCollection<string> names);

    /// <summary>
    /// The account each bot name plays on, made by the manager when missing, and the names of the bots that stopped playing; null when the
    /// manager could not be asked.
    /// </summary>
    Task<BotRoster?> EnsureBotAccountsAsync(IReadOnlyCollection<string> names);

    /// <summary>The badge of each of the accounts that has one; null when the manager could not be asked.</summary>
    Task<IReadOnlyDictionary<Guid, PlayerBadge>?> GetBadgesAsync(IReadOnlyCollection<Guid> accountIds);

    /// <summary>Sends the best scores of lives that ended, for the score boards of the lobby. False when the manager did not take them.</summary>
    Task<bool> SendScoresAsync(IReadOnlyCollection<ReportedScore> scores);
}
