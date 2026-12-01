using System.Diagnostics;
using System.Text.Json;
using Application.Game.Server.Services;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit.Abstractions;

namespace Application.Game.Server.Tests;

/// <summary>
/// A small harness that measures what a custom event costs (docs/CUSTOM_EVENTS.md, section 8): the gold rush of the document (food rain and
/// 8 strikes on one circle of 400) in a full public room of 30 snakes on the real game state, ticked at 60 a second for its whole run. It writes
/// the server time per tick and the bytes the event adds to a snapshot, and fails only far above the estimates, so a slow machine does not.
/// </summary>
public sealed class CustomEventCostTests(ITestOutputHelper output)
{
    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly JsonSerializerOptions Json = GameJsonOptions.Create();

    [Fact]
    public async Task TheGoldRush_InARoomOf30Snakes_CostsLittleTimeATick_AndAFewHundredBytesASnapshot()
    {
        var time = new FakeTime();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddSingleton<TimeProvider>(time);
        services.AddGameServices(worldEventOptions: new WorldEventOptions(), botOptions: new BotOptions { Enabled = false });
        services.AddGameState();
        services.AddRooms();
        services.AddPlayers();
        services.AddPlayerRooms();
        services.AddSingleton(Substitute.For<IManagementApiService>());
        services.Configure<ServerConfiguration>(server => server.RoomsConfiguration = new RoomsConfiguration
        {
            MaxRooms = 2, MaxPlayersPerRoom = 40, MaxFoods = 450, Width = 5760, Height = 3240
        });
        services.Configure<SnakeConfiguration>(snake => (snake.Speed, snake.HeadSize, snake.InitialSnakeSize) = (15, 15, 30));
        using var provider = services.BuildServiceProvider();
        var games = provider.GetRequiredService<IGameStateService>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        for (var snake = 0; snake < 30; snake++) await games.CreatePlayerInRoom($"conn-{snake}", $"snake{snake}", room.Guid);
        var state = games.GetGameState(room)!;
        var rush = new CustomEventDefinition
        {
            Id = "gold-rush", Status = CustomEventStatus.Live, NameEn = "Gold rush", Icon = "game-icons:two-coins", Colour = "#ffd23f", Sound = "shower",
            MinIntervalSeconds = 300, MaxIntervalSeconds = 600, DurationSeconds = 40, WarningSeconds = 5, Place = CustomEventPlace.Circle, Radius = 400,
            Effects =
            [
                new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 12, ValueFactor = 4 },
                new CustomEventEffect { Block = CustomEventBlock.Strikes, Count = 8, StrikeRadius = 90, WarningMilliseconds = 1500, AimedShare = 0.25 },
            ],
        };
        var runner = new CustomEventRunner(new WorldEventRules(new WorldEventOptions()), new CustomEventCatalog([rush]), games, time, new Random(5).NextDouble);
        runner.Update(state);
        Assert.Equal(CustomEventStart.Started, runner.Trigger(state, "gold-rush"));

        var tick = TimeSpan.FromSeconds(1 / 60.0);
        var ticks = (int)(TimeSpan.FromSeconds(46) / tick);
        var watch = new Stopwatch();
        var (worst, extraBytes, snapshots, mostStrikes) = (TimeSpan.Zero, 0L, 0, 0);
        for (var step = 0; step < ticks; step++)
        {
            time.Now += tick;
            var before = watch.Elapsed;
            watch.Start();
            runner.Update(state);
            watch.Stop();
            var spent = watch.Elapsed - before;
            if (step > 60 && spent > worst) worst = spent;
            mostStrikes = Math.Max(mostStrikes, state.Strikes.Count);
            if (step % 2 != 0 || state.CustomEvents.IsEmpty) continue;
            var snapshot = SnapshotBuilder.Build(state, time.Now, includeFoods: false);
            var with = JsonSerializer.Serialize(snapshot, Json).Length;
            var without = JsonSerializer.Serialize(snapshot with { Ev = null, Strikes = null }, Json).Length;
            extraBytes += with - without;
            snapshots++;
        }

        var perTick = watch.Elapsed.TotalMilliseconds / ticks;
        var perSnapshot = extraBytes / (double)Math.Max(1, snapshots);
        output.WriteLine($"gold rush, 30 snakes: {perTick * 1000:0.0} microseconds a tick on average, worst {worst.TotalMilliseconds:0.000} ms; " +
                         $"{perSnapshot:0} bytes a snapshot on average (ev + its strikes), most strikes marked at once {mostStrikes}; {state.Foods.Count} foods in the room");
        Assert.True(perTick < 1, $"{perTick} ms a tick");
        Assert.InRange(perSnapshot, 1, 1500);
    }
}
