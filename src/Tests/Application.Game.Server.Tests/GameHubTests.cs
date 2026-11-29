using Application.Game.Server.Hubs;
using Application.Game.Server.Services;
using Domain.Game.Simulation;
using Library.Commons.Game.Server.Constants;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Entities.Hub.Requests;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;

namespace Application.Game.Server.Tests;

public sealed class GameHubTests
{
    private const string ConnectionId = "c1";

    private readonly IPlayerService _players = Substitute.For<IPlayerService>();
    private readonly IPlayerRoomService _playerRooms = Substitute.For<IPlayerRoomService>();
    private readonly IRoomsService _rooms = Substitute.For<IRoomsService>();
    private readonly IGameStateService _gameStates = Substitute.For<IGameStateService>();
    private readonly IRoomInputQueue _queue = Substitute.For<IRoomInputQueue>();
    private readonly Serilog.ILogger _logger = Substitute.For<Serilog.ILogger>();
    private readonly IGameHubSendEvents _group = Substitute.For<IGameHubSendEvents>();
    private readonly HubCallerContext _context = Substitute.For<HubCallerContext>();
    private readonly List<(Guid RoomId, IPlayerCommand Command)> _enqueued = new();
    private readonly Dictionary<Guid, IPlayer> _playersInRoom = new();
    private readonly IGameState _state = Substitute.For<IGameState>();
    private readonly IRoom _room = Substitute.For<IRoom>();
    private readonly IPlayer _player = Substitute.For<IPlayer>();
    private readonly GameHub _hub;
    private readonly Guid _roomGuid = Guid.NewGuid();

    public GameHubTests()
    {
        _player.Guid.Returns(Guid.NewGuid());
        _player.Id.Returns(ConnectionId);
        _room.Guid.Returns(_roomGuid);
        _state.Room.Returns(_room);
        _state.Players.Returns(_playersInRoom);
        _players.Get(ConnectionId).Returns((IPlayer?)null);
        _context.ConnectionId.Returns(ConnectionId);
        _context.ConnectionAborted.Returns(CancellationToken.None);

        var clients = Substitute.For<IHubCallerClients<IGameHubSendEvents>>();
        clients.Group(_roomGuid.ToString()).Returns(_group);

        _queue.When(queue => queue.Enqueue(Arg.Any<Guid>(), Arg.Any<IPlayerCommand>()))
            .Do(call => _enqueued.Add((call.ArgAt<Guid>(0), call.ArgAt<IPlayerCommand>(1))));

        _hub = new GameHub(_players, _playerRooms, _rooms, Substitute.For<ITrackableIdGeneratorService>(), _gameStates, _queue, _logger,
            _tickets, _accountConnections, _views, _foodsTold, _snakesTold)
        {
            Context = _context,
            Clients = clients,
            Groups = Substitute.For<IGroupManager>()
        };
    }

    private readonly JoinTickets _tickets = new(TimeProvider.System);
    private readonly AccountConnections _accountConnections = new();
    private readonly PlayerViews _views = new();
    private readonly FoodsTold _foodsTold = new();
    private readonly SnakesTold _snakesTold = new();

    private sealed class HttpContextFeature : IHttpContextFeature
    {
        public HttpContext? HttpContext { get; set; }
    }

    /// <summary>The connection was opened at the hub address the player was given, with this query.</summary>
    private void ConnectedWithQuery(string query)
    {
        var features = new FeatureCollection();
        features.Set<IHttpContextFeature>(new HttpContextFeature { HttpContext = new DefaultHttpContext { Request = { QueryString = new QueryString(query) } } });
        _context.Features.Returns(features);
    }

    /// <summary>A room that takes the new player and can be drawn in a snapshot.</summary>
    private void RoomTakesNewPlayers()
    {
        _state.Foods.Returns(new Dictionary<Guid, IFood>());
        _state.Obstacles.Returns(new Dictionary<Guid, IObstacle>());
        _state.Strikes.Returns(new System.Collections.Concurrent.ConcurrentDictionary<Guid, Library.Commons.Game.Domain.Entities.WorldStrike>());
        _gameStates.GetGameState(Arg.Any<ITrackableId>()).Returns(_state);
        _gameStates.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs(_player);
        RoomLoopRunsCommandsImmediately();
    }

