using System.Collections.Concurrent;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Domain.Game.Services;

/// <summary>
/// Runs the vault of a room: when <see cref="WorldEventRules"/> says so, puts it in the game state (the snapshot shows it) and takes it away
/// when its time is up, with nothing given. Snakes open it in the simulation (<see cref="IGameStateService.ResolveVaultHits"/>); this
/// notices that it is gone and schedules the next. Call it from the game loop of the room, every frame, like <see cref="TurretRunner"/>.
/// </summary>
public sealed class VaultRunner
{
    private readonly WorldEventRules _rules;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<Guid, VaultState> _states = new();
    /// <summary>Rooms where a vault was asked for: it comes whatever the number of players, once.</summary>
    private readonly ConcurrentDictionary<Guid, bool> _asked = new();

    public VaultRunner(WorldEventRules rules, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(time);
        _rules = rules;
        _time = time;
    }

    /// <summary>
    /// Puts a vault in the room now, even with fewer players than it asks for. False when it is off in the room, the room cannot hold it,
    /// nobody is in it, or one is already there.
    /// </summary>
    public bool Trigger(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var room = gameState.Room;
        var options = _rules.OptionsFor(room);
        if (gameState.Players.Count == 0 || !CanHappen(room, options)) return false;
        if (_states.GetValueOrDefault(room.Guid, VaultState.None).IsActive) return false;
        _states[room.Guid] = VaultState.None with { NextSpawnAt = _time.GetUtcNow() };
        _asked[room.Guid] = true;
        return true;
    }

    /// <summary>A room without players, or that the vault is not for, forgets it.</summary>
    public void Update(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var room = gameState.Room;
        var options = _rules.OptionsFor(room);
        if (gameState.Players.Count == 0 || !CanHappen(room, options))
        {
            _states.TryRemove(room.Guid, out _);
            _asked.TryRemove(room.Guid, out _);
            gameState.Vault = null;
            return;
        }

        var now = _time.GetUtcNow();
        var state = _states.GetValueOrDefault(room.Guid, VaultState.None);
        if (state.IsActive && gameState.Vault is null) state = _rules.VaultOpened(now, options);
        var players = _asked.ContainsKey(room.Guid) ? int.MaxValue : gameState.Players.Count;
        var step = _rules.VaultStep(state, now, room.Width, room.Height, players, options);
        if (step.Action == VaultAction.Spawn) _asked.TryRemove(room.Guid, out _);
        _states[room.Guid] = step.State;
        Act(gameState, options.Vault, step);
    }

    /// <summary>
    /// On in the room, and the room fits a vault: its middle stands a whole size from every edge, so a room under twice its size has no
    /// place for one (<see cref="RoomSizeRules.Holds"/> with its size as the radius).
    /// </summary>
    private static bool CanHappen(IRoom room, WorldEventOptions options)
        => options.Enabled && options.Vault.AppliesTo(room) && RoomSizeRules.Holds(room.Width, room.Height, options.Vault.Size);

    private static void Act(IGameState gameState, VaultOptions vault, VaultStep step)
    {
        switch (step.Action)
        {
            case VaultAction.Spawn:
                gameState.Vault = new WorldVault
                {
                    Id = Guid.NewGuid(), X = step.State.X, Y = step.State.Y, Size = vault.Size, Hp = vault.HitPoints, MaxHp = vault.HitPoints,
                    EndsAt = step.State.ExpiresAt!.Value, PotMass = vault.PotMass, FoodsCredit = vault.FoodsCredit,
                    GrantsPerk = string.IsNullOrWhiteSpace(vault.GrantsPerk) ? null : vault.GrantsPerk,
                    Reward = vault.RewardFor(gameState.Room) is { IsEmpty: false } reward ? reward : null
                };
                break;
            case VaultAction.Expire:
                gameState.Vault = null;
                break;
        }
    }
}
