using System.Collections.Generic;
using System.Threading.Tasks;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Server.Entities.Hub.Events;

namespace Library.Commons.Game.Server.Interfaces;

public interface IGameHubSendEvents
{
    /// <summary>The state of the room as the players draw it; see SnapshotBuilder.</summary>
    Task Snapshot(SnapshotEvent snapshot);
    /// <summary>The foods on the map, sent when they change; a snapshot sent without foods draws the ones last heard of.</summary>
    Task FoodsUpdated(FoodsEvent foods);
    Task PlayerJoined(PlayerJoinedEvent eventArgs);
    
    Task PlayerLefted(PlayerLeftedEvent eventArgs);
    Task ConnectedPlayersUpdated(ConnectedPlayersUpdatedEvent eventArgs);
    Task FoodGenerated(FoodGeneratedEvent eventArgs);
    Task RoomDetailsUpdated(RoomDetailsUpdatedEvent eventArgs);
    Task PlayerDied(PlayerDiedEvent eventArgs);
    Task RoomClosed(RoomClosedEvent eventArgs);
    Task DamageDealt(DamageDealtEvent eventArgs);
    Task AchievementsUnlocked(AchievementsUnlockedEvent eventArgs);
    Task CoinsEarned(CoinsEarnedEvent eventArgs);
    Task XpEarned(XpEarnedEvent eventArgs);
    Task ScoreUpdated(IList<IScore> score);
    Task PlayerScoreUpdated(long score=0);
    /// <summary>How a custom event looks, once per player: when it begins or when the player comes in while it runs (docs/CUSTOM_EVENTS.md).</summary>
    Task EventBegin(EventBeginEvent eventArgs);
    /// <summary>A custom event the player was told of is over.</summary>
    Task EventEnd(EventEndEvent eventArgs);
    /// <summary>The server is going away; the player's life was or was not kept (docs/GAME_DESIGN.md, 5c).</summary>
    Task ServerRestarting(ServerRestartingEvent eventArgs);
    /// <summary>The kept life came back into the player's new snake.</summary>
    Task LifeResumed(LifeResumedEvent eventArgs);
    /// <summary>There is no snake to take over again: join afresh.</summary>
    Task NotInRoom(NotInRoomEvent eventArgs);
    /// <summary>The player's snake stepped away and left the world (docs/GAME_DESIGN.md, 5d).</summary>
    Task SteppedAway(SteppedAwayEvent eventArgs);
}