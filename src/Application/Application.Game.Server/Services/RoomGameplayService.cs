using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Services;

public enum TriggerResult
{
    Started,
    /// <summary>It cannot start in that room just now: it is off there, nobody is in the room, or it is already going.</summary>
    NotNow,
    RoomNotFound,
    UnknownEvent
}

/// <summary>Starts a world event in a room by its name.</summary>
public interface IEventTriggers
{
    TriggerResult Trigger(IGameState gameState, string kind);
}

/// <summary>The events an administrator can start by name: lightning, meteors, turret, zone, fruitshower, bounty, mines, sugarrush, maze, vault.</summary>
public sealed class EventTriggers(
    WorldEventRunner events, TurretRunner turrets, ZoneRunner zones,
    FruitShowerRunner fruitShowers, BountyRunner bounties, MineFieldRunner mines, SugarRushRunner sugarRushes, MazeRunner mazes,
    VaultRunner vaults, CustomEventRunner? customEvents = null) : IEventTriggers
{
    public static IReadOnlyList<string> Names { get; } = ["lightning", "meteors", "turret", "zone", "fruitshower", "bounty", "mines", "sugarrush", "maze", "vault"];

    public TriggerResult Trigger(IGameState gameState, string kind)
    {
        var started = kind.ToLowerInvariant() switch
        {
            "lightning" => events.Trigger(gameState, Domain.Game.Rules.WorldEventKind.Lightning),
            "meteors" => events.Trigger(gameState, Domain.Game.Rules.WorldEventKind.Meteor),
            "turret" => turrets.Trigger(gameState),
            "zone" => zones.Trigger(gameState),
            "fruitshower" => fruitShowers.Trigger(gameState),
            "bounty" => bounties.Trigger(gameState),
            "mines" => mines.Trigger(gameState),
            "sugarrush" => sugarRushes.Trigger(gameState),
            "maze" => mazes.Trigger(gameState),
            "vault" => vaults.Trigger(gameState),
            _ => (bool?)null
        };
        if (started is null && Domain.Game.Rules.CustomEventRules.IsTrigger(kind, out var id)) return TriggerCustom(gameState, id);
        return started is null ? TriggerResult.UnknownEvent : started.Value ? TriggerResult.Started : TriggerResult.NotNow;
    }

    /// <summary>A custom event, by <c>custom:&lt;id&gt;</c>: the admin's "Start now" (docs/CUSTOM_EVENTS.md).</summary>
    private TriggerResult TriggerCustom(IGameState gameState, string id) => customEvents?.Trigger(gameState, id) switch
    {
        CustomEventStart.Started => TriggerResult.Started,
        CustomEventStart.NotNow => TriggerResult.NotNow,
        _ => TriggerResult.UnknownEvent
    };
}

/// <summary>What the manager can ask of a room of this server: change its gameplay, start an event in it.</summary>
public sealed class RoomGameplayService(IRoomsService rooms, IGameStateService gameStates, ITrackableIdGeneratorService ids, IEventTriggers triggers)
{
    /// <summary>
    /// Gives the room these gameplay choices. False when the room is not here. What the room is played as (<see cref="RoomGameplay.Mode"/>)
    /// is fixed when it is made: a survival room stays one, and a room of the normal game does not become one.
    /// </summary>
    public bool Set(Guid roomId, RoomGameplay gameplay)
    {
        ArgumentNullException.ThrowIfNull(gameplay);
        if (rooms.TryGetRoom(roomId) is not { } room) return false;
        room.Gameplay = gameplay with { Mode = room.GameplayOf().Mode };
        return true;
    }

    public TriggerResult Trigger(Guid roomId, string kind)
    {
        if (rooms.TryGetRoom(roomId) is null) return TriggerResult.RoomNotFound;
        if (!EventTriggers.Names.Contains(kind.ToLowerInvariant()) && !Domain.Game.Rules.CustomEventRules.IsTrigger(kind, out _)) return TriggerResult.UnknownEvent;
        var state = gameStates.GetGameState(ids.Generate(roomId));
        return state is null ? TriggerResult.RoomNotFound : triggers.Trigger(state, kind);
    }
}
