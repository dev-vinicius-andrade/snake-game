using Domain.Game.Keeping;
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
    IReadOnlyDictionary<string, int>? skills = null, KeptLife? life = null, string? keyHash = null) : PlayerCommand<IPlayer?>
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
        if (player is not null) context.Keeper?.SetResumeKey(player, keyHash);
        // Born the usual way first (a safe spot, the birth protection), then given the life that was kept (docs/GAME_DESIGN.md, 5c).
        if (player is not null && life is not null) context.Keeper?.ResumeLife(context.GameState, player, life);
        return player;
    }
}

public sealed record ReconnectedPlayer(IPlayer Player, string OldConnectionId);

/// <summary>
/// Completes with the reconnected player, or null when the player is unknown, or its snake has a device key and <paramref name="keyHash"/> is not
/// the hash of it (docs/GAME_DESIGN.md, 5c): nobody takes over somebody else's snake by knowing its id.
/// </summary>
public sealed class ReconnectPlayerCommand(
    ITrackableId roomId, ITrackableId playerId, string newConnectionId, string? keyHash = null) : PlayerCommand<ReconnectedPlayer?>
{
    protected override async Task<ReconnectedPlayer?> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        if (context.Keeper is { } keeper)
            return keeper.TakeOver(context.GameState, playerId.Guid, newConnectionId, keyHash) is { } taken ? new ReconnectedPlayer(taken.Player, taken.OldConnectionId) : null;
        var result = await context.GameStateService.ReconnectPlayer(roomId, playerId, newConnectionId);
        return result.HasValue ? new ReconnectedPlayer(result.Value.player, result.Value.oldPlayerConnectionId) : null;
    }
}

/// <summary>
/// The connection of a player dropped (docs/GAME_DESIGN.md, 5c): its snake coasts until <paramref name="until"/>. Completes with the snake, or null when
/// the connection had none alive. Without a keeper of lives the snake leaves at once, as it always did.
/// </summary>
public sealed class DropConnectionCommand(string connectionId, DateTimeOffset until) : PlayerCommand<IPlayer?>
{
    protected override async Task<IPlayer?> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var player = FindByConnection(context.GameState, connectionId);
        if (player is null) return null;
        if (context.Keeper is { } keeper && keeper.StartCoasting(player, until)) return player;
        await context.GameStateService.DisconnectPlayer(context.GameState.Room, player);
        return null;
    }
}

/// <summary>Takes over the coasting snake of the room whose life is <paramref name="owner"/>'s: a player back before its grace ran out. Null when there is none.</summary>
public sealed class TakeOverCoastingCommand(string owner, string connectionId, string? keyHash) : PlayerCommand<ReconnectedPlayer?>
{
    protected override Task<ReconnectedPlayer?> RunAsync(CommandContext context, CancellationToken cancellationToken)
        => Task.FromResult(context.Keeper?.TakeOverCoasting(context.GameState, owner, connectionId, keyHash) is { } taken
            ? new ReconnectedPlayer(taken.Player, taken.OldConnectionId)
            : null);
}

/// <summary>What became of the people of a room when the server is going away: the lives put into keeping, and the connections of the others.</summary>
public sealed record KeptRoom(IReadOnlyList<Departure> Departed, IReadOnlyList<string> NotKept);

/// <summary>
/// The server is going away (docs/GAME_DESIGN.md, 5c): every living person's snake of the room leaves with its life in keeping. A life that cannot
/// be kept (a survival run, a guest with no key) ends as a snake that left. Bots are left alone: they have no life to keep.
/// </summary>
public sealed class KeepLivesCommand : PlayerCommand<KeptRoom>
{
    protected override async Task<KeptRoom> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var departed = new List<Departure>();
        var notKept = new List<string>();
        foreach (var player in context.GameState.Players.Values.Where(player => !Domain.Game.Rules.BotIdentity.IsBot(player.Id)).ToArray())
        {
            if (player.IsAlive && context.Keeper?.Depart(context.GameState, player, KeepReason.Restart) is { } departure)
            {
                departed.Add(departure);
                continue;
            }
            notKept.Add(player.Id);
            if (player.IsAlive) await context.GameStateService.DisconnectPlayer(context.GameState.Room, player);
        }
        return new KeptRoom(departed, notKept);
    }
}

/// <summary>The player asks to step away (docs/GAME_DESIGN.md, 5d). Completes with the answer and, when started, how long until the snake leaves.</summary>
public sealed record SteppingAway(StepAwayAnswer Answer, TimeSpan? Left);

public sealed class StepAwayCommand(string connectionId, DateTimeOffset until, TimeSpan between) : PlayerCommand<SteppingAway>
{
    protected override Task<SteppingAway> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var player = FindByConnection(context.GameState, connectionId);
        if (player is null || context.Keeper is not { } keeper) return Task.FromResult(new SteppingAway(StepAwayAnswer.NotPlaying, null));
        var answer = keeper.StepAway(context.GameState, player, until, between);
        return Task.FromResult(new SteppingAway(answer, answer == StepAwayAnswer.Started ? keeper.StepAwayLeft(player) : null));
    }
}

/// <summary>The player calls its step away off and plays on.</summary>
public sealed class CancelStepAwayCommand(string connectionId) : PlayerCommand<bool>
{
    protected override Task<bool> RunAsync(CommandContext context, CancellationToken cancellationToken)
        => Task.FromResult(FindByConnection(context.GameState, connectionId) is { } player && context.Keeper?.CancelStepAway(player) == true);
}
