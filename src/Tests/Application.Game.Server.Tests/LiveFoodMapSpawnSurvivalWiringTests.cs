using System.Text.Json;
using Application.Game.Server.Services;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>
/// The food, map, spawn and survival groups of the gameplay config reach the running game: a revision the applier takes changes the next food,
/// the next room's map, the next birth and the next survival life, on the services the server wires up (docs/research/CONFIG_ENGINE.md, phase 4).
/// </summary>
public sealed class LiveFoodMapSpawnSurvivalWiringTests
{
    private static ServiceProvider Provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddGameServices(worldEventOptions: new WorldEventOptions { Enabled = false }, botOptions: new BotOptions { Enabled = false });
        services.AddGameState();
        services.AddRooms();
        services.AddPlayers();
        services.AddPlayerRooms();
        services.AddSingleton(Substitute.For<IManagementApiService>());
        services.Configure<ServerConfiguration>(server => server.RoomsConfiguration = new RoomsConfiguration
        {
            MaxRooms = 5, MaxPlayersPerRoom = 10, MaxFoods = 450, Width = 5760, Height = 3240
        });
        services.Configure<SnakeConfiguration>(snake => (snake.Speed, snake.HeadSize, snake.InitialSnakeSize) = (15, 15, 5));
        return services.BuildServiceProvider();
    }

    private static GameplayApplier ApplierOf(IServiceProvider provider) => new(
        provider.GetRequiredService<PerkRules>(), provider.GetRequiredService<PrizeRules>(), provider.GetRequiredService<RoomLifetimeSettings>(),
        provider.GetRequiredService<WorldEventRules>(),
        food: provider.GetRequiredService<LiveSettings<FoodOptions>>(), roomMap: provider.GetRequiredService<LiveSettings<RoomMapOptions>>(),
        spawn: provider.GetRequiredService<LiveSettings<SpawnOptions>>(), survival: provider.GetRequiredService<LiveSettings<SurvivalOptions>>());

    private static void Change(IServiceProvider provider, params (string Key, object Value)[] changes)
    {
        var config = GameSettings.Apply(new GameplayConfig(), changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());
        Assert.True(ApplierOf(provider).Apply(JsonSerializer.Serialize(new GameplayDocument("r1", config), GameplayConfig.Json)));
    }

    [Fact]
    public void AFoodValueChangedInTheConfig_IsTheValueOfTheNextFoodTheRoomGrows()
    {
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        Assert.Equal(1, games.GenerateFood(room).Value);

        Change(provider, ("food.foodValue", 4));

        Assert.Equal(4, games.GenerateFood(room).Value);
    }

    [Fact]
    public async Task ARefillChangedInTheConfig_IsHowManyFoodsTheNextPassGives()
    {
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        await games.CreatePlayerInRoom("conn-a", "a", room.Guid);
        var state = games.GetGameState(room)!;
        state.Foods.Clear();
        Assert.Equal(9, games.FoodsToGenerate(state));

        Change(provider, ("food.foodsHeldPerFoodAPass", 10));

        Assert.Equal(45, games.FoodsToGenerate(state));
    }

    [Fact]
    public void ALeastMapShareChangedInTheConfig_SizesTheNextRoom_NotTheOnesOpen()
    {
        using var provider = Provider();
        var rooms = provider.GetRequiredService<IRoomsService>();
        var before = rooms.CreateRoom(new RoomOptions { MaxPlayers = 2 });
        Assert.Equal((2520, 1440), (before.Width, before.Height));

        Change(provider, ("roomMap.minShare", 0.6));

        var after = rooms.CreateRoom(new RoomOptions { MaxPlayers = 2 });
        Assert.Equal((3480, 1920), (after.Width, after.Height));
        Assert.Equal((2520, 1440), (before.Width, before.Height));
    }

    [Fact]
    public async Task AStartMassChangedInTheConfig_IsWhatTheNextSurvivalLifeStartsWith()
    {
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom(new RoomOptions { IsPrivate = true, Gameplay = new RoomGameplay { Mode = GameMode.Survival } });
        var first = (await games.CreatePlayerInRoom("conn-a", "a", room.Guid))!;
        Assert.Equal(60, first.Score);

        Change(provider, ("survival.startMass", 90));

        var second = (await games.CreatePlayerInRoom("conn-b", "b", room.Guid))!;
        Assert.Equal(90, second.Score);
    }

    [Fact]
    public void TheRulesTheServerWires_ShareTheHoldersTheApplierChanges()
    {
        using var provider = Provider();

        Change(provider, ("spawn.lookAheadHeads", 30), ("survival.miteSpeed", 200), ("roomMap.shotRangeShare", 0.3));

        Assert.Equal(30, provider.GetRequiredService<LiveSettings<SpawnOptions>>().Current.LookAheadHeads);
        Assert.Equal(200, provider.GetRequiredService<LiveSettings<SurvivalOptions>>().Current.MiteSpeed);
        Assert.Equal(0.3, provider.GetRequiredService<LiveSettings<RoomMapOptions>>().Current.ShotRangeShare);
    }
}
