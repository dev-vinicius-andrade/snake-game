using Application.Game.Server.Services;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Domain.Game.Services;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Tests.Shared;

namespace Application.Game.Server.Tests;

/// <summary>
/// The game server's half of the config engine's end-to-end check (docs/research/CONFIG_ENGINE.md, section 3: the "done when" of phases 6 and 7). The
/// manager's half (<c>Application.Manager.Api.Tests.ConfigEngineEndToEndTests</c>) makes the change through MCP and asserts that <c>GET /gameplay</c> serves
/// exactly <see cref="ConfigEngineFeed.Feed"/> of the shared fixture; here that same document goes, as text, through <see cref="GameplayApplier.Apply"/> (the
/// real deserialization the sync worker uses) into the game state the server wires, and the change shows in the game.
/// </summary>
public sealed class ConfigEngineEndToEndTests
{
    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly FakeTime _time = new();

    private ServiceProvider Provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddSingleton<TimeProvider>(_time);
        services.AddGameServices(worldEventOptions: new WorldEventOptions { Enabled = false }, botOptions: new BotOptions { Enabled = false });
        services.AddGameState();
        services.AddRooms();
        services.AddPlayers();
        services.AddPlayerRooms();
        services.AddSingleton(Substitute.For<IManagementApiService>());
        services.Configure<ServerConfiguration>(server => server.RoomsConfiguration = new RoomsConfiguration
        {
            MaxRooms = 2, MaxPlayersPerRoom = 10, MaxFoods = 10, Width = 5760, Height = 3240
        });
        services.Configure<SnakeConfiguration>(snake => (snake.Speed, snake.HeadSize, snake.InitialSnakeSize) = (15, 15, 5));
        return services.BuildServiceProvider();
    }

    /// <summary>The applier as the server wires it, over the rules the game state reads: the snake and damage rules and the rule mechanics.</summary>
    private static GameplayApplier ApplierOf(IServiceProvider provider) => new(
        provider.GetRequiredService<PerkRules>(), provider.GetRequiredService<PrizeRules>(), provider.GetRequiredService<RoomLifetimeSettings>(),
        provider.GetRequiredService<WorldEventRules>(), snakeRules: provider.GetRequiredService<LiveSettings<SnakeRulesOptions>>(),
        massDamage: provider.GetRequiredService<LiveSettings<MassDamageOptions>>(), ruleMechanics: provider.GetRequiredService<RuleMechanicCatalog>());

    /// <summary>The mass a new snake of 100 mass has left after one shot.</summary>
    private static async Task<long> MassAfterAShot(IGameStateService games, IRoom room, string name)
    {
        var player = (await games.CreatePlayerInRoom($"conn-{name}", name, room.Guid))!;
        var state = games.GetGameState(room)!;
        player.Score = 100;
        await games.Shoot(state, state.Room, player);
        return player.Score;
    }

    // Phase 6: the shot cost changed through MCP, proven in the game, and put back

    [Fact]
    public async Task TheFeedAfterTheMcpChange_MakesAShotCostTheNewMass_AndTheFeedAfterTheRevert_TheDefaultAgain()
    {
        var fixture = ConfigEngineFeed.Fixture(ConfigEngineFeed.ShotCostFixture);
        var newCost = ConfigEngineFeed.ChangesOf(fixture)["snakeRules"]!["shotCostMass"]!.GetValue<long>();
        // At 100 mass the share part of the cost (0.5% of the mass, floored) is 0, so a shot costs the flat cost.
        var defaultCost = (long)GameplayConfig.Defaults.SnakeRules.ShotCostMass;
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        var applier = ApplierOf(provider);
        Assert.NotEqual(defaultCost, newCost);

        Assert.True(applier.Apply(ConfigEngineFeed.Feed("e2e-changed", fixture)));
        Assert.Equal(100 - newCost, await MassAfterAShot(games, room, "changed"));

        Assert.True(applier.Apply(ConfigEngineFeed.Defaults("e2e-reverted")));
        Assert.Equal(100 - defaultCost, await MassAfterAShot(games, room, "reverted"));
    }

    // Phase 7: the example rule of 3c made through MCP in Trial, proven in the game

    /// <summary>
    /// Two snakes of the room, out of their birth protection: the killer of <paramref name="killerMass"/>, and one of <paramref name="victimMass"/> whose
    /// head is on the killer's body, so the next look at collisions kills it.
    /// </summary>
    private async Task<(IGameState State, IPlayer Killer, IPlayer Victim)> ACollision(IServiceProvider provider, IRoom room, long killerMass, long victimMass)
    {
        var games = provider.GetRequiredService<IGameStateService>();
        var axes = provider.GetRequiredService<IPointAxisServices>();
        var killer = (await games.CreatePlayerInRoom($"conn-killer-{room.Guid}-{killerMass}-{victimMass}", "killer", room.Guid))!;
        var victim = (await games.CreatePlayerInRoom($"conn-victim-{room.Guid}-{killerMass}-{victimMass}", "victim", room.Guid))!;
        _time.Now = _time.Now.AddSeconds(5);
        (killer.Score, victim.Score) = (killerMass, victimMass);
        victim.Path = [axes.CreateWith(killer.Path[2])];
        victim.CurrentPosition = victim.Path[^1];
        return (games.GetGameState(room)!, killer, victim);
    }

    [Fact]
    public async Task TheFeedWithTheRuleMadeByMcp_InARoomThatSwitchedItOn_AKillOfTwiceTheMass_GivesBoostSpeedFor3Seconds_ASmallerKillNothing()
    {
        var fixture = ConfigEngineFeed.Fixture(ConfigEngineFeed.GiantSlayerFixture);
        var ruleId = ConfigEngineFeed.ChangesOf(fixture)["ruleMechanics"]![0]!["id"]!.GetValue<string>();
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var runner = provider.GetRequiredService<RuleRunner>();
        var rooms = provider.GetRequiredService<IRoomsService>();
        var room = rooms.CreateRoom();
        // A Trial rule runs only in a room switched on for it (rule:<id>), as from the room's Configure.
        room.Gameplay = RoomGameplay.Default.WithToggle(RuleMechanicRules.ToggleKind, ruleId, true);
        Assert.True(ApplierOf(provider).Apply(ConfigEngineFeed.Feed("e2e-rule", fixture)));
        Assert.Equal(RuleMechanicStatus.Trial, Assert.Single(provider.GetRequiredService<RuleMechanicCatalog>().Rules).Status);

        var (state, killer, victim) = await ACollision(provider, room, killerMass: 30, victimMass: 60);
        await games.ResolveSnakeCollisions(state);
        runner.Update(state);

        Assert.False(victim.IsAlive);
        Assert.Equal(new ActivePowerUp("BoostSpeed", 2, _time.Now.AddSeconds(3)), Assert.Single(killer.PowerUps));

        var (smallState, smallKiller, smallVictim) = await ACollision(provider, room, killerMass: 30, victimMass: 59);
        await games.ResolveSnakeCollisions(smallState);
        runner.Update(smallState);

        Assert.False(smallVictim.IsAlive);
        Assert.Empty(smallKiller.PowerUps);
    }

    [Fact]
    public async Task TheFeedWithTheRuleMadeByMcp_InARoomThatDidNotSwitchItOn_GivesNothing_BecauseItIsInTrial()
    {
        var fixture = ConfigEngineFeed.Fixture(ConfigEngineFeed.GiantSlayerFixture);
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var runner = provider.GetRequiredService<RuleRunner>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        Assert.True(ApplierOf(provider).Apply(ConfigEngineFeed.Feed("e2e-rule", fixture)));

        var (state, killer, victim) = await ACollision(provider, room, killerMass: 30, victimMass: 60);
        await games.ResolveSnakeCollisions(state);
        runner.Update(state);

        Assert.False(victim.IsAlive);
        Assert.Empty(killer.PowerUps);
    }
}