    [Fact]
    public async Task JoinRoom_WithTheJoinTicketOfAnAccount_PlaysAsTheAccountUnderItsDisplayName()
    {
        RoomTakesNewPlayers();
        var accountId = Guid.NewGuid();
        var ticket = _tickets.Issue(accountId, "Vini#09291", _roomGuid);
        ConnectedWithQuery($"?{JoinTicketQuery.Name}={ticket}");

        await _hub.JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "Someone#12345" });

        await _gameStates.Received(1).CreatePlayerInRoom(ConnectionId, "Vini#09291", _roomGuid, Arg.Any<CancellationToken>());
        _gameStates.Received(1).AttachAccount(_player, accountId);
        Assert.Equal(new[] { ConnectionId }, _accountConnections.Of(accountId));
    }

    [Fact]
    public async Task JoinRoom_WithoutATicket_IsAGuestWithItsNickname()
    {
        RoomTakesNewPlayers();
        ConnectedWithQuery(string.Empty);

        await _hub.JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "ana" });

        await _gameStates.Received(1).CreatePlayerInRoom(ConnectionId, "ana", _roomGuid, Arg.Any<CancellationToken>());
        _gameStates.DidNotReceiveWithAnyArgs().AttachAccount(default!, default);
    }

    [Fact]
    public async Task JoinRoom_ATicketAlreadyUsed_IsAGuest()
    {
        RoomTakesNewPlayers();
        var ticket = _tickets.Issue(Guid.NewGuid(), "Vini#09291", _roomGuid);
        _tickets.Redeem(ticket, _roomGuid);
        ConnectedWithQuery($"?{JoinTicketQuery.Name}={ticket}");

        await _hub.JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "ana" });

        await _gameStates.Received(1).CreatePlayerInRoom(ConnectionId, "ana", _roomGuid, Arg.Any<CancellationToken>());
        _gameStates.DidNotReceiveWithAnyArgs().AttachAccount(default!, default);
    }

    [Fact]
    public async Task OnDisconnectedAsync_ForgetsTheConnectionOfTheAccount()
    {
        var accountId = Guid.NewGuid();
        _accountConnections.Add(ConnectionId, accountId);

        await _hub.OnDisconnectedAsync(null);

        Assert.Empty(_accountConnections.Of(accountId));
    }

    private void PlayerIsInRoom()
    {
        _playersInRoom[_player.Guid] = _player;
        var roomId = Substitute.For<ITrackableId>();
        roomId.Guid.Returns(_roomGuid);
        _players.Get(ConnectionId).Returns(_player);
        _playerRooms.GetRoomTrackableId(_player).Returns(roomId);
        _rooms.GetRoom(roomId).Returns(_room);
        _gameStates.GetGameState(_room).Returns(_state);
    }

    /// <summary>Plays the part of the room loop: runs commands as soon as they are queued.</summary>
    private void RoomLoopRunsCommandsImmediately()
        => _queue.When(queue => queue.Enqueue(Arg.Any<Guid>(), Arg.Any<IPlayerCommand>()))
            .Do(call => _ = call.ArgAt<IPlayerCommand>(1).ExecuteAsync(new CommandContext(_state, _gameStates), CancellationToken.None));

    [Fact]
    public async Task OnDisconnectedAsync_PlayerInRoom_RemovesThePlayerAndSendsTheRoomNothing()
    {
        PlayerIsInRoom();
        RoomLoopRunsCommandsImmediately();

        await _hub.OnDisconnectedAsync(null);

        await _gameStates.Received(1).DisconnectPlayer(_room, _player);
        // A snake that left is not in the next snapshot: no client reads a list of who is in the room, and it was large.
        Assert.Empty(_group.ReceivedCalls());
    }

    [Fact]
    public async Task OnDisconnectedAsync_QueuesALeaveCommandForTheRoomOfThePlayer()
    {
        PlayerIsInRoom();
        RoomLoopRunsCommandsImmediately();

        await _hub.OnDisconnectedAsync(null);

        var (roomId, command) = Assert.Single(_enqueued);
        Assert.Equal(_roomGuid, roomId);
        Assert.IsType<LeaveCommand>(command);
    }

    [Fact]
    public async Task OnDisconnectedAsync_ConnectionAlreadyAborted_StillCompletesTheLeave()
    {
        PlayerIsInRoom();
        RoomLoopRunsCommandsImmediately();
        _context.ConnectionAborted.Returns(new CancellationToken(canceled: true));

        await _hub.OnDisconnectedAsync(null);

        await _gameStates.Received(1).DisconnectPlayer(_room, _player);
    }

    [Fact]
    public async Task OnDisconnectedAsync_UnknownConnection_DoesNothing()
    {
        await _hub.OnDisconnectedAsync(null);

        Assert.Empty(_enqueued);
        await _group.DidNotReceive().PlayerLefted(Arg.Any<PlayerLeftedEvent>());
    }

    [Fact]
    public async Task OnDisconnectedAsync_PlayerAlreadyRemoved_SaysNothing()
    {
        PlayerIsInRoom();
        _playersInRoom.Clear();
        RoomLoopRunsCommandsImmediately();

        await _hub.OnDisconnectedAsync(null);

        await _group.DidNotReceive().PlayerLefted(Arg.Any<PlayerLeftedEvent>());
    }

    [Fact]
    public async Task OnDisconnectedAsync_QueueFails_DoesNotThrowAndLogs()
    {
        PlayerIsInRoom();
        _queue.When(queue => queue.Enqueue(Arg.Any<Guid>(), Arg.Any<IPlayerCommand>())).Do(_ => throw new InvalidOperationException("boom"));

        await _hub.OnDisconnectedAsync(null);

        Assert.Contains(_logger.ReceivedCalls(), call => call.GetMethodInfo().Name == "Error");
    }

    [Fact]
    public async Task LeaveRoom_PlayerInRoom_RemovesThePlayer()
    {
        PlayerIsInRoom();
        RoomLoopRunsCommandsImmediately();

        await _hub.LeaveRoom(new LeaveRoomRequest());

        await _gameStates.Received(1).DisconnectPlayer(_room, _player);
    }

    [Fact]
    public async Task ChangeDirection_PlayerInRoom_QueuesTheCommand()
    {
        PlayerIsInRoom();

        await _hub.ChangeDirection(new ChangeDirectionRequest { Direction = Library.Commons.Game.Domain.Enums.Direction.Up });

        var (roomId, command) = Assert.Single(_enqueued);
        Assert.Equal(_roomGuid, roomId);
        Assert.IsType<ChangeDirectionCommand>(command);
    }

    [Fact]
    public async Task Shoot_PlayerInRoom_QueuesTheCommand()
    {
        PlayerIsInRoom();

        await _hub.Shoot(new ShootRequest());

        Assert.IsType<ShootCommand>(Assert.Single(_enqueued).Command);
    }

    [Fact]
    public async Task Steer_PlayerInRoom_QueuesTheCommand()
    {
        PlayerIsInRoom();

        await _hub.Steer(new SteerRequest(1.5));

        Assert.IsType<SteerCommand>(Assert.Single(_enqueued).Command);
    }

    [Fact]
    public async Task Boost_PlayerInRoom_QueuesTheCommand()
    {
        PlayerIsInRoom();

        await _hub.Boost(new BoostRequest(true));

        Assert.IsType<SetBoostCommand>(Assert.Single(_enqueued).Command);
    }

    [Fact]
    public async Task UseAbility_PlayerInRoom_QueuesTheCommand()
    {
        PlayerIsInRoom();

        await _hub.UseAbility(new UseAbilityRequest());

        Assert.IsType<UseAbilityCommand>(Assert.Single(_enqueued).Command);
    }

    [Fact]
    public async Task SetAutoAbilities_PlayerInRoom_QueuesTheCommand()
    {
        PlayerIsInRoom();

        await _hub.SetAutoAbilities(new AutoAbilitiesRequest(true));

        Assert.IsType<SetAutoAbilitiesCommand>(Assert.Single(_enqueued).Command);
    }

    [Fact]
    public async Task Abilities_WithoutAPlayer_QueueNothing()
    {
        await _hub.UseAbility(new UseAbilityRequest());
        await _hub.SetAutoAbilities(new AutoAbilitiesRequest(true));

        Assert.Empty(_enqueued);
    }

    [Fact]
    public async Task Controls_WithoutAPlayer_QueueNothing()
    {
        await _hub.ChangeDirection(new ChangeDirectionRequest());
        await _hub.Shoot(new ShootRequest());
        await _hub.Boost(new BoostRequest(true));
        await _hub.Steer(new SteerRequest(1.5));

        Assert.Empty(_enqueued);
    }

    [Fact]
    public async Task Ping_AnswersAtOnceWithoutTouchingTheGame()
    {
        await _hub.Ping();

        _queue.DidNotReceiveWithAnyArgs().Enqueue(default, default!);
    }

    [Fact]
    public async Task SetView_KeepsWhatTheScreenOfTheConnectionShows()
    {
        await _hub.SetView(new SetViewRequest(1200, 700));

        Assert.Equal(new ViewSize(1200, 700), _views.Of(ConnectionId));
        _queue.DidNotReceiveWithAnyArgs().Enqueue(default, default!);
    }

    [Fact]
    public async Task Disconnecting_ForgetsTheViewOfTheConnection()
    {
        await _hub.SetView(new SetViewRequest(1200, 700));

        await _hub.OnDisconnectedAsync(null);

        Assert.Null(_views.Of(ConnectionId));
    }

    [Fact]
    public async Task SetView_KeepsThatTheConnectionTakesFoodChanges()
    {
        await _hub.SetView(new SetViewRequest(1200, 700, FoodChanges: true));

        Assert.Equal(new ViewSize(1200, 700, FoodChanges: true), _views.Of(ConnectionId));
    }

    [Fact]
    public async Task SetView_KeepsThatTheConnectionKeepsWhatSeldomChangesOfASnake()
    {
        await _hub.SetView(new SetViewRequest(1200, 700, FoodChanges: true, SnakeChanges: true));

        Assert.Equal(new ViewSize(1200, 700, FoodChanges: true, SnakeChanges: true), _views.Of(ConnectionId));
    }

    [Fact]
    public async Task Disconnecting_ForgetsTheSnakesTheConnectionWasToldOf()
    {
        var snake = new SnapshotSnake { Guid = Guid.NewGuid(), Id = "other", Name = "Ana" };
        List<SnapshotSnake> Told() => _snakesTold.For(ConnectionId, [snake], new Dictionary<Guid, SnapshotSnake>(), owned: true);
        Told();
        Assert.True(SnakesTold.IsLean(Told().Single()));

        await _hub.OnDisconnectedAsync(null);

        Assert.Same(snake, Told().Single());
    }

    [Fact]
    public async Task Disconnecting_ForgetsTheFoodsTheConnectionWasToldOf()
    {
        var foods = new Dictionary<Guid, SnapshotFood>();
        for (var i = 0; i < 10; i++) foods[Guid.NewGuid()] = new SnapshotFood { X = i, Y = 1 };
        _foodsTold.News(ConnectionId, 1, () => foods, asChanges: true);

        await _hub.OnDisconnectedAsync(null);

        Assert.Equal(10, _foodsTold.News(ConnectionId, 1, () => foods, asChanges: true)!.Foods!.Count);
    }
}
