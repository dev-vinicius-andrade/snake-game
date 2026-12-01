using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Simulation;

public sealed class ChangeDirectionCommand(string connectionId, Direction? direction) : PlayerCommand<bool>, ICoalescableCommand
{
    public string CoalesceKey => $"direction:{connectionId}";

    protected override Task<bool> RunAsync(CommandContext context, CancellationToken cancellationToken)
        => Task.FromResult(context.GameStateService.ChangeDirectionByPlayerId(connectionId, direction));
}

public sealed class SteerCommand(string connectionId, double angle) : PlayerCommand<bool>, ICoalescableCommand
{
    public string CoalesceKey => $"steer:{connectionId}";

    protected override Task<bool> RunAsync(CommandContext context, CancellationToken cancellationToken)
        => Task.FromResult(context.GameStateService.SteerByPlayerId(connectionId, angle));
}

public sealed class SetBoostCommand(string connectionId, bool active) : PlayerCommand<bool>, ICoalescableCommand
{
    public string CoalesceKey => $"boost:{connectionId}";

    protected override Task<bool> RunAsync(CommandContext context, CancellationToken cancellationToken)
        => Task.FromResult(context.GameStateService.SetBoostByPlayerId(connectionId, active));
}

public sealed class UseAbilityCommand(string connectionId) : PlayerCommand<bool>
{
    protected override Task<bool> RunAsync(CommandContext context, CancellationToken cancellationToken)
        => Task.FromResult(context.GameStateService.UseAbilityByPlayerId(connectionId));
}

public sealed class SetAutoAbilitiesCommand(string connectionId, bool active) : PlayerCommand<bool>, ICoalescableCommand
{
    public string CoalesceKey => $"autoabilities:{connectionId}";

    protected override Task<bool> RunAsync(CommandContext context, CancellationToken cancellationToken)
        => Task.FromResult(context.GameStateService.SetAutoAbilitiesByPlayerId(connectionId, active));
}

public sealed class ShootCommand(string connectionId) : PlayerCommand<bool>
{
    protected override async Task<bool> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var player = FindByConnection(context.GameState, connectionId);
        if (player is not { IsAlive: true }) return false;
        await context.GameStateService.Shoot(context.GameState, context.GameState.Room, player);
        return true;
    }
}

/// <summary>Completes with the player that left, or null when the connection had no player.</summary>
public sealed class LeaveCommand(string connectionId) : PlayerCommand<IPlayer?>
{
    protected override async Task<IPlayer?> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var player = FindByConnection(context.GameState, connectionId);
        if (player is null) return null;
        await context.GameStateService.DisconnectPlayer(context.GameState.Room, player);
        return player;
    }
}

/// <summary>
/// Completes with the created player, or null when the room refused. A signed-in player (<paramref name="accountId"/>) is tagged with
/// its account, so the stats of its life are counted, wears its <paramref name="look"/> and has its <paramref name="skills"/> (which count
/// as much as the room lets them, docs/PROGRESSION.md). A person never plays under the name of an
/// open bot: a <c>BOT_</c> in front of its name is taken off (<see cref="Domain.Game.Rules.OpenBots.PersonName"/>).
/// </summary>
public sealed class JoinNewPlayerCommand(string connectionId, string nickname, Guid roomId, Guid? accountId = null, PlayerLook? look = null,
    IReadOnlyDictionary<string, int>? skills = null) : PlayerCommand<IPlayer?>
{
    protected override async Task<IPlayer?> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var name = Domain.Game.Rules.OpenBots.PersonName(nickname);
        var player = await context.GameStateService.CreatePlayerInRoom(connectionId, name, roomId, cancellationToken);
        if (player is not null && accountId is Guid account)
            context.GameStateService.AttachAccount(player, account);
        if (player is not null && look is not null)
            (player.Skin, player.Glow, player.Wears) = (look.Skin, look.Glow, look.Wears);
        if (player is not null && accountId is not null && skills is { Count: > 0 })
            player.Skills = new Dictionary<string, int>(skills);
        return player;
    }
}

public sealed record ReconnectedPlayer(IPlayer Player, string OldConnectionId);

/// <summary>Completes with the reconnected player, or null when the player is unknown.</summary>
public sealed class ReconnectPlayerCommand(
    ITrackableId roomId, ITrackableId playerId, string newConnectionId) : PlayerCommand<ReconnectedPlayer?>
{
    protected override async Task<ReconnectedPlayer?> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var result = await context.GameStateService.ReconnectPlayer(roomId, playerId, newConnectionId);
        return result.HasValue ? new ReconnectedPlayer(result.Value.player, result.Value.oldPlayerConnectionId) : null;
    }
}
