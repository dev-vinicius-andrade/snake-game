using Domain.Game.Extensions;
using Domain.Game.Rules;
using Domain.Game.Services;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit.Abstractions;

namespace Application.Game.Server.Tests;

/// <summary>The bots in a real room: the real rules and services, the room stepped as the game loop steps it, only faster than the clock.</summary>
public sealed class BotPlayTests(ITestOutputHelper output)
{
    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly FakeTime _time = new();

    private readonly IScoreReporter _scores = Substitute.For<IScoreReporter>();

    private ServiceProvider Provider()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_scores);
        services.AddLogging();
        services.AddOptions();
        services.AddSingleton<TimeProvider>(_time);
        services.AddGameServices(
            worldEventOptions: new WorldEventOptions { Enabled = false },
            botOptions: new BotOptions { TargetSnakes = 6, MaxBotsPerRoom = 6, SpawnIntervalSeconds = 1 });
        services.AddGameState();
        services.AddRooms();
        services.AddPlayers();
        services.AddPlayerRooms();
        services.AddSingleton(Substitute.For<IManagementApiService>());
        services.Configure<ServerConfiguration>(server => server.RoomsConfiguration = new RoomsConfiguration
        {
            MaxRooms = 2, MaxPlayersPerRoom = 20, MaxFoods = 150, Width = 1920, Height = 1080
        });
        services.Configure<SnakeConfiguration>(snake =>
        {
            snake.Speed = 15;
            snake.HeadSize = 15;
            snake.InitialSnakeSize = 5;
        });
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task ARoomWithOnePerson_FillsWithBotsThatEatAndMostlyStayAlive()
    {
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var bots = provider.GetRequiredService<BotRunner>();
        var simulation = provider.GetRequiredService<RoomSimulation>();
        var tick = provider.GetRequiredService<ITickRateService>().TickRate;
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        Assert.NotNull(await games.CreatePlayerInRoom("conn-ana", "ana", room.Guid));
        var state = games.GetGameState(room)!;
        var (deaths, eaten, mostBots) = (0, 0, 0);

        var ticks = (int)(TimeSpan.FromSeconds(120) / tick);
        for (var step = 0; step < ticks; step++)
        {
            _time.Now += tick;
            if (step % 12 == 0 && games.CanGenerateFood(state)) games.GenerateFood(room);
            if (!state.Players.Values.Any(player => !BotIdentity.IsBot(player.Id)))
                await games.CreatePlayerInRoom("conn-ana", "ana", room.Guid);
            await bots.UpdateAsync(state);
            var died = (await simulation.StepAsync(state)).DiedPlayers;
            foreach (var dead in died)
            {
                if (BotIdentity.IsBot(dead.Id)) (deaths, eaten) = (deaths + 1, eaten + dead.FoodsEaten);
                await games.DisconnectPlayer(room, dead);
            }
            mostBots = Math.Max(mostBots, state.Players.Values.Count(player => BotIdentity.IsBot(player.Id)));
        }

        var living = state.Players.Values.Where(player => BotIdentity.IsBot(player.Id)).ToArray();
        eaten += living.Sum(bot => bot.FoodsEaten);
        output.WriteLine($"most bots {mostBots}, bot deaths {deaths}, foods eaten by bots {eaten}, scores {string.Join(',', living.Select(bot => bot.Score))}");
        Assert.Equal(5, mostBots);
        Assert.True(eaten >= 30, $"The bots ate {eaten} foods in two minutes.");
        // Loose on purpose: where snakes spawn and what the bots are like is random. Five bots that each lived ten seconds would fail it.
        Assert.True(deaths <= 60, $"The bots died {deaths} times in two minutes.");
        Assert.Equal(1, provider.GetRequiredService<IPlayerRoomService>().CountPlayers(room));
    }

    [Fact]
    public async Task APrivateRoomForFour_WhoseHostAskedForHardBots_HasThemOpenly_OnASmallerMap_AndKeepsNothingOfThem()
    {
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var bots = provider.GetRequiredService<BotRunner>();
        var simulation = provider.GetRequiredService<RoomSimulation>();
        var tick = provider.GetRequiredService<ITickRateService>().TickRate;
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom(new RoomOptions
        {
            IsPrivate = true, Code = "ABC234", MaxPlayers = 4,
            Gameplay = new RoomGameplay { Bots = 3, BotDifficulty = BotDifficulty.Hard }
        });
        Assert.NotNull(await games.CreatePlayerInRoom("conn-ana", "ana", room.Guid));
        var state = games.GetGameState(room)!;
        var (mostBots, mostSnakes, longest) = (0, 0, 0);
        var names = new HashSet<string>();

        var ticks = (int)(TimeSpan.FromSeconds(60) / tick);
        for (var step = 0; step < ticks; step++)
        {
            _time.Now += tick;
            if (step % 12 == 0 && games.CanGenerateFood(state)) games.GenerateFood(room);
            if (!state.Players.Values.Any(player => !BotIdentity.IsBot(player.Id)))
                await games.CreatePlayerInRoom("conn-ana", "ana", room.Guid);
            await bots.UpdateAsync(state);
            foreach (var dead in (await simulation.StepAsync(state)).DiedPlayers) await games.DisconnectPlayer(room, dead);
            var inRoom = state.Players.Values.ToArray();
            mostBots = Math.Max(mostBots, inRoom.Count(player => BotIdentity.IsBot(player.Id)));
            mostSnakes = Math.Max(mostSnakes, inRoom.Length);
            longest = Math.Max(longest, inRoom.Max(player => player.Path.Count));
            names.UnionWith(inRoom.Where(player => BotIdentity.IsBot(player.Id)).Select(player => player.Name));
        }
        foreach (var player in state.Players.Values.ToArray()) await games.DisconnectPlayer(room, player);

        output.WriteLine($"map {room.Width} x {room.Height}, most bots {mostBots}, longest {longest}, names {string.Join(',', names)}");
        Assert.Equal((840, 480), (room.Width, room.Height));
        Assert.Equal(3, mostBots);
        Assert.Equal(4, mostSnakes);
        Assert.All(names, name => Assert.StartsWith(OpenBots.NamePrefix, name));
        Assert.InRange(longest, 1, RoomSizeRules.SnakeLengthLimit(room.Width, 15));
        _scores.DidNotReceive().Report(Arg.Is<string>(name => OpenBots.HasName(name)), Arg.Any<Guid?>(), Arg.Any<long>());
    }
}
