using Application.Game.Server.Hubs;
using Application.Game.Server.Keeping;
using Application.Game.Server.Services;
using Domain.Game.Keeping;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Entities.Hub.Requests;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>Keeping lives at the game server (docs/GAME_DESIGN.md, 5c): the hub, the hand-over to the manager and the stop of the server.</summary>
public sealed class LifeKeepingTests
{
    private const string ConnectionId = "c1";
    private const string Key = "Abc_def-0123456789ABCDEFGHIJKLMNOPQRSTUVWXY";

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    }

    private readonly TimeProvider _time = new FixedClock();
    private readonly IPlayerService _players = Substitute.For<IPlayerService>();
    private readonly IPlayerRoomService _playerRooms = Substitute.For<IPlayerRoomService>();
    private readonly IRoomsService _rooms = Substitute.For<IRoomsService>();
    private IGameStateService _gameStates = Substitute.For<IGameStateService>();
    private readonly IRoomInputQueue _queue = Substitute.For<IRoomInputQueue>();
    private readonly HubCallerContext _context = Substitute.For<HubCallerContext>();
    private readonly IGameHubSendEvents _caller = Substitute.For<IGameHubSendEvents>();
    private readonly IKeptLivesClient _client = Substitute.For<IKeptLivesClient>();
    private readonly IStatsReporter _stats = Substitute.For<IStatsReporter>();
    private readonly List<IPlayerCommand> _enqueued = [];
    private readonly IGameState _state = Substitute.For<IGameState>();
    private readonly IRoom _room = Substitute.For<IRoom>();
    private readonly IPlayer _player = Substitute.For<IPlayer>();
    private readonly Guid _roomGuid = Guid.NewGuid();
    private readonly LifeKeeper _keeper;

    public LifeKeepingTests()
    {
        _keeper = new LifeKeeper(_client, _time, _stats);
        var playerGuid = Guid.NewGuid();
        _player.Guid.Returns(playerGuid);
        _player.Id.Returns(ConnectionId);
        _player.Perks.Returns(new List<string> { "a", "b", "c" });
        _player.Score.Returns(240);
        _room.Guid.Returns(_roomGuid);
        _state.Room.Returns(_room);
        _state.Players.Returns(new Dictionary<Guid, IPlayer> { [playerGuid] = _player });
        _state.Foods.Returns(new Dictionary<Guid, IFood>());
        _state.Obstacles.Returns(new Dictionary<Guid, IObstacle>());
        _state.Strikes.Returns(new System.Collections.Concurrent.ConcurrentDictionary<Guid, WorldStrike>());
        _context.ConnectionId.Returns(ConnectionId);
        _context.ConnectionAborted.Returns(CancellationToken.None);
        var features = new FeatureCollection();
        features.Set<IHttpContextFeature>(new HttpContextFeature { HttpContext = new DefaultHttpContext() });
        _context.Features.Returns(features);
        _rooms.GetRoom(Arg.Any<ITrackableId>()).Returns(_room);
        _gameStates.GetGameState(Arg.Any<ITrackableId>()).Returns(_state);
        _gameStates.GetGameState(Arg.Any<IRoom>()).Returns(_state);
        _gameStates.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs(_player);
        _queue.When(queue => queue.Enqueue(Arg.Any<Guid>(), Arg.Any<IPlayerCommand>())).Do(call =>
        {
            var command = call.ArgAt<IPlayerCommand>(1);
            _enqueued.Add(command);
            _ = command.ExecuteAsync(new CommandContext(_state, _gameStates), CancellationToken.None);
        });
    }

    private sealed class HttpContextFeature : IHttpContextFeature
    {
        public HttpContext? HttpContext { get; set; }
    }

    private GameHub Hub(int graceSeconds = 10) => Hub(new LifeKeepingOptions { GraceSeconds = graceSeconds });

    private GameHub Hub(Domain.Game.Settings.LiveSettings<LifeKeepingOptions> keeping)
    {
        var clients = Substitute.For<IHubCallerClients<IGameHubSendEvents>>();
        clients.Client(ConnectionId).Returns(_caller);
        clients.Caller.Returns(_caller);
        return new GameHub(_players, _playerRooms, _rooms, Ids(), _gameStates, _queue, Substitute.For<Serilog.ILogger>(),
            new JoinTickets(_time), new AccountConnections(), new PlayerViews(), new FoodsTold(), new SnakesTold(), _keeper,
            keeping, _time)
        {
            Context = _context, Clients = clients, Groups = Substitute.For<IGroupManager>(),
        };
    }

    private static ITrackableIdGeneratorService Ids()
    {
        var ids = Substitute.For<ITrackableIdGeneratorService>();
        ids.Generate(Arg.Any<Guid>()).Returns(call =>
        {
            var id = Substitute.For<ITrackableId>();
            id.Guid.Returns(call.Arg<Guid>());
            return id;
        });
        return ids;
    }

    private void PlayerIsInRoom()
    {
        var roomId = Substitute.For<ITrackableId>();
        roomId.Guid.Returns(_roomGuid);
        _players.Get(ConnectionId).Returns(_player);
        _playerRooms.GetRoomTrackableId(_player).Returns(roomId);
        _rooms.GetRoom(roomId).Returns(_room);
    }

    private static string Device => "d:" + KeptLifeRules.HashKey(Key);

    [Fact]
    public async Task ADroppedLink_LeavesTheSnakeInTheWorldForTheGrace_NotRemovedAtOnce()
    {
        PlayerIsInRoom();

        await Hub().OnDisconnectedAsync(null);

        Assert.IsType<DropConnectionCommand>(Assert.Single(_enqueued));
    }

    [Fact]
    public async Task WithNoGrace_ADroppedLink_RemovesTheSnakeAsBefore()
    {
        PlayerIsInRoom();

        await Hub(graceSeconds: 0).OnDisconnectedAsync(null);

        Assert.IsType<LeaveCommand>(Assert.Single(_enqueued));
    }

    [Fact]
    public async Task TheGraceSetInTheGameplayConfig_IsTheOneTheNextDroppedLinkGets()
    {
        PlayerIsInRoom();
        var keeping = new Domain.Game.Settings.LiveSettings<LifeKeepingOptions>(new LifeKeepingOptions());
        var applier = new GameplayApplier(new Domain.Game.Rules.PerkRules(new Domain.Game.Rules.PerkOptions()), new Domain.Game.Rules.PrizeRules(new Domain.Game.Rules.PrizeOptions()),
            new Domain.Game.Rules.RoomLifetimeSettings(), new Domain.Game.Rules.WorldEventRules(new Domain.Game.Rules.WorldEventOptions()), keptLives: keeping);
        var config = Domain.Game.Settings.GameSettings.Apply(new Domain.Game.Rules.GameplayConfig(), [new Domain.Game.Settings.SettingChange("keptLives.graceSeconds", 0)]);

        Assert.True(applier.Apply(System.Text.Json.JsonSerializer.Serialize(new Domain.Game.Rules.GameplayDocument("r1", config), Domain.Game.Rules.GameplayConfig.Json)));
        await Hub(keeping).OnDisconnectedAsync(null);

        Assert.Equal(0, keeping.Current.GraceSeconds);
        Assert.IsType<LeaveCommand>(Assert.Single(_enqueued));
    }

    [Fact]
    public async Task LeavingOnPurpose_EndsTheLife_NothingKept()
    {
        PlayerIsInRoom();

        await Hub().LeaveRoom(new LeaveRoomRequest());

        Assert.IsType<LeaveCommand>(Assert.Single(_enqueued));
        await _client.DidNotReceiveWithAnyArgs().KeepAsync(default!);
    }

    [Fact]
    public async Task JoiningWithAKeptLife_GivesItBack_AndSaysSoBeforeTheFirstSnapshot()
    {
        _client.TakeAsync(Device, KeptLifeRules.OpenOrigin).Returns(KeptLifeCodec.Write(new KeptLife { Score = 240 }));

        await Hub().JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "ana", KeepKey = Key });

        var join = Assert.IsType<JoinNewPlayerCommand>(_enqueued.Last());
        await _caller.Received(1).LifeResumed(Arg.Is<LifeResumedEvent>(resumed => resumed.Score == 240 && resumed.Perks == 3));
    }

    [Fact]
    public async Task JoiningWithNoKeptLife_StartsFresh_AndSaysNothing()
    {
        await Hub().JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "ana", KeepKey = Key });

        await _caller.DidNotReceiveWithAnyArgs().LifeResumed(default!);
        await _caller.ReceivedWithAnyArgs(1).Snapshot(default!);
    }

    [Fact]
    public async Task AKeptLifeThisBuildCannotRead_IsDropped_AndThePlayerStartsFresh()
    {
        _client.TakeAsync(Device, KeptLifeRules.OpenOrigin).Returns("{\"version\":99}");

        await Hub().JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "ana", KeepKey = Key });

        await _caller.DidNotReceiveWithAnyArgs().LifeResumed(default!);
    }

    [Fact]
    public async Task ALifeTakenForAJoinThatFailed_GoesBackIntoKeeping()
    {
        _client.TakeAsync(Device, KeptLifeRules.OpenOrigin).Returns(KeptLifeCodec.Write(new KeptLife { Score = 240 }));
        _gameStates.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs((IPlayer?)null);

        await Hub().JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "ana", KeepKey = Key });

        await _client.Received(1).KeepAsync(Arg.Is<KeptLifeBody>(body => body.Owner == Device && body.Document.Contains("240")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASurvivalRoom_TakesNoKeptLife()
    {
        _room.Gameplay.Returns(new RoomGameplay { Mode = GameMode.Survival });

        await Hub().JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "ana", KeepKey = Key });

        await _client.DidNotReceiveWithAnyArgs().TakeAsync(default!, default!);
    }

    [Fact]
    public async Task AnOlderPageWithNoKey_JoinsAsToday()
    {
        await Hub().JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "ana" });

        await _client.DidNotReceiveWithAnyArgs().TakeAsync(default!, default!);
        await _caller.ReceivedWithAnyArgs(1).Snapshot(default!);
    }

    [Fact]
    public async Task TakingASnakeOverThatIsNotThere_TellsThePageToJoinAfresh()
    {
        await Hub().JoinRoom(new JoinRoomRequest { RoomId = _roomGuid, Nickname = "ana", PlayerTrackableId = Guid.NewGuid(), KeepKey = Key });

        await _caller.ReceivedWithAnyArgs(1).NotInRoom(default!);
    }

    private static Departure DepartureOf(IPlayer player, Guid? account = null)
        => new(player, new KeptLife { Score = 50 }, account is null ? Device : KeptLifeRules.OwnerOf(account, null)!, KeptLifeRules.OpenOrigin, account,
            account is null ? null : new LifeStatsReport(Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = 1 }, new Dictionary<string, long>()));

    [Fact]
    public async Task ALifeTheManagerCannotKeep_EndsAsALifeThatLeft_ItsStatsReportedOnce()
    {
        var account = Guid.NewGuid();
        _client.KeepAsync(default!).ReturnsForAnyArgs(false);

        var kept = await _keeper.DepositAsync(DepartureOf(_player, account));

        Assert.False(kept);
        _stats.Received(1).Report(account, Arg.Any<LifeStatsReport>());
    }

    [Fact]
    public async Task AKeptLife_SendsNoStats_TheManagerHoldsItsReport()
    {
        var account = Guid.NewGuid();
        _client.KeepAsync(default!).ReturnsForAnyArgs(true);

        Assert.True(await _keeper.DepositAsync(DepartureOf(_player, account)));

        _stats.DidNotReceiveWithAnyArgs().Report(default, default!);
        await _client.Received(1).KeepAsync(Arg.Is<KeptLifeBody>(body => body.AccountId == account && body.AbandonReport != null && body.Kind == "dropped"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WhenTheServerStops_EveryPersonsLifeIsKept_AndEachPlayerIsTold()
    {
        var hub = Substitute.For<IHubContext<GameHub, IGameHubSendEvents>>();
        hub.Clients.Client(ConnectionId).Returns(_caller);
        _playerRooms.GetRoomsPlayers().Returns(new Dictionary<Guid, IList<IPlayer>> { [_roomGuid] = [_player] });
        var departure = DepartureOf(_player) with { Reason = KeepReason.Restart };
        var keeping = Substitute.For<IGameStateService, ILifeKeeper>();
        ((ILifeKeeper)keeping).Depart(_state, _player, KeepReason.Restart).Returns(departure);
        _player.IsAlive.Returns(true);
        var queue = Substitute.For<IRoomInputQueue>();
        queue.When(q => q.Enqueue(Arg.Any<Guid>(), Arg.Any<IPlayerCommand>()))
            .Do(call => _ = call.ArgAt<IPlayerCommand>(1).ExecuteAsync(new CommandContext(_state, keeping), CancellationToken.None));
        _client.KeepAsync(default!).ReturnsForAnyArgs(true);

        await new KeepLivesOnShutdown(_playerRooms, queue, _keeper, hub, Substitute.For<Serilog.ILogger>()).StopAsync(CancellationToken.None);

        await _client.Received(1).KeepAsync(Arg.Is<KeptLifeBody>(body => body.Kind == "restart"), Arg.Any<CancellationToken>());
        await _caller.Received(1).ServerRestarting(Arg.Is<ServerRestartingEvent>(told => told.Kept));
    }

    /// <summary>A game state that keeps lives, as the real one does, with the player in its room.</summary>
    private ILifeKeeper KeepingGameState()
    {
        var keeping = Substitute.For<IGameStateService, ILifeKeeper>();
        keeping.GetGameState(Arg.Any<IRoom>()).Returns(_state);
        _gameStates = keeping;
        PlayerIsInRoom();
        ((ILifeKeeper)keeping).OwnerOf(_player).Returns(Device);
        return (ILifeKeeper)keeping;
    }

    [Fact]
    public async Task SteppingAway_StartsTheCountdown_AndSaysHowLong()
    {
        var keeper = KeepingGameState();
        keeper.StepAway(_state, _player, default, default).ReturnsForAnyArgs(StepAwayAnswer.Started);
        keeper.StepAwayLeft(_player).Returns(TimeSpan.FromSeconds(10));

        var answer = await Hub().StepAway();

        Assert.Equal(new StepAwayResponse { Started = true, Seconds = 10 }, answer);
        keeper.Received(1).StepAway(_state, _player, _time.GetUtcNow().AddSeconds(10), TimeSpan.FromMinutes(3));
    }

    [Fact]
    public async Task SteppingAway_IsRefusedWithAPlainReason_WhileWanted()
    {
        var keeper = KeepingGameState();
        keeper.StepAway(_state, _player, default, default).ReturnsForAnyArgs(StepAwayAnswer.Wanted);

        var answer = await Hub().StepAway();

        Assert.Equal(new StepAwayResponse { Started = false, Reason = "wanted" }, answer);
    }

    [Fact]
    public async Task SteppingAway_WithALifeAlreadyWaiting_IsRefused_NothingReplacedSilently()
    {
        var keeper = KeepingGameState();
        _client.WaitingAsync(Device).Returns(true);

        var answer = await Hub().StepAway();

        Assert.Equal("alreadyKept", answer.Reason);
        keeper.DidNotReceiveWithAnyArgs().StepAway(default!, default!, default, default);
    }

    [Fact]
    public async Task CallingTheStepAwayOff_LetsTheSnakePlayOn()
    {
        var keeper = KeepingGameState();

        await Hub().CancelStepAway();

        keeper.Received(1).CancelStepAway(_player);
    }
}