using System.Text.Json;
using Application.Game.Server.Services;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>
/// The snake and damage rules of the gameplay config reach the running game: a revision the applier takes changes what the next shot
/// costs, on the game state the server wires up (docs/research/CONFIG_ENGINE.md, phase 2).
/// </summary>
public sealed class LiveRulesWiringTests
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
            MaxRooms = 1, MaxPlayersPerRoom = 10, MaxFoods = 10, Width = 5760, Height = 3240
        });
        services.Configure<SnakeConfiguration>(snake => (snake.Speed, snake.HeadSize, snake.InitialSnakeSize) = (15, 15, 5));
        return services.BuildServiceProvider();
    }

    private static GameplayApplier ApplierOf(IServiceProvider provider) => new(
        provider.GetRequiredService<PerkRules>(), provider.GetRequiredService<PrizeRules>(), provider.GetRequiredService<RoomLifetimeSettings>(),
        provider.GetRequiredService<WorldEventRules>(), snakeRules: provider.GetRequiredService<LiveSettings<SnakeRulesOptions>>(),
        massDamage: provider.GetRequiredService<LiveSettings<MassDamageOptions>>());

    private static async Task<long> MassAfterAShot(IGameStateService games, IRoom room, string name)
    {
        var player = (await games.CreatePlayerInRoom($"conn-{name}", name, room.Guid))!;
        var state = games.GetGameState(room)!;
        player.Score = 100;
        await games.Shoot(state, state.Room, player);
        return player.Score;
    }

    [Fact]
    public async Task AShotCostChangedInTheConfig_IsWhatTheNextShotCosts()
    {
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        Assert.Equal(99, await MassAfterAShot(games, room, "before"));
        var config = GameSettings.Apply(new GameplayConfig(), [new SettingChange("snakeRules.shotCostMass", 5)]);

        Assert.True(ApplierOf(provider).Apply(JsonSerializer.Serialize(new GameplayDocument("r1", config), GameplayConfig.Json)));

        Assert.Equal(95, await MassAfterAShot(games, room, "after"));
    }

    [Fact]
    public void TheRulesTheServerWires_ShareTheHoldersTheApplierChanges()
    {
        using var provider = Provider();
        var damage = provider.GetRequiredService<MassDamageRules>();
        var config = GameSettings.Apply(new GameplayConfig(), [new SettingChange("massDamage.headShare", 0.4)]);

        ApplierOf(provider).Apply(JsonSerializer.Serialize(new GameplayDocument("r1", config), GameplayConfig.Json));

        Assert.Equal(40, damage.MassLost(HitPart.Head, 10, 10, 100));
    }
}
