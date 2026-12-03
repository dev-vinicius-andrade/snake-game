using System.Net;
using System.Text;
using System.Text.Json;
using Application.Game.Server.Services;
using Application.Game.Server.Stats;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>
/// The rule mechanics on the game server (docs/RULE_MECHANICS.md): a rule made in the config reaches the room through the applier, the game state the
/// server wires tells its moments, and the runner of the room loop answers them, with the example of the design as the check; the coins and the
/// experience of the rules travel in the life's report; a level-up the manager tells waits for the account's next spawn.
/// </summary>
public sealed class RuleMechanicsTests
{
    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>The example of docs/research/CONFIG_ENGINE.md 3c, as written there.</summary>
    private const string GiantSlayer = """
        { "id": "giant-slayer", "status": "Trial", "trigger": "Kill", "when": "otherMass >= 2 * mass", "cooldownSeconds": 10,
          "effects": [{ "effect": "PowerUp", "target": "Self", "kind": "BoostSpeed", "seconds": "3", "amount": "2" }] }
        """;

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

    private static GameplayApplier ApplierOf(IServiceProvider provider) => new(
        provider.GetRequiredService<PerkRules>(), provider.GetRequiredService<PrizeRules>(), provider.GetRequiredService<RoomLifetimeSettings>(),
        provider.GetRequiredService<WorldEventRules>(), ruleMechanics: provider.GetRequiredService<RuleMechanicCatalog>());

    private static string Document(string revision, params RuleMechanicDefinition[] rules)
        => JsonSerializer.Serialize(new GameplayDocument(revision, GameplayConfig.Defaults with { RuleMechanics = rules.ToList() }), GameplayConfig.Json);

    private static RuleMechanicDefinition Slayer() => JsonSerializer.Deserialize<RuleMechanicDefinition>(GiantSlayer, GameplayConfig.Json)!;

    /// <summary>
    /// Two snakes of the room, out of their birth protection: <paramref name="killer"/> of <paramref name="killerMass"/>, and one of
    /// <paramref name="victimMass"/> whose head is on the killer's body, so the next look at collisions kills it.
    /// </summary>
    private async Task<(IGameState State, IPlayer Killer, IPlayer Victim)> ACollision(IServiceProvider provider, IRoom room, long killerMass, long victimMass)
    {
        var games = provider.GetRequiredService<IGameStateService>();
        var axes = provider.GetRequiredService<IPointAxisServices>();
        var killer = (await games.CreatePlayerInRoom($"conn-killer-{killerMass}", "killer", room.Guid))!;
        var victim = (await games.CreatePlayerInRoom($"conn-victim-{victimMass}", "victim", room.Guid))!;
        _time.Now = _time.Now.AddSeconds(5);
        (killer.Score, victim.Score) = (killerMass, victimMass);
        victim.Path = [axes.CreateWith(killer.Path[2])];
        victim.CurrentPosition = victim.Path[^1];
        return (games.GetGameState(room)!, killer, victim);
    }

    [Fact]
    public async Task TheExampleOfTheDesign_InTrial_AKillOfASnakeTwiceTheKillersMass_GivesBoostSpeedFor3Seconds_ASmallerKillNothing()
    {
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var runner = provider.GetRequiredService<RuleRunner>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        room.Gameplay = RoomGameplay.Default.WithToggle(RuleMechanicRules.ToggleKind, "giant-slayer", true);
        Assert.True(ApplierOf(provider).Apply(Document("r1", Slayer())));

        var (state, killer, victim) = await ACollision(provider, room, killerMass: 30, victimMass: 60);
        await games.ResolveSnakeCollisions(state);
        var died = runner.Update(state);

        Assert.False(victim.IsAlive);
        Assert.Empty(died);
        Assert.Equal(new ActivePowerUp("BoostSpeed", 2, _time.Now.AddSeconds(3)), Assert.Single(killer.PowerUps));

        var (smallState, smallKiller, smallVictim) = await ACollision(provider, room, killerMass: 30, victimMass: 59);
        await games.ResolveSnakeCollisions(smallState);
        runner.Update(smallState);

        Assert.False(smallVictim.IsAlive);
        Assert.Empty(smallKiller.PowerUps);
    }

    [Fact]
    public async Task ATrialRule_DoesNothing_InARoomThatDidNotSwitchItOn()
    {
        using var provider = Provider();
        var games = provider.GetRequiredService<IGameStateService>();
        var runner = provider.GetRequiredService<RuleRunner>();
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        ApplierOf(provider).Apply(Document("r1", Slayer()));

        var (state, killer, _) = await ACollision(provider, room, killerMass: 30, victimMass: 60);
        await games.ResolveSnakeCollisions(state);
        runner.Update(state);

        Assert.Empty(killer.PowerUps);
    }

    [Fact]
    public void ARevisionWithABadRule_IsRefusedWhole_AndTheRulesInForceStay()
    {
        using var provider = Provider();
        var catalog = provider.GetRequiredService<RuleMechanicCatalog>();
        var applier = ApplierOf(provider);
        applier.Apply(Document("r1", Slayer()));

        Assert.False(applier.Apply(Document("r2", Slayer() with { When = "otherMass >= 2 * mas" })));

        Assert.Equal("r1", applier.Revision);
        Assert.Equal("giant-slayer", Assert.Single(catalog.Rules).Id);
    }

    [Fact]
    public void TheCatalog_TakesTheRulesOfAConfigCheckedWhole_WithoutCheckingThemAgain()
    {
        var catalog = new RuleMechanicCatalog();
        // Out of its range (a chance above 1), but compiles: only a check would refuse it.
        var config = GameplayConfig.Defaults with { RuleMechanics = [Slayer() with { Chance = 2 }] };

        Assert.ThrowsAny<ArgumentException>(() => catalog.Reconfigure(config));
        Assert.Empty(catalog.Rules);

        catalog.ReconfigureChecked(config);

        Assert.Equal("giant-slayer", Assert.Single(catalog.Rules).Id);
    }

    [Fact]
    public void TheGameStateTheServerWires_IsTheWorldOfTheRules_AndTellsTheirMoments()
    {
        using var provider = Provider();

        Assert.IsAssignableFrom<IRuleWorld>(provider.GetRequiredService<IGameStateService>());
        ApplierOf(provider).Apply(Document("r1", Slayer() with { Status = RuleMechanicStatus.Live }));
        Assert.True(provider.GetRequiredService<RuleMoments>().Wants(RuleTrigger.Kill));
        Assert.False(provider.GetRequiredService<RuleMoments>().Wants(RuleTrigger.Eat));
    }

    private sealed class FakeManager(string answer) : HttpMessageHandler
    {
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }

    private static async Task<JsonElement> BodySent(LifeStatsReport report)
    {
        var manager = new FakeManager("""{ "unlocked": [] }""");
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient(ManagerAccountStatsClient.HttpClientName).Returns(_ => new HttpClient(manager) { BaseAddress = new Uri("http://manager:5000/") });
        await new ManagerAccountStatsClient(clients).SendAsync(Guid.NewGuid(), report);
        return JsonDocument.Parse(manager.Body!).RootElement;
    }

    [Fact]
    public async Task TheCoinsAndExperienceOfTheRules_GoInTheReport_AndAreLeftOutWhenNone()
    {
        var report = new LifeStatsReport(Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = 1 }, new Dictionary<string, long>());

        var with = await BodySent(report with { RuleCoins = 40, RuleXp = 90 });
        var without = await BodySent(report);

        Assert.Equal((40L, 90L), (with.GetProperty("ruleCoins").GetInt64(), with.GetProperty("ruleXp").GetInt64()));
        Assert.False(without.TryGetProperty("ruleCoins", out _));
        Assert.False(without.TryGetProperty("ruleXp", out _));
    }

    [Fact]
    public async Task ALevelUpTheManagerTells_IsKeptForTheAccountsNextSpawn()
    {
        var client = Substitute.For<IAccountStatsClient>();
        var answers = new Queue<StatsDelivery>([
            StatsDelivery.Accepted([], xp: new XpGiven(300, 900, 4, 10, 400, LeveledUp: true)),
            StatsDelivery.Accepted([], xp: new XpGiven(30, 930, 4, 40, 400, LeveledUp: false)),
        ]);
        client.SendAsync(default, default!, default).ReturnsForAnyArgs(_ => answers.Dequeue());
        var moments = new RuleMoments(new RuleMechanicCatalog());
        var reporter = new HttpStatsReporter(client, Substitute.For<IAchievementsNotifier>(), new StatsReporterOptions(), TimeProvider.System,
            Substitute.For<Microsoft.Extensions.Logging.ILogger<HttpStatsReporter>>(), moments);
        var (leveled, notLeveled) = (Guid.NewGuid(), Guid.NewGuid());
        var life = new LifeStatsReport(Guid.NewGuid(), new Dictionary<string, long>(), new Dictionary<string, long>());

        reporter.Report(leveled, life);
        reporter.Report(notLeveled, life with { ReportId = Guid.NewGuid() });
        await reporter.DrainAsync();

        Assert.True(moments.TakeLevelUp(leveled, out var level));
        Assert.Equal(4, level);
        Assert.False(moments.TakeLevelUp(notLeveled, out _));
    }
}
