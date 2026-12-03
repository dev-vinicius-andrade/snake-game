using Application.Game.Server.Keeping;
using Application.Game.Server.Services;
using Domain.Game.Keeping;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Constants;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Entities.Hub.Requests;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Application.Game.Server.Hubs
{
    public class GameHub : Hub<IGameHubSendEvents>, IGameHubListenEvents
    {
        private readonly IPlayerService _playerService;
        private readonly IPlayerRoomService _playerRoomService;
        private readonly IRoomsService _roomsService;
        private readonly ITrackableIdGeneratorService _trackableIdGeneratorService;
        private readonly IGameStateService _gameStateService;
        private readonly IRoomInputQueue _roomInputQueue;
        private readonly Serilog.ILogger _logger;
        private readonly JoinTickets _joinTickets;
        private readonly AccountConnections _accountConnections;
        private readonly PlayerViews _views;
        private readonly FoodsTold _foodsTold;
        private readonly SnakesTold _snakesTold;
        private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(3);
        private readonly LifeKeeper? _keeper;
        private readonly Domain.Game.Settings.LiveSettings<LifeKeepingOptions>? _keeping;
        private readonly TimeProvider _time;

        public GameHub(IPlayerService playerService, IPlayerRoomService playerRoomService, IRoomsService roomsService, ITrackableIdGeneratorService trackableIdGeneratorService, IGameStateService gameStateService, IRoomInputQueue roomInputQueue, Serilog.ILogger logger,
            JoinTickets joinTickets, AccountConnections accountConnections, PlayerViews views, FoodsTold foodsTold, SnakesTold snakesTold,
            LifeKeeper? keeper = null, Domain.Game.Settings.LiveSettings<LifeKeepingOptions>? keeping = null, TimeProvider? time = null)
        {
            _keeper = keeper;
            _keeping = keeping;
            _time = time ?? TimeProvider.System;
            ArgumentNullException.ThrowIfNull(views);
            ArgumentNullException.ThrowIfNull(foodsTold);
            _views = views;
            _foodsTold = foodsTold;
            _snakesTold = snakesTold;
            ArgumentNullException.ThrowIfNull(joinTickets);
            ArgumentNullException.ThrowIfNull(accountConnections);
            _roomInputQueue = roomInputQueue;
            _logger = logger;
            _joinTickets = joinTickets;
            _accountConnections = accountConnections;
            _playerService = playerService;
            _playerRoomService = playerRoomService;
            _roomsService = roomsService;
            _trackableIdGeneratorService = trackableIdGeneratorService;
            _gameStateService = gameStateService;
        }

        public Hub Hub => this;

        public async Task JoinRoom(JoinRoomRequest request)
        {
            if(!request.PlayerTrackableId.HasValue) 
                await JoinAsNewPlayer(request);
            else
                await JoinAsExistingPlayer(request.RoomId,request.PlayerTrackableId.Value, KeptLifeRules.HashKey(request.KeepKey));
        }

        /// <summary>
        /// A page whose link dropped takes its snake over again: with the key it joined with (docs/GAME_DESIGN.md, 5c). When there is no snake to take
        /// (it left into keeping, died, or the key does not match) the page is told, and joins afresh through the manager.
        /// </summary>
        private async Task JoinAsExistingPlayer(Guid roomId, Guid playerId, string? keyHash)
        {
            var roomTrackableId = _trackableIdGeneratorService.Generate(roomId);
            var playerTrackableId = _trackableIdGeneratorService.Generate(playerId);
            ReconnectedPlayer? result;
            try
            {
                result = await RunInRoomAsync(roomId,
                    new ReconnectPlayerCommand(roomTrackableId, playerTrackableId, Context.ConnectionId, keyHash), Context.ConnectionAborted);
            }
            catch (Exception failure) when (failure is OperationCanceledException or TimeoutException)
            {
                result = null;
            }
            if (result is null)
            {
                await Clients.Caller.NotInRoom(new NotInRoomEvent());
                return;
            }
            await WelcomeBackAsync(roomId, result);
        }

        private async Task WelcomeBackAsync(Guid roomId, ReconnectedPlayer result)
        {
            var roomTrackableId = _trackableIdGeneratorService.Generate(roomId);
            RememberAccount(result.Player.AccountId);
            await Groups.RemoveFromGroupAsync(result.OldConnectionId, roomId.ToString(),
                Context.ConnectionAborted);
            var gameState = _gameStateService.GetGameState(roomTrackableId);
            if(gameState == null) return;
            await Groups.AddToGroupAsync(Context.ConnectionId, gameState.Room.Guid.ToString(), Context.ConnectionAborted);
            await Clients.Client(Context.ConnectionId)
                .RoomDetailsUpdated(new() { Width = gameState.Room.Width, Height = gameState.Room.Height });
            await SendFirstSnapshotAsync(gameState);
        }

        /// <summary>
        /// The room as it is, to the player that just came in and to nobody else: the others get theirs from the game loop within a
        /// moment, cut to what they see. Who is in the room is in the snapshots, so no list of players is sent on a join or a leave:
        /// in a full room that list was tens of kilobytes to every player, and no client read it.
        /// </summary>
        private Task SendFirstSnapshotAsync(IGameState gameState)
            => Clients.Client(Context.ConnectionId).Snapshot(SnapshotBuilder.Build(gameState, includeFoods: false) with { Mm = MinimapHeads.Of(gameState) });

        /// <summary>
        /// A signed-in player shows the join ticket it was given in the hub address: it plays as its account, under its display name,
        /// whatever nickname it sent. Without a valid ticket it is a guest with its nickname.
        /// </summary>
        private async Task JoinAsNewPlayer(JoinRoomRequest request)
        {
            var account = _joinTickets.Redeem(JoinTicket(), request.RoomId);
            var keyHash = KeptLifeRules.HashKey(request.KeepKey);
            var owner = _keeper is null ? null : KeptLifeRules.OwnerOf(account?.AccountId, keyHash);
            // Back before the grace ran out: the same snake, where it is (docs/GAME_DESIGN.md, 5c).
            if (owner is not null && await RunInRoomAsync(request.RoomId, new TakeOverCoastingCommand(owner, Context.ConnectionId, keyHash), Context.ConnectionAborted) is { } coasting)
            {
                await WelcomeBackAsync(request.RoomId, coasting);
                return;
            }
            var origin = _roomsService.GetRoom(_trackableIdGeneratorService.Generate(request.RoomId)) is { } room ? KeptLifeRules.OriginOf(room) : null;
            var life = owner is not null && origin is not null ? await _keeper!.TakeAsync(owner, origin, Context.ConnectionAborted) : null;
            IPlayer? player;
            try
            {
                player = await RunInRoomAsync(request.RoomId,
                    new JoinNewPlayerCommand(Context.ConnectionId, account?.DisplayName ?? request.Nickname, request.RoomId, account?.AccountId, account?.Look, account?.Skills,
                        life, keyHash),
                    Context.ConnectionAborted);
            }
            catch when (life is not null)
            {
                await _keeper!.PutBackAsync(owner!, origin!, life, account?.AccountId);
                throw;
            }
            if (player is null)
            {
                if (life is not null) await _keeper!.PutBackAsync(owner!, origin!, life, account?.AccountId);
                return;
            }
            RememberAccount(account?.AccountId);

            var gameState = _gameStateService.GetGameState(_trackableIdGeneratorService.Generate(request.RoomId));

            await Groups.AddToGroupAsync(Context.ConnectionId, gameState.Room.Guid.ToString(), Context.ConnectionAborted);
            await Clients.Client(Context.ConnectionId)
                .RoomDetailsUpdated(new() { Width = gameState.Room.Width, Height = gameState.Room.Height });
            if (life is not null)
                await Clients.Client(Context.ConnectionId).LifeResumed(new LifeResumedEvent { Score = player.Score, Perks = player.Perks.Count });
            // Without the foods: each player is told of the foods of its own view by the game loop.
            await SendFirstSnapshotAsync(gameState);
        }

        private string? JoinTicket() => Context.GetHttpContext()?.Request.Query[JoinTicketQuery.Name].ToString();

        private void RememberAccount(Guid? accountId)
        {
            if (accountId is Guid account)
                _accountConnections.Add(Context.ConnectionId, account);
        }

        public Task ChangeDirection(ChangeDirectionRequest request)
        {
            var (_, _, room) = GetConnectionData();
            if (room is not null)
                _roomInputQueue.Enqueue(room.Guid, new ChangeDirectionCommand(Context.ConnectionId, request.Direction));
            return Task.CompletedTask;
        }

        public Task LeaveRoom(LeaveRoomRequest request) => LeaveCurrentRoomAsync(Context.ConnectionAborted);

        private async Task LeaveCurrentRoomAsync(CancellationToken cancellationToken)
        {
            var (_, gameState, room) = GetConnectionData();
            if (gameState is null || room is null) return;
            // A connection that joins again starts with no foods on its screen.
            _foodsTold.Forget(Context.ConnectionId);
            _snakesTold.Forget(Context.ConnectionId);
            // Nobody is told: a snake that left is not in the next snapshot.
            await RunInRoomAsync(room.Guid, new LeaveCommand(Context.ConnectionId), cancellationToken);
        }

        /// <summary>
        /// The link dropped (docs/GAME_DESIGN.md, 5c): the snake stays in the world for the grace, going straight on, as hittable as any other. Pulling the
        /// plug to escape a death under way does not save it; coming back in time takes it over again.
        /// </summary>
        private async Task DropCurrentConnectionAsync(TimeSpan grace)
        {
            var (_, gameState, room) = GetConnectionData();
            if (gameState is null || room is null) return;
            await RunInRoomAsync(room.Guid, new DropConnectionCommand(Context.ConnectionId, _time.GetUtcNow() + grace), CancellationToken.None);
        }

        /// <summary>
        /// The player asks to step away (docs/GAME_DESIGN.md, 5d). The snake stays in the world for the countdown, then leaves with its life kept for a day.
        /// Refused while wanted, a few minutes after the last return, when the life cannot be kept, and when its owner already has a life waiting.
        /// </summary>
        public async Task<StepAwayResponse> StepAway()
        {
            var (player, gameState, room) = GetConnectionData();
            if (_keeper is null || _keeping is null || player is null || gameState is null || room is null) return Refused(StepAwayAnswer.NotPlaying);
            if ((_gameStateService as ILifeKeeper)?.OwnerOf(player) is { } owner && await _keeper.WaitingAsync(owner, Context.ConnectionAborted))
                return Refused(StepAwayAnswer.AlreadyKept);
            var keeping = _keeping.Current;
            var stepping = await RunInRoomAsync(room.Guid,
                new StepAwayCommand(Context.ConnectionId, _time.GetUtcNow() + keeping.StepAwayCountdown(), keeping.PauseCooldown()), Context.ConnectionAborted);
            return stepping.Answer == StepAwayAnswer.Started
                ? new StepAwayResponse { Started = true, Seconds = Math.Round(stepping.Left?.TotalSeconds ?? 0, 1) }
                : Refused(stepping.Answer);
        }

        private static StepAwayResponse Refused(StepAwayAnswer answer)
            => new() { Started = false, Reason = char.ToLowerInvariant(answer.ToString()[0]) + answer.ToString()[1..] };

        /// <summary>Calls a step away off: the snake plays on.</summary>
        public async Task CancelStepAway()
        {
            var (_, _, room) = GetConnectionData();
            if (room is not null) await RunInRoomAsync(room.Guid, new CancelStepAwayCommand(Context.ConnectionId), Context.ConnectionAborted);
        }

        public Task Steer(SteerRequest request)
        {
            var (_, _, room) = GetConnectionData();
            if (room is not null)
                _roomInputQueue.Enqueue(room.Guid, new SteerCommand(Context.ConnectionId, request.Angle));
            return Task.CompletedTask;
        }

        public Task SetView(SetViewRequest request)
        {
            _views.Set(Context.ConnectionId, request.Width, request.Height, request.FoodChanges, request.SnakeChanges);
            return Task.CompletedTask;
        }

        public Task Boost(BoostRequest request)
        {
            var (_, _, room) = GetConnectionData();
            if (room is not null)
                _roomInputQueue.Enqueue(room.Guid, new SetBoostCommand(Context.ConnectionId, request.Active));
            return Task.CompletedTask;
        }

        public Task UseAbility(UseAbilityRequest request)
        {
            var (_, _, room) = GetConnectionData();
            if (room is not null)
                _roomInputQueue.Enqueue(room.Guid, new UseAbilityCommand(Context.ConnectionId));
            return Task.CompletedTask;
        }

        public Task SetAutoAbilities(AutoAbilitiesRequest request)
        {
            var (_, _, room) = GetConnectionData();
            if (room is not null)
                _roomInputQueue.Enqueue(room.Guid, new SetAutoAbilitiesCommand(Context.ConnectionId, request.Active));
            return Task.CompletedTask;
        }

        public Task Ping() => Task.CompletedTask;

        public Task Shoot(ShootRequest request)
        {
            var (_, _, room) = GetConnectionData();
            if (room is not null)
                _roomInputQueue.Enqueue(room.Guid, new ShootCommand(Context.ConnectionId));
            return Task.CompletedTask;
        }

        private async Task<T> RunInRoomAsync<T>(Guid roomId, PlayerCommand<T> command, CancellationToken cancellationToken)
        {
            _roomInputQueue.Enqueue(roomId, command);
            return await command.Completion.WaitAsync(CommandTimeout, cancellationToken);
        }

        private (IPlayer? player, IGameState? gameState, IRoom? room) GetConnectionData()
        {
            var player = _playerService.Get(Context.ConnectionId);
            if (player is null)
                return (null,null,null);
            var trackableRoomId = _playerRoomService.GetRoomTrackableId(player);

            if (trackableRoomId is null)
                return (player, null,null);
            var room = _roomsService.GetRoom(trackableRoomId);
            if (room is null)
                return (player, null,null);
            var gameState = _gameStateService.GetGameState(room);
            if (gameState is null)
                return (player, null,room);
            return (player, gameState,room);
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            try
            {
                // The connection is already aborted, so the leave must not be tied to its cancellation token.
                if (_keeping?.Current.Grace() is { } grace && grace > TimeSpan.Zero) await DropCurrentConnectionAsync(grace);
                else await LeaveCurrentRoomAsync(CancellationToken.None);
            }
            catch (Exception failure)
            {
                _logger.Error(failure, "Could not remove the player of connection {ConnectionId} on disconnect", Context.ConnectionId);
            }
            _accountConnections.Remove(Context.ConnectionId);
            _views.Remove(Context.ConnectionId);
            _foodsTold.Forget(Context.ConnectionId);
            _snakesTold.Forget(Context.ConnectionId);
            await base.OnDisconnectedAsync(exception);
        }
    }
}
