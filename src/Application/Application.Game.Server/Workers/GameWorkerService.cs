using System.Collections.Concurrent;
using Library.Commons.Game.Domain.Exceptions;
using System.Diagnostics;
using Application.Game.Server.Hubs;
using Application.Game.Server.Services;
using Domain.Game.Rules;
using Domain.Game.Services;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace Application.Game.Server.Workers;

/// <summary>
/// Schedules fixed simulation steps per room and sends snapshots. Game rules live in <see cref="RoomSimulation"/>.
/// </summary>
public class GameWorkerService : BackgroundService
{
    private const int MaxStepsPerFrame = 5;
    private const int SnapshotEveryTicks = 2;
    /// <summary>The foods a player is told of are those of its view on a grid this coarse, so they are not sent again with every step.</summary>
    private const double FoodCell = 240;
    /// <summary>
    /// How long a life that left is offered to the manager again before it is given up (a retry window of the HTTP call, in the background): not a
    /// rule of play. How long a kept life waits for its player is <c>keptLives.keepMinutes</c>.
    /// </summary>
    private static readonly TimeSpan KeepRetryWindow = TimeSpan.FromSeconds(10);

    private readonly Serilog.ILogger _logger;
    private readonly IHubContext<GameHub, IGameHubSendEvents> _gameHub;
    private readonly IPlayerRoomService _playerRoomService;
    private readonly IGameStateService _gameStateService;
    private readonly ITrackableIdGeneratorService _trackableIdGeneratorService;
    private readonly ITickRateService _tickRateService;
    private readonly RoomSimulation _roomSimulation;
    private readonly IRoomInputQueue _roomInputQueue;
    private readonly WorldEventRunner _worldEvents;
    private readonly TurretRunner _turrets;
    private readonly ZoneRunner _zones;
    private readonly FruitShowerRunner _fruitShowers;
    private readonly BountyRunner _bounties;
    private readonly MineFieldRunner _mines;
    private readonly SugarRushRunner _sugarRushes;
    private readonly MazeRunner _mazes;
    private readonly VaultRunner _vaults;
    private readonly BotRunner _bots;
    private readonly TimeProvider _time;
    private readonly PlayerViews _views;
    private readonly ConcurrentDictionary<Guid, FixedTimestepClock> _clocks = new();
    /// <summary>When each room last put the heads of its snakes for the minimap in a snapshot: about twice a second.</summary>
    private readonly MinimapGate _minimap = new();
    /// <summary>What each room last heard as its ranking, and what each player last heard as their score: said again only when it changes.</summary>
    /// <summary>The ranking each connection was last sent, as <see cref="RoomRanking.Signature"/> has it.</summary>
    private readonly ConcurrentDictionary<string, string> _lastRanking = new();
    private readonly ConcurrentDictionary<string, long> _lastScores = new();
    /// <summary>A snapshot goes to each player on its own, so a player on a slow link skips ahead instead of holding the room (and itself) back.</summary>
    private readonly LatestOnlySender<SnapshotEvent> _snapshots;
    /// <summary>The score and the ranking go the same way: a player behind only needs the newest.</summary>
    private readonly LatestOnlySender<long> _scores;
    /// <summary>The foods are not in every snapshot: a player is sent them when they differ from the ones it last heard of.</summary>
    private readonly LatestOnlySender<FoodsEvent> _foods;
    private readonly FoodsTold _foodsTold;
    /// <summary>What seldom changes of a snake is not in every snapshot either: a player that keeps it is sent it when it is new or changed.</summary>
    private readonly SnakesTold _snakesTold;
    private readonly LatestOnlySender<IList<IScore>> _rankings;
    /// <summary>The custom events of the rooms (docs/CUSTOM_EVENTS.md), and which of them each player was told the look of.</summary>
    private readonly CustomEventRunner? _customEvents;
    private readonly CustomEventsTold? _customEventsTold;
    /// <summary>Takes the lives of the snakes whose player did not come back in time to the manager (docs/GAME_DESIGN.md, 5c).</summary>
    private readonly Keeping.LifeKeeper? _keeper;
    /// <summary>The rule mechanics of the rooms (docs/RULE_MECHANICS.md): they answer the moments of the frame after the simulation steps.</summary>
    private readonly RuleRunner? _rules;

