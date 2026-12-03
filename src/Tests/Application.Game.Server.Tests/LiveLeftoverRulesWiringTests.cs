using System.Reflection;
using System.Text.Json;
using Application.Game.Server.Services;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Domain.Game.Services;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>
/// The rules that were constants of the services and became settings (docs/GAME_SETTINGS.md, "Magic numbers") reach the running game: a revision the
/// applier takes changes the next survival room and the maze's wall cost on the services the server wires up.
/// </summary>
public sealed class LiveLeftoverRulesWiringTests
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

    private static void Change(IServiceProvider provider, params (string Key, object Value)[] changes)
    {
        var applier = new GameplayApplier(
            provider.GetRequiredService<PerkRules>(), provider.GetRequiredService<PrizeRules>(), provider.GetRequiredService<RoomLifetimeSettings>(),
            provider.GetRequiredService<WorldEventRules>(), snakeRules: provider.GetRequiredService<LiveSettings<SnakeRulesOptions>>(),
            survival: provider.GetRequiredService<LiveSettings<SurvivalOptions>>());
        var config = GameSettings.Apply(new GameplayConfig(), changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());
        Assert.True(applier.Apply(JsonSerializer.Serialize(new GameplayDocument("r1", config), GameplayConfig.Json)));
    }

    private static RoomOptions Survival() => new() { IsPrivate = true, Gameplay = new RoomGameplay { Mode = GameMode.Survival } };

    [Fact]
    public void TheMostPeopleOfARunChangedInTheConfig_IsWhatTheNextSurvivalRoomTakes_NotTheOnesOpen()
    {
        using var provider = Provider();
        var rooms = provider.GetRequiredService<IRoomsService>();
        var before = rooms.CreateRoom(Survival());
        Assert.Equal(4, before.MaxPlayers);

        Change(provider, ("survival.maxPlayers", 6));

        Assert.Equal(6, rooms.CreateRoom(Survival()).MaxPlayers);
        Assert.Equal(4, before.MaxPlayers);
    }

    [Fact]
    public void TheMazeNumbersChangedInTheConfig_AreTheOnesTheGameReads()
    {
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var events = provider.GetRequiredService<WorldEventRules>();

        Change(provider, ("worldEventTuning.mazeWallHitCooldownMilliseconds", 1000), ("worldEventTuning.mazeEdgeMarginHeads", 6),
            ("snakeRules.wholeSnakeLeastPellets", 5));

        // The game state reads the wall cost cadence from the same rules the applier reconfigures (the maze runner takes them by construction).
        var held = typeof(GameStateService).GetField("_worldEvents", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(games);
        Assert.Same(events, held);
        Assert.Equal(1000, events.Tuning.MazeWallHitCooldownMilliseconds);
        Assert.Equal(6, events.Tuning.MazeEdgeMarginHeads);
        Assert.Equal(5, provider.GetRequiredService<LiveSettings<SnakeRulesOptions>>().Current.WholeSnakeLeastPellets);
    }
}
