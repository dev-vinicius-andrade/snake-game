using Application.Manager.Api.Rooms;
using Microsoft.AspNetCore.SignalR;

namespace Application.Manager.Api.Hubs;

public class ManagerHub:Hub
{
    /// <summary>The group of the admin pages told when the revision of the gameplay config moves on (<see cref="GameplayRevisionChanged"/>).</summary>
    public const string GameplayAdmins = "gameplay-admins";

    /// <summary>What an admin page that called <see cref="WatchGameplay"/> is sent when the revision moves on: <c>{ revision }</c>, nothing else.</summary>
    public const string GameplayRevisionChanged = "GameplayRevisionChanged";

    public override async Task OnConnectedAsync()
    {
        await Task.CompletedTask;
    }

    /// <summary>
    /// An admin page asks to be told when the gameplay config changes (docs/GAME_SETTINGS.md): an administrator, signed in (the bearer token, or
    /// <c>access_token</c> as SignalR sends it on a WebSocket) or with the site admin key (<paramref name="adminKey"/>, or the <c>X-Admin-Key</c> header).
    /// False, and nothing joined, for anyone else.
    /// </summary>
    public async Task<bool> WatchGameplay(string? adminKey)
    {
        if (Context.GetHttpContext() is not { } http || !AdminAuth.Allows(http, adminKey)) return false;
        await Groups.AddToGroupAsync(Context.ConnectionId, GameplayAdmins);
        return true;
    }
}
