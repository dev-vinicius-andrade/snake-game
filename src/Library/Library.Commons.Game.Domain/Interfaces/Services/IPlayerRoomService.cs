using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Library.Commons.Game.Domain.Interfaces.Services;

public interface IPlayerRoomService

{
    
    bool ConnectPlayer(IPlayer player, IRoom? room);
    bool DisconnectPlayer(IPlayer player, IRoom room);
    /// <summary>How many people are in the room. Bot snakes are not counted.</summary>
    long CountPlayers(IRoom room);

    /// <summary>Forgets a room that no longer exists, so no worker keeps looking at it.</summary>
    void RemoveRoom(Guid roomId);
    bool IsPlayerConnected(IPlayer player, IRoom room);
    /// <summary>Whether the room holds as many people as it may. Bot snakes take no place.</summary>
    bool IsRoomFull(IRoom room);
    /// <summary>The most people the room takes: the limit of its host, never above the limit of the server.</summary>
    int CapacityOf(IRoom room);
    /// <summary>The most people any room of this server takes: the capacity of a public room. Zero when not known.</summary>
    int ServerCapacity { get; }
    IReadOnlyDictionary<Guid, IList<IPlayer>> GetRoomsPlayers();

    ITrackableId? GetRoomTrackableId(IPlayer player);
    void UpdatePlayer(IPlayer player, IRoom gameStateRoom);
}