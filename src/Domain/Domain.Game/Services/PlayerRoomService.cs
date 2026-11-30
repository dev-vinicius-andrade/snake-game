using System.Collections.Concurrent;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.Options;

namespace Domain.Game.Services;

public class PlayerRoomService: IPlayerRoomService
{
    private readonly IOptions<ServerConfiguration> _appSettings;
    private readonly ConcurrentDictionary<Guid, IList<IPlayer>> _roomsPlayers;
    private readonly IManagementApiService _managementApiService;
    private readonly ITrackableIdGeneratorService _trackableIdGeneratorService;

    public PlayerRoomService(IOptions<ServerConfiguration> appSettings, IManagementApiService managementApiService, ITrackableIdGeneratorService trackableIdGeneratorService)
    {
        _appSettings = appSettings;
        _managementApiService = managementApiService;
        _trackableIdGeneratorService = trackableIdGeneratorService;
        _roomsPlayers = new ConcurrentDictionary<Guid, IList<IPlayer>>();
    }

    public bool ConnectPlayer(IPlayer player, IRoom? room)
    {
        if (!_roomsPlayers.ContainsKey(room.Guid))
            _roomsPlayers.TryAdd(room.Guid, new List<IPlayer>());


        if (!BotIdentity.IsBot(player.Id) && IsRoomFull(room))
            return false;
        _roomsPlayers[room.Guid].Add(player);
        return true;
    }

    public bool DisconnectPlayer(IPlayer player, IRoom room)
    {
        if (!_roomsPlayers.TryGetValue(room.Guid, out var players) || !players.Contains(player))
            return false;
        players.Remove(player);
        return true;

    }

    public void RemoveRoom(Guid roomId) => _roomsPlayers.TryRemove(roomId, out _);

    /// <summary>The people in the room. Bots are not counted: they fill a room, they do not take the place of a person.</summary>
    public long CountPlayers(IRoom room)
    {
        return _roomsPlayers.TryGetValue(room.Guid, out var players) ? People(players) : 0;
    }

    /// <summary>Counted on a copy: the game loop adds and removes players while other workers ask.</summary>
    private static int People(IList<IPlayer> players) => players.ToArray().Count(player => player is not null && !BotIdentity.IsBot(player.Id));

    public bool IsPlayerConnected(IPlayer player, IRoom room)
    {
        return _roomsPlayers.ContainsKey(room.Guid) && _roomsPlayers[room.Guid].Contains(player);
    }
    public bool IsRoomFull(IRoom room)
    {
        return _roomsPlayers.TryGetValue(room.Guid, out var players) && People(players) >= CapacityOf(room);
    }

    public int CapacityOf(IRoom room)
    {
        var serverLimit = ServerCapacity;
        return room.MaxPlayers > 0 ? Math.Min(room.MaxPlayers, serverLimit) : serverLimit;
    }

    public int ServerCapacity => _appSettings.Value.RoomsConfiguration.MaxPlayersPerRoom;

    public IReadOnlyDictionary<Guid, IList<IPlayer>> GetRoomsPlayers()
    {
        return _roomsPlayers;
    }

    public ITrackableId? GetRoomTrackableId(IPlayer player)
    {
        foreach (var (room,players) in _roomsPlayers)
        {
            if (players.Any(x=>x.Guid.Equals(player.Guid)))
                return _trackableIdGeneratorService.Generate(room) ;
            
        }
        return null;
        
    }

    public void UpdatePlayer(IPlayer player, IRoom gameStateRoom)
    {
        if (!_roomsPlayers.TryGetValue(gameStateRoom.Guid, out var players)) return;
        var index = players.IndexOf(player);
        if (index != -1)
            players[index] = player;

    }
}