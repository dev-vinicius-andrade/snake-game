using System.Text.Json;
using Application.Game.Server.Services;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Domain.Game.Services;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>
/// The settings groups bots and botBrain reach the running game (docs/research/CONFIG_ENGINE.md, phase 5): a revision the applier takes changes how a
/// room is filled and how a bot thinks from the next tick, on the services the server wires up; the old appsettings section is gone.
/// </summary>
public sealed class BotSettingsWiringTests
{
    private static ServiceProvider Provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddGameServices(worldEventOptions: new WorldEventOptions { Enabled = false });
        services.AddGameState();
        services.AddRooms();
        services.AddPlayers();
        services.AddPlayerRooms();
        services.AddSingleton(Substitute.For<IManagementApiService>());
        services.Configure<ServerConfiguration>(server => server.RoomsConfiguration = new RoomsConfiguration
        {
            MaxRooms = 1, MaxPlayersPerRoom = 30, MaxFoods = 10, Width = 5760, Height = 3240
        });
        services.Configure<SnakeConfiguration>(snake => (snake.Speed, snake.HeadSize, snake.InitialSnakeSize) = (15, 15, 5));
        return services.BuildServiceProvider();
    }

    private static GameplayApplier ApplierOf(IServiceProvider provider) => new(
        provider.GetRequiredService<PerkRules>(), provider.GetRequiredService<PrizeRules>(), provider.GetRequiredService<RoomLifetimeSettings>(),
        provider.GetRequiredService<WorldEventRules>(), bots: provider.GetRequiredService<LiveSettings<BotOptions>>(),
        botBrain: provider.GetRequiredService<LiveSettings<BotBrainOptions>>());

    private static string Document(string revision, GameplayConfig config)
        => JsonSerializer.Serialize(new GameplayDocument(revision, config), GameplayConfig.Json);

    [Fact]
    public void Apply_PutsTheBotsAndTheirBrainOnTheLiveSettings()
    {
        var bots = new LiveSettings<BotOptions>(new BotOptions());
        var brain = new LiveSettings<BotBrainOptions>(BotBrainOptions.Defaults);
        var applier = new GameplayApplier(new PerkRules(new PerkOptions()), new PrizeRules(new PrizeOptions()), new RoomLifetimeSettings(),
            new WorldEventRules(new WorldEventOptions()), bots: bots, botBrain: brain);
        var config = GameSettings.Apply(new GameplayConfig(), [
            new SettingChange("bots.targetSnakes", 12), new SettingChange("bots.shotChance", 0.3), new SettingChange("botBrain.sightRadius", 700)]);

        Assert.True(applier.Apply(Document("r1", config)));

        Assert.Equal(12, bots.Current.TargetSnakes);
        Assert.Equal(0.3, bots.Current.ShotChance);
        Assert.Equal(700, brain.Current.SightRadius);
    }

    [Fact]
    public void Apply_ARevisionWithoutTheBotGroups_PutsBackTheDefaults()
    {
        var bots = new LiveSettings<BotOptions>(new BotOptions { TargetSnakes = 3 });
        var brain = new LiveSettings<BotBrainOptions>(new BotBrainOptions { SightRadius = 900 });
        var applier = new GameplayApplier(new PerkRules(new PerkOptions()), new PrizeRules(new PrizeOptions()), new RoomLifetimeSettings(),
            new WorldEventRules(new WorldEventOptions()), bots: bots, botBrain: brain);

        Assert.True(applier.Apply("""{ "revision": "r2", "config": {} }"""));

        Assert.Equal(new BotOptions(), bots.Current);
        Assert.Equal(new BotBrainOptions(), brain.Current);
    }

    [Fact]
    public void ARevision_ChangesHowTheRunningServerFillsARoom_FromTheNextCall()
    {
        using var provider = Provider();
        var runner = provider.GetRequiredService<BotRunner>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        Assert.Equal(7, runner.BotsFor(room, 1));

        Assert.True(ApplierOf(provider).Apply(Document("r1", GameSettings.Apply(new GameplayConfig(), [
            new SettingChange("bots.targetSnakes", 5), new SettingChange("bots.maxBotsPerRoom", 5)]))));
        Assert.Equal(4, runner.BotsFor(room, 1));

        Assert.True(ApplierOf(provider).Apply(Document("r2", GameSettings.Apply(new GameplayConfig(), [new SettingChange("bots.enabled", false)]))));
        Assert.Equal(0, runner.BotsFor(room, 1));
    }

    [Fact]
    public void TheBrainTheServerWires_ReadsTheSameLiveSettings_TheApplierChanges()
    {
        using var provider = Provider();
        var brain = provider.GetRequiredService<BotBrain>();
        var now = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
        var view = new BotView(new Point(500, 500), 0, 100, 10, 4000, 4000, [], [], []) { Now = now };
        var memory = BotMemory.Fresh(0) with { LastScore = 103 };
        var skill = BotSkill.From(0.5, 0.5, 0.5);
        var dice = new BotDice(3);
        Assert.Equal(now, brain.Think(view, skill, memory, ref dice).Memory.HurtAt);

        Assert.True(ApplierOf(provider).Apply(Document("r1", GameSettings.Apply(new GameplayConfig(), [new SettingChange("botBrain.hurtMass", 10)]))));

        dice = new BotDice(3);
        Assert.Equal(default, brain.Think(view, skill, memory, ref dice).Memory.HurtAt);
    }

    [Fact]
    public void TheGameServersAppSettings_NoLongerHaveTheBotSection()
    {
        var source = FindSource();
        var settings = File.ReadAllText(Path.Combine(source, "Application", "Application.Game.Server", "Configurations", "appsettings.json"));

        Assert.DoesNotContain("BotConfiguration", settings, StringComparison.Ordinal);
    }

    private static string FindSource()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "SnakeGame.sln"))) return directory.FullName;
        throw new InvalidOperationException("The src folder (SnakeGame.sln) was not found above the test's folder.");
    }
}