    public GameWorkerService(
        Serilog.ILogger logger,
        IHubContext<GameHub, IGameHubSendEvents> gameHub,
        IPlayerRoomService playerRoomService,
        IGameStateService gameStateService,
        ITrackableIdGeneratorService trackableIdGeneratorService,
        ITickRateService tickRateService,
        RoomSimulation roomSimulation,
        IRoomInputQueue roomInputQueue,
        WorldEventRunner worldEvents,
        TurretRunner turrets,
        ZoneRunner zones,
        FruitShowerRunner fruitShowers,
        BountyRunner bounties,
        MineFieldRunner mines,
        SugarRushRunner sugarRushes,
        MazeRunner mazes,
        VaultRunner vaults,
        BotRunner bots,
        TimeProvider time,
        PlayerViews views,
        FoodsTold foodsTold,
        SnakesTold snakesTold,
        CustomEventRunner? customEvents = null,
        CustomEventsTold? customEventsTold = null,
        Keeping.LifeKeeper? keeper = null,
        RuleRunner? rules = null)
    {
        _rules = rules;
        _keeper = keeper;
        _customEvents = customEvents;
        _customEventsTold = customEventsTold;
        ArgumentNullException.ThrowIfNull(snakesTold);
        _snakesTold = snakesTold;
        ArgumentNullException.ThrowIfNull(views);
        ArgumentNullException.ThrowIfNull(foodsTold);
        ArgumentNullException.ThrowIfNull(bots);
        _bots = bots;
        _views = views;
        _foodsTold = foodsTold;
        _snapshots = new LatestOnlySender<SnapshotEvent>(
            (connectionId, snapshot) => gameHub.Clients.Client(connectionId).Snapshot(snapshot),
            (connectionId, failure) => logger.Warning(failure, "Could not send a snapshot to {ConnectionId}", connectionId),
            SnakesTold.Merged);
        _scores = new LatestOnlySender<long>(
            (connectionId, score) => gameHub.Clients.Client(connectionId).PlayerScoreUpdated(score),
            (connectionId, failure) => logger.Warning(failure, "Could not send a score to {ConnectionId}", connectionId));
        _foods = new LatestOnlySender<FoodsEvent>(
            (connectionId, foods) => gameHub.Clients.Client(connectionId).FoodsUpdated(foods),
            (connectionId, failure) => logger.Warning(failure, "Could not send the foods to {ConnectionId}", connectionId),
            FoodsTold.Merged);
        _rankings = new LatestOnlySender<IList<IScore>>(
            (connectionId, ranking) => gameHub.Clients.Client(connectionId).ScoreUpdated(ranking),
            (connectionId, failure) => logger.Warning(failure, "Could not send the ranking to {ConnectionId}", connectionId));
        _fruitShowers = fruitShowers;
        _bounties = bounties;
        _mines = mines;
        _sugarRushes = sugarRushes;
        _mazes = mazes;
        _vaults = vaults;
        _worldEvents = worldEvents;
        _turrets = turrets;
        _zones = zones;
        _time = time;
        _roomInputQueue = roomInputQueue;
        _logger = logger;
        _gameHub = gameHub;
        _playerRoomService = playerRoomService;
        _gameStateService = gameStateService;
        _trackableIdGeneratorService = trackableIdGeneratorService;
        _tickRateService = tickRateService;
        _roomSimulation = roomSimulation;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_tickRateService.TickRate / 2);
        var stopwatch = Stopwatch.StartNew();
        var previous = TimeSpan.Zero;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var now = stopwatch.Elapsed;
            await RunFrameAsync(now - previous, stoppingToken);
            previous = now;
        }
    }

    private async Task RunFrameAsync(TimeSpan elapsed, CancellationToken cancellationToken)
    {
        var roomsWithPlayers = _playerRoomService.GetRoomsPlayers().Keys;
        var roomsWithPendingInput = _roomInputQueue.RoomsWithPendingCommands().ToHashSet();
        var activeRooms = roomsWithPlayers.Union(roomsWithPendingInput).ToArray();
        DiscardClocksOfClosedRooms(activeRooms);
        await Parallel.ForEachAsync(activeRooms, cancellationToken,
            (roomId, token) => ProcessRoomAsync(roomId, roomsWithPendingInput.Contains(roomId), elapsed, token));
    }

    private async ValueTask ProcessRoomAsync(Guid roomId, bool hasPendingInput, TimeSpan elapsed, CancellationToken cancellationToken)
    {
        try
        {
            var gameState = _gameStateService.GetGameState(_trackableIdGeneratorService.Generate(roomId));
            if (gameState is null || (gameState.Players.Count == 0 && !hasPendingInput)) return;
            var ticks = _clocks.GetOrAdd(roomId, CreateClock).Advance(elapsed);
            if (ticks.Count == 0) return;
            // Every frame, not once a second: the lightning warning is timed in fractions of a second, and the snakes it
            // kills are told and removed below, with the ones the simulation killed.
            var struck = _worldEvents.Update(gameState).Concat(_zones.Update(gameState)).ToList();
            _turrets.Update(gameState);
            _fruitShowers.Update(gameState);
            _bounties.Update(gameState);
            _mines.Update(gameState);
            _sugarRushes.Update(gameState);
            _mazes.Update(gameState);
            _vaults.Update(gameState);
            if (_customEvents is not null) struck.AddRange(_customEvents.Update(gameState));
            await _bots.UpdateAsync(gameState, cancellationToken);
            var (stepDied, departed) = await StepAsync(gameState, ticks, cancellationToken);
            var diedPlayers = stepDied.Concat(struck).ToList();
            // After the steps, so the moments of this frame are answered in it; what the effects kill is told and removed with the rest.
            if (_rules is not null) diedPlayers.AddRange(_rules.Update(gameState));
            KeepDeparted(departed);
            NotifyDamage(gameState);
            NotifyDied(diedPlayers);
            if (diedPlayers.Count > 0 || ticks.Any(tick => tick.BroadcastSnapshot))
                await BroadcastSnapshotAsync(roomId, gameState, SnapshotBuilder.GameMs(ticks[^1].Number, _tickRateService.TickRate));
            await RemoveDiedAsync(gameState, diedPlayers);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (RoomNotFoundException)
        {
            // Somebody spoke to a room that is gone (a page left open over a restart of the server): what it asked is dropped, once.
            var dropped = _roomInputQueue.Abandon(roomId);
            _logger.Warning("Room {RoomId} is gone: {Dropped} commands for it were dropped", roomId, dropped);
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "Error processing room {RoomId}", roomId);
        }
    }

    private async Task<(IReadOnlyList<IPlayer> Died, IReadOnlyList<Domain.Game.Keeping.Departure> Departed)> StepAsync(
        IGameState gameState, IReadOnlyList<SimulationTick> ticks, CancellationToken cancellationToken)
    {
        var diedPlayers = new List<IPlayer>();
        var departed = new List<Domain.Game.Keeping.Departure>();
        foreach (var _ in ticks)
        {
            var step = await _roomSimulation.StepAsync(gameState, cancellationToken);
            diedPlayers.AddRange(step.DiedPlayers);
            departed.AddRange(step.Departures);
        }
        return (diedPlayers, departed);
    }

    /// <summary>The snakes that left alive go into keeping at the manager, without holding the room's loop; what was told to their link is forgotten.</summary>
    private void KeepDeparted(IReadOnlyList<Domain.Game.Keeping.Departure> departed)
    {
        foreach (var departure in departed)
        {
            ForgetConnection(departure.Player.Id);
            if (_keeper is not { } keeper) continue;
            var connectionId = departure.Player.Id;
            var paused = departure.Reason == Domain.Game.Keeping.KeepReason.Paused;
            Detached.Run(async () =>
            {
                var kept = await keeper.DepositAsync(departure, KeepRetryWindow);
                // A player that stepped away is still there to be told; one whose link dropped is not.
                if (paused) await _gameHub.Clients.Client(connectionId).SteppedAway(new SteppedAwayEvent { Kept = kept });
            }, failure => _logger.Warning(failure, "Could not keep a life"));
        }
    }

    private void ForgetConnection(string connectionId)
    {
        _lastScores.TryRemove(connectionId, out _);
        _lastRanking.TryRemove(connectionId, out _);
        _foodsTold.Forget(connectionId);
        _snakesTold.Forget(connectionId);
        _customEventsTold?.Forget(connectionId);
    }

    private void NotifyDamage(IGameState gameState)
    {
        foreach (var notice in DamageNotices.Drain(gameState).Where(notice => !BotIdentity.IsBot(notice.ConnectionId)))
            Detached.Run(() => _gameHub.Clients.Client(notice.ConnectionId).DamageDealt(notice.Event), FailedToTell(notice.ConnectionId));
    }

    private Action<Exception> FailedToTell(string connectionId)
        => failure => _logger.Warning(failure, "Could not send an event to {ConnectionId}", connectionId);

    private void NotifyDied(IEnumerable<IPlayer> diedPlayers)
    {
        foreach (var player in diedPlayers.Where(IsPerson))
            Detached.Run(() => _gameHub.Clients.Client(player.Id).PlayerDied(new PlayerDiedEvent { Score = player.Score }), FailedToTell(player.Id));
    }

    private async Task BroadcastSnapshotAsync(Guid roomId, IGameState gameState, long gameMs)
    {
        SendRanking(gameState);
        SendPlayerScores(gameState);
        var snapshot = SnapshotBuilder.Build(gameState, _time.GetUtcNow(), includeFoods: false, gameMs);
        // The heads for the minimap: built once for the room, and only in about every fifteenth snapshot.
        if (_minimap.IsDue(roomId, gameMs)) snapshot = snapshot with { Mm = MinimapHeads.Of(gameState) };
        var lean = new Dictionary<Guid, SnapshotSnake>();
        foreach (var player in PeopleOf(gameState))
        {
            // Each player is sent its part of the room; one that never said what its screen shows is sent all of it.
            var view = _views.Of(player.Id);
            var area = ViewArea.Of(player, view, gameState.Room);
            SendFoodsThatChanged(gameState, player, area?.SnappedTo(FoodCell), view?.FoodChanges == true);
            TellCustomEvents(gameState, player.Id);
            var mine = area is { } seen ? SnapshotBuilder.ForViewer(snapshot, gameState, player, seen) : snapshot;
            if (view?.SnakeChanges == true) mine = WithoutWhatItHeard(player.Id, mine, lean, shared: ReferenceEquals(mine, snapshot));
            // Last, so the snapshot of the room it may still be is never changed: the tally is its own and goes to nobody else.
            mine = SnapshotBuilder.WithTally(mine, _gameStateService.TallyOf(player));
            // The countdown of a step away, on the player's own HUD only.
            if (_gameStateService is Domain.Game.Keeping.ILifeKeeper keeping && keeping.StepAwayLeft(player) is { } left)
                mine = mine with { Aw = (int)left.TotalMilliseconds };
            _snapshots.Send(player.Id, mine);
        }
    }

    /// <summary>The snapshot of a player with its snakes as <see cref="SnakesTold"/> has them for it. The snapshot of the room is never changed.</summary>
    private SnapshotEvent WithoutWhatItHeard(string connectionId, SnapshotEvent mine, Dictionary<Guid, SnapshotSnake> lean, bool shared)
    {
        var snakes = _snakesTold.For(connectionId, mine.Snakes, lean, owned: !shared);
        return shared ? mine with { Snakes = snakes } : mine;
    }

    /// <summary>The look of each custom event once, before the snapshot that first has it, and its end once it is gone.</summary>
    private void TellCustomEvents(IGameState gameState, string connectionId)
    {
        if (_customEventsTold is null) return;
        var (begun, ended) = _customEventsTold.NewsOf(connectionId, gameState);
        foreach (var end in ended) Detached.Run(() => _gameHub.Clients.Client(connectionId).EventEnd(end), FailedToTell(connectionId));
        foreach (var begin in begun) Detached.Run(() => _gameHub.Clients.Client(connectionId).EventBegin(begin), FailedToTell(connectionId));
    }

    private void SendFoodsThatChanged(IGameState gameState, IPlayer player, ViewArea? area, bool asChanges)
    {
        var news = _foodsTold.NewsOf(player.Id, gameState, area, asChanges);
        if (news is not null) _foods.Send(player.Id, news);
    }

    /// <summary>Each player is sent the biggest snakes with their places and its own row, when what it would see changed.</summary>
    private void SendRanking(IGameState gameState)
    {
        var ordered = RoomRanking.Ordered(gameState.Players.Values);
        foreach (var player in PeopleOf(gameState))
        {
            var ranking = RoomRanking.For(ordered, player);
            var signature = RoomRanking.Signature(ranking);
            if (_lastRanking.TryGetValue(player.Id, out var last) && last == signature) continue;
            _lastRanking[player.Id] = signature;
            _rankings.Send(player.Id, ranking);
        }
    }

    /// <summary>The players there is somebody to tell: a bot snake has no connection.</summary>
    private static IPlayer[] PeopleOf(IGameState gameState) => gameState.Players.Values.Where(IsPerson).ToArray();

    private static bool IsPerson(IPlayer player) => !BotIdentity.IsBot(player.Id);

    private void SendPlayerScores(IGameState gameState)
    {
        foreach (var player in PeopleOf(gameState))
        {
            if (_lastScores.TryGetValue(player.Id, out var last) && last == player.Score) continue;
            _lastScores[player.Id] = player.Score;
            _scores.Send(player.Id, player.Score);
        }
    }

    /// <summary>
    /// Removes the snakes that died, after they were told. Removing ends the life: the stats of a signed-in one are reported then, once
    /// (GameStateService.DisconnectPlayer).
    /// </summary>
    private async Task RemoveDiedAsync(IGameState gameState, IEnumerable<IPlayer> diedPlayers)
    {
        foreach (var player in diedPlayers)
        {
            _lastScores.TryRemove(player.Id, out _);
            _lastRanking.TryRemove(player.Id, out _);
            _foodsTold.Forget(player.Id);
            _snakesTold.Forget(player.Id);
            _customEventsTold?.Forget(player.Id);
            await _gameStateService.DisconnectPlayer(gameState.Room, player);
        }
    }

    private void DiscardClocksOfClosedRooms(IEnumerable<Guid> openRoomIds)
    {
        var open = openRoomIds.ToHashSet();
        foreach (var closedRoomId in _clocks.Keys.Where(id => !open.Contains(id)))
        {
            _clocks.TryRemove(closedRoomId, out _);
            _minimap.Forget(closedRoomId);
            _bots.Forget(closedRoomId);
            _rules?.Forget(closedRoomId);
        }
    }

    private FixedTimestepClock CreateClock(Guid roomId)
        => new(_tickRateService.TickRate, MaxStepsPerFrame, SnapshotEveryTicks);
}
