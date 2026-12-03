using Application.Game.Server.Entities.Configurations;
using Application.Game.Server.Hubs;
using Application.Game.Server.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Domain.Game.Rules;
using Domain.Game.Services;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Exceptions;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Application.Game.Server.Workers;

public class FoodGeneratorWorkerService : BackgroundService
{
    private readonly Serilog.ILogger _logger;
    private readonly IOptions<AppSettings> _appSettings;
    private readonly IHubContext<GameHub, IGameHubSendEvents> _gameHub;
    private readonly IPlayerRoomService _playerRoomService;
    private readonly IGameStateService _gameStateService;
    private readonly ITrackableIdGeneratorService _trackableIdGeneratorService;
    private readonly PrizeSpawner _prizeSpawner;
    private readonly PerkWorld _perkWorld;
    private readonly LiveSettings<FoodOptions> _food;

    /// <param name="food">The food rules in force, for how often rooms are given food; the defaults when left out.</param>
    public FoodGeneratorWorkerService(Serilog.ILogger logger, IOptions<AppSettings> appSettings, IHubContext<GameHub, IGameHubSendEvents> gameHub, IPlayerRoomService playerRoomService, IRoomsService roomsService, IPlayerService playerService, IGameStateService gameStateService, ITrackableIdGeneratorService trackableIdGeneratorService, PrizeSpawner prizeSpawner, PerkWorld perkWorld,
        LiveSettings<FoodOptions>? food = null)
    {
        _food = food ?? new LiveSettings<FoodOptions>(new FoodOptions());
        _prizeSpawner = prizeSpawner;
        _perkWorld = perkWorld;
        _logger = logger;
        _appSettings = appSettings;
        _gameHub = gameHub;
        _playerRoomService = playerRoomService;
        _gameStateService = gameStateService;
        _trackableIdGeneratorService = trackableIdGeneratorService;
    }

    /// <summary>
    /// Wakes when a pass is due (<see cref="FoodPassSchedule"/>): the world pass every second, the food pass every refill interval in force,
    /// both in the same pass when both are due, as with the default interval.
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var schedule = new FoodPassSchedule(clock.Elapsed);
        while (!stoppingToken.IsCancellationRequested)
        {
            _logger.Information("FoodGeneratorWorkerService running at: {time}", DateTimeOffset.Now);
            await Task.Delay(schedule.Wait(clock.Elapsed, RefillInterval), stoppingToken);
            var (world, food) = schedule.Due(clock.Elapsed, RefillInterval);
            if (!world && !food) continue;
            var rooms = _playerRoomService.GetRoomsPlayers();
            await Parallel.ForEachAsync(rooms, stoppingToken, (room, token) => ProcessRooms(room, world, food));
        }
    }

    private TimeSpan RefillInterval => TimeSpan.FromMilliseconds(_food.Current.RefillIntervalMilliseconds);

    private async ValueTask ProcessRooms(KeyValuePair<Guid, IList<IPlayer>> room, bool world, bool food)
    {
        try
        {
            await FeedRoom(room, world, food);
        }
        catch (RoomNotFoundException)
        {
            // The room was closed while this pass ran. One room going away must never stop the server.
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.Error(exception, "Could not generate food for room {RoomId}", room.Key);
        }
    }

    private async Task FeedRoom(KeyValuePair<Guid, IList<IPlayer>> room, bool world, bool food)
    {
        var gameState = _gameStateService.GetGameState(_trackableIdGeneratorService.Generate(room.Key));
        if (gameState is null) return;
        if (world)
        {
            _prizeSpawner.Update(gameState);
            _perkWorld.Update(gameState);
        }
        if (!food) return;
        if (gameState.Players.Count == 0)
        {
            gameState.Foods.Clear();
            return;
        }
        // A big room is given several a pass.
        var toAdd = _gameStateService.FoodsToGenerate(gameState);
        // Nobody is told here: the game loop tells each player of the foods of its view when they change.
        for (var added = 0; added < toAdd; added++) _gameStateService.GenerateFood(gameState.Room);
    }
}
