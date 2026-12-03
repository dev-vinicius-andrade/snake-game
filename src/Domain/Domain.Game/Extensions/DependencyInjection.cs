using Domain.Game.Constants;
using Domain.Game.Rules;
using Domain.Game.Services;
using Domain.Game.Settings;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Domain.Game.Extensions;

public static class DependencyInjection
{
    public static IServiceCollection AddTrackableIdGenerator(this IServiceCollection services)
    {
        services.AddSingleton<ITrackableIdGeneratorService, TrackableIdGeneratorService>();
        return services;
    }
    public static IServiceCollection AddGameServices(this IServiceCollection services, IEnumerable<KeyValuePair<Direction, IPointAxis>>? directions = null,
        PerkOptions? perkOptions = null, PrizeOptions? prizeOptions = null, WorldEventOptions? worldEventOptions = null,
        BotOptions? botOptions = null)
    {
        // botOptions: the bot settings to start with, for tests; the game server starts with the defaults and takes the gameplay config's (docs/GAME_SETTINGS.md).
        if (directions is not null)
            services.AddKnowDirections(directions);
        else
            services.AddKnowDirections();
        services.AddSingleton<IPlayerService, PlayerService>();
        services.AddSingleton<IRoomsService, RoomsService>();
        services.AddSingleton<IRoomJoinRouter, RoomJoinRouter>();
        services.AddSingleton<IGameStateService, GameStateService>();
        services.AddSingleton<IPlayerRoomService, PlayerRoomService>();
        services.AddSingleton<ITrackableIdGeneratorService, TrackableIdGeneratorService>();
        services.AddSingleton<ITimeSpanService,TimeSpanService>();
        services.AddSingleton<IPointAxisServices, PointAxisServices>();
        services.AddSingleton<ITickRateService, TickRateService>();
        services.AddSingleton<IObstacleService, ObstacleService>();
        services.AddSingleton(new LiveSettings<SnakeRulesOptions>(new SnakeRulesOptions()));
        services.AddSingleton(new LiveSettings<MassDamageOptions>(new MassDamageOptions()));
        services.AddSingleton(new LiveSettings<FoodOptions>(new FoodOptions()));
        services.AddSingleton(new LiveSettings<RoomMapOptions>(new RoomMapOptions()));
        services.AddSingleton(new LiveSettings<SpawnOptions>(new SpawnOptions()));
        services.AddSingleton(new LiveSettings<SurvivalOptions>(new SurvivalOptions()));
        services.AddSingleton(new LiveSettings<SkillTreeSettings>(new SkillTreeSettings()));
        services.AddSingleton(perkOptions ?? new PerkOptions());
        services.AddSingleton(prizeOptions ?? new PrizeOptions());
        services.AddSingleton(worldEventOptions ?? new WorldEventOptions());
        services.AddSingleton<PerkRules>();
        services.AddSingleton<PrizeRules>();
        services.AddSingleton<RoomLifetimeSettings>();
        services.AddSingleton<WorldEventRules>(provider => new WorldEventRules(provider.GetRequiredService<WorldEventOptions>()));
        services.AddSingleton<PrizeSpawner>();
        services.AddSingleton<PerkWorld>();
        services.AddSingleton<WorldEventRunner>();
        services.AddSingleton<TurretRunner>();
        services.AddSingleton<VaultRunner>();
        services.AddSingleton<ZoneRunner>();
        services.AddSingleton(new EventSchedule());
        services.AddSingleton<FruitShowerRunner>();
        services.AddSingleton<BountyRunner>();
        services.AddSingleton<MineFieldRunner>();
        services.AddSingleton<SugarRushRunner>();
        services.AddSingleton<MazeRunner>();
        services.AddSingleton<CustomEventCatalog>(_ => new CustomEventCatalog());
        services.AddSingleton<CustomEventRunner>(provider => new CustomEventRunner(
            provider.GetRequiredService<WorldEventRules>(), provider.GetRequiredService<CustomEventCatalog>(), provider.GetRequiredService<IGameStateService>(),
            provider.GetService<TimeProvider>() ?? TimeProvider.System, failed: provider.GetService<Action<CustomEventFailure>>()));
        AddRuleMechanics(services);
        // The bots and their brain (owner-only settings groups bots and botBrain): the defaults until the gameplay config is fetched, then what it says.
        services.AddSingleton(new LiveSettings<BotOptions>(botOptions ?? new BotOptions()));
        services.AddSingleton(new LiveSettings<BotBrainOptions>(BotBrainOptions.Defaults));
        services.AddSingleton<BotBrain>(provider => new BotBrain(
            provider.GetRequiredService<LiveSettings<BotOptions>>(), provider.GetRequiredService<LiveSettings<BotBrainOptions>>()));
        services.AddSingleton<ReservedNames>();
        services.AddSingleton<BotAccounts>();
        services.AddSingleton<BotRunner>(provider => new BotRunner(
            provider.GetRequiredService<LiveSettings<BotOptions>>(), provider.GetRequiredService<BotBrain>(), provider.GetRequiredService<IGameStateService>(),
            provider.GetRequiredService<IPlayerRoomService>(),
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<Library.Commons.Game.Domain.Entities.Configurations.SnakeConfiguration>>(),
            provider.GetService<TimeProvider>() ?? TimeProvider.System, reserved: provider.GetRequiredService<ReservedNames>(), accounts: provider.GetRequiredService<BotAccounts>(),
            rules: provider.GetRequiredService<LiveSettings<SnakeRulesOptions>>(), perks: provider.GetRequiredService<PerkRules>(),
            roomMap: provider.GetRequiredService<LiveSettings<RoomMapOptions>>(), botBrain: provider.GetRequiredService<LiveSettings<BotBrainOptions>>()));
        services.AddSingleton<MassDamageRules>();
        services.AddSingleton<SnakeBodyRules>();
        services.AddSingleton<BodyShotRules>();
        services.AddSingleton<BoostRules>();
        services.AddSingleton<ShotCostRules>();
        services.AddSingleton<ShotCooldownRules>();
        services.AddSingleton<HeadingRules>();
        services.AddSingleton<ShotRangeRules>();
        services.AddSingleton<SnakeSizeRules>();
        services.AddSingleton<SnakeCollisionRules>();
        services.AddSingleton<DeathDropRules>();
        services.AddSingleton<IRoomInputQueue, RoomInputQueue>();
        services.AddSingleton<RoomSimulation>();
        return services;
    }
    /// <summary>
    /// The rule mechanics (docs/RULE_MECHANICS.md): the rules of the revision in force, where the game tells its moments (the game state takes it), the
    /// counted path of mass made from nothing, and the runner of the room loop.
    /// </summary>
    private static void AddRuleMechanics(IServiceCollection services)
    {
        services.AddSingleton<RuleMechanicCatalog>(_ => new RuleMechanicCatalog());
        services.AddSingleton<RuleMoments>();
        services.AddSingleton<EventMassLedger>(_ => new EventMassLedger());
        services.AddSingleton<RuleRunner>(provider =>
        {
            var gameStates = provider.GetRequiredService<IGameStateService>();
            return new RuleRunner(provider.GetRequiredService<RuleMechanicCatalog>(), provider.GetRequiredService<RuleMoments>(), gameStates,
                gameStates as IRuleWorld ?? throw new InvalidOperationException("The game state service does not run rule mechanics."),
                provider.GetRequiredService<EventMassLedger>(), provider.GetService<TimeProvider>() ?? TimeProvider.System,
                customEvents: provider.GetRequiredService<CustomEventRunner>(), failed: provider.GetService<Action<RuleFailure>>(), worldEvents: provider.GetService<WorldEventRules>());
        });
    }

    public static IServiceCollection AddKnowDirections(this IServiceCollection services)
    {
        var knownDirections = new Dictionary<Direction, IPointAxis>(new List<KeyValuePair<Direction, IPointAxis>>
        {
            DefaultDirections.Up,
            DefaultDirections.Down,
            DefaultDirections.Left,
            DefaultDirections.Right
        });

        services.AddKnowDirections(knownDirections);
        return services;
    }
    public static IServiceCollection AddKnowDirections(this IServiceCollection services, IEnumerable<KeyValuePair<Direction, IPointAxis>> directions)
    {
        var knownDirections = new Dictionary<Direction, IPointAxis>(directions);
        services.AddSingleton<IReadOnlyDictionary<Direction, IPointAxis>>(knownDirections);
        services.AddSingleton<IKnowDirectionsService, KnowDirectionsService>();
        return services;
    }
}