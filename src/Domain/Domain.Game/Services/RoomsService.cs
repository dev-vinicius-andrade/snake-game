using System.Collections.Concurrent;
using Domain.Game.Entities;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Constants;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Exceptions;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.Options;

namespace Domain.Game.Services;


public class RoomsService : IRoomsService
{
    private readonly ConcurrentDictionary<Guid, IRoom> _rooms;
    private readonly IPlayerRoomService _playerRoomService;
    private readonly IOptions<ServerConfiguration> _serverConfiguration;
    private readonly LiveSettings<RoomMapOptions> _roomMap;
    private readonly LiveSettings<SurvivalOptions> _survival;

    /// <param name="roomMap">The map rules in force, read when a room is made; the defaults when left out.</param>
    /// <param name="survival">The survival rules in force, for the most people of a run, read when a survival room is made; the defaults when left out.</param>
    public RoomsService(IOptions<ServerConfiguration> serverConfiguration, ConcurrentDictionary<Guid, IRoom> rooms, IPlayerRoomService playerRoomService,
        LiveSettings<RoomMapOptions>? roomMap = null, LiveSettings<SurvivalOptions>? survival = null)
    {
        _roomMap = roomMap ?? new LiveSettings<RoomMapOptions>(new RoomMapOptions());
        _survival = survival ?? new LiveSettings<SurvivalOptions>(new SurvivalOptions());
        _rooms = rooms;
        _playerRoomService = playerRoomService;
        _serverConfiguration = serverConfiguration;
    }
    public bool IsAvailable()
    {
        return _rooms.Count() < _serverConfiguration.Value.RoomsConfiguration.MaxRooms;
    }

    public IRoom CreateRoom(RoomOptions? options = null)
    {
        if (!IsAvailable())
            throw new MaxRoomReachedException(_serverConfiguration.Value.RoomsConfiguration.MaxRooms);
        var code = NormalizeCode(options?.Code);
        if (code is not null && GetRoomByCode(code) is not null)
            throw new UnableToCreateRoomException();
        var roomId = Guid.NewGuid();
        while (_rooms.ContainsKey(roomId))
            roomId = Guid.NewGuid();
        var survival = options?.Gameplay?.IsSurvival == true;
        var maxPlayers = LimitMaxPlayers(survival ? SurvivalParty(options?.MaxPlayers ?? 0) : options?.MaxPlayers ?? 0);
        var size = MapFor(maxPlayers);
        var isPrivate = options?.IsPrivate ?? false;
        var room = new Room(roomId)
        {
            Width = size.Width,
            Height = size.Height,
            Name = options?.Name,
            Code = code,
            IsPrivate = isPrivate,
            MaxPlayers = maxPlayers,
            Gameplay = WithBotsItHolds(options?.Gameplay ?? new RoomGameplay(), isPrivate, maxPlayers),
        };

        var added = _rooms.TryAdd(roomId, room);
        while (!added)
            added = _rooms.TryAdd(roomId, room);

        return room;
    }

    private static string? NormalizeCode(string? code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

    /// <summary>The map of a room for this many people (zero: the most the server takes), fixed for the life of the room (docs/ROOMS.md).</summary>
    private RoomSize MapFor(int maxPlayers)
    {
        var settings = _serverConfiguration.Value.RoomsConfiguration;
        return RoomSizeRules.For(maxPlayers, settings?.Width ?? RoomDefaultValues.Width, settings?.Height ?? RoomDefaultValues.Height,
            settings?.MaxPlayersPerRoom ?? 0, _roomMap.Current);
    }

    /// <summary>
    /// The bots a host asked for (docs/BOTS.md): only a private room has them, and never more than leave the place of the host, so up to
    /// its capacity minus one.
    /// </summary>
    private RoomGameplay WithBotsItHolds(RoomGameplay gameplay, bool isPrivate, int maxPlayers)
    {
        if (gameplay.Bots <= 0) return gameplay;
        var capacity = maxPlayers > 0 ? maxPlayers : _serverConfiguration.Value.RoomsConfiguration.MaxPlayersPerRoom;
        var bots = isPrivate ? Math.Clamp(gameplay.Bots, 0, Math.Max(0, capacity - 1)) : 0;
        return bots == gameplay.Bots ? gameplay : gameplay with { Bots = bots };
    }

    /// <summary>
    /// The people of a survival room: a run is solo or co-op for up to <see cref="SurvivalOptions.MaxPlayers"/> (4 by default, docs/SURVIVAL_MODE.md,
    /// section 1); none said is that many.
    /// </summary>
    private int SurvivalParty(int requested)
    {
        var most = _survival.Current.MaxPlayers;
        return requested <= 0 ? most : Math.Min(requested, most);
    }

    private int LimitMaxPlayers(int requested) =>
        requested <= 0 ? 0 : Math.Min(requested, _serverConfiguration.Value.RoomsConfiguration.MaxPlayersPerRoom);

    public IRoom? TryGetRoom(Guid roomId) => _rooms.TryGetValue(roomId, out var room) ? room : null;

    public IRoom? GetRoomByCode(string code)
    {
        var normalized = NormalizeCode(code);
        return normalized is null ? null : _rooms.Values.FirstOrDefault(room => room.Code == normalized);
    }

    public IRoom? GetRoom(ITrackableId id)
    {
        if (!_rooms.ContainsKey(id.Guid)) throw new RoomNotFoundException(id.Guid);

        if (!_rooms.TryGetValue(id.Guid, out var room)) return null;
        lock (room)
            return room;
    }

    public IEnumerable<IRoom> GetRooms()
    {
        return _rooms.Values;
    }

    public IEnumerable<IRoom> GetAvailableRooms()
    {

        return _rooms.Values.Where(
            room => !room.IsPrivate && !_playerRoomService.IsRoomFull(room)).ToList();

    }

    public IRoom DeleteRoom(ITrackableId id)
    {
        if (!_rooms.TryRemove(id.Guid, out var removedRoom)) throw new RoomNotFoundException(id.Guid);
        return removedRoom;
    }

    public bool CanCreate()
    {
        return _rooms.Count() + 1 < _serverConfiguration.Value.RoomsConfiguration.MaxRooms;
    }
}