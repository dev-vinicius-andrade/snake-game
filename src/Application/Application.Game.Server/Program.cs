
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Application.Game.Server.Entities.Configurations;
using Application.Game.Server.Hubs;
using Application.Game.Server.Services;
using Application.Game.Server.Stats;
using Application.Game.Server.Workers;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Library.Commons.Api.Contants;
using Library.Commons.Api.Entities;
using Library.Commons.Api.Extensions;
using Library.Commons.Api.Interfaces;
using Library.Commons.Eventbus.RabbitMq.Builders;
using Library.Commons.Game.Domain.Constants;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Entities.Eventbus.Payloads;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Constants;
using Library.Commons.Game.Server.Extensions;
using Library.Extensions.DependencyInjection.Extensions;

namespace Application.Game.Server
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            builder.Host.ConfigureLogger(builder.Logging);
            builder.Configuration.InitializeAppConfiguration(builder.Configuration.GetCurrentDirectoryBasePath("Configurations"));
            var appSettings = builder.Services.AddAppSettings<AppSettings>(builder.Configuration);
            // AllowAll (the default) lets any origin in, as before; off, only AllowedOrigins and AllowedOriginPatterns (docs/ITCH.md).
            var corsPolicyName = builder.Services.AddCorsPolicy(appSettings.CorsConfiguration);
            builder.ConfigureDepencyInjection(appSettings, ConfigureServices);
            var app = builder.Build();
            app.Configure(appSettings, corsPolicyName, Configure);
            await app.RunAsync();
        }
        private static IServiceCollection ConfigureServices(IServiceCollection services, IConfiguration configuration, AppSettings appSettings)
        {

            var jsonSerializerOptions = BuilderJsonSerializerOptions();
            AddDefaultServerServices(services, appSettings,jsonSerializerOptions);
            AddGameServices(services, configuration);
            ConfigureEventbus(services, configuration, appSettings);
            AddJsonSerializerOptions(services);

            services.AddManagementApi(appSettings.ManagementApiConfiguration);
            services.AddJoinTickets();
            services.AddSingleton<PlayerViews>();
            services.AddSingleton<FoodsTold>();
            services.AddSingleton<SnakesTold>();
            services.AddSingleton<CustomEventsTold>();
            services.AddSingleton<Action<Domain.Game.Services.CustomEventFailure>>(provider =>
            {
                var logger = provider.GetRequiredService<Serilog.ILogger>();
                return failure => logger.Warning(failure.Exception, "Custom event {EventId} in room {RoomId} was ended: {Reason}{SwitchedOff}", failure.EventId,
                    failure.Room, failure.Reason, failure.SwitchedOff ? " (switched off on this server until the config changes)" : "");
            });
            services.AddSingleton<Action<Domain.Game.Services.RuleFailure>>(provider =>
            {
                var logger = provider.GetRequiredService<Serilog.ILogger>();
                return failure => logger.Warning(failure.Exception, "Rule mechanic {RuleId} in room {RoomId} was ended: {Reason}{SwitchedOff}", failure.RuleId,
                    failure.Room, failure.Reason, failure.SwitchedOff ? " (switched off on this server until the config changes)" : "");
            });
            services.AddAccountStats(appSettings.ManagementApiConfiguration);
            AddLifeKeeping(services, configuration, appSettings);

            return services;
        }

        /// <summary>
        /// Keeping lives (docs/GAME_DESIGN.md, 5c): the grace of a dropped snake, the lives held by the manager, and the hand-over when the server is told to
        /// stop. Registered last, so the hand-over is stopped first, while the game loop and the hub still run; the host waits for it up to 25 seconds
        /// (the pod is given 45, deploy/homelab/values/game-server.yaml). The grace and the time between steps away are the settings group keptLives of the
        /// gameplay config (docs/GAME_SETTINGS.md): the defaults until the manager's config is fetched, then what it says.
        /// </summary>
        private static void AddLifeKeeping(IServiceCollection services, IConfiguration configuration, AppSettings appSettings)
        {
            services.AddSingleton(new Domain.Game.Settings.LiveSettings<Domain.Game.Keeping.LifeKeepingOptions>(new Domain.Game.Keeping.LifeKeepingOptions()));
            Keeping.ManagerKeptLivesClient.Register(services, appSettings.ManagementApiConfiguration);
            services.AddSingleton(provider => new Keeping.LifeKeeper(
                provider.GetRequiredService<Keeping.IKeptLivesClient>(), provider.GetRequiredService<TimeProvider>(),
                provider.GetService<Library.Commons.Game.Domain.Interfaces.Services.IStatsReporter>(), provider.GetService<ILogger<Keeping.LifeKeeper>>()));
            services.AddHostedService<Keeping.KeepLivesOnShutdown>();
            services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(25));
        }

        private static JsonSerializerOptions BuilderJsonSerializerOptions()
        {
            return GameJsonOptions.Create();
        }

        private static void AddJsonSerializerOptions(IServiceCollection services, JsonSerializerOptions? jsonSerializerOptions=null)
        {
            services.AddJsonSerializeOptions(() => jsonSerializerOptions??BuilderJsonSerializerOptions());
        }

        private static void AddDefaultServerServices(IServiceCollection services, AppSettings appSettings,
            JsonSerializerOptions? jsonSerializerOptions=null)
        {
            services.AddSignalR(c => { c.EnableDetailedErrors = true;
                })
                .AddJsonProtocol(c => c.PayloadSerializerOptions = jsonSerializerOptions ?? BuilderJsonSerializerOptions());
            services.AddHealthChecks();
            services.AddRequestExceptionHandler<IRequestExceptionHandler, Handlers.ExceptionHandler>();
        }

        private static void AddGameServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddGameServices(
                perkOptions: configuration.GetSection(PerkOptions.SectionName).Get<PerkOptions>(),
                prizeOptions: configuration.GetSection(PrizeOptions.SectionName).Get<PrizeOptions>(),
                // The bots are the settings groups bots and botBrain of the gameplay config (docs/GAME_SETTINGS.md): the defaults until it is fetched.
                // The old section BotConfiguration is not read any more.
                worldEventOptions: configuration.GetSection(WorldEventOptions.SectionName).Get<WorldEventOptions>());
            services.AddGameState();
            services.AddRooms();
            services.AddPlayers();
            services.AddPlayerRooms();
            services.AddServerConfiguration(configuration);
            services.AddSnakeConfiguration(configuration,$"{ServerConfiguration.SectionName}:{SnakeConfiguration.SectionName}");
            services.AddSingleton<GameplayApplier>(provider => new GameplayApplier(
                provider.GetRequiredService<PerkRules>(), provider.GetRequiredService<PrizeRules>(), provider.GetRequiredService<RoomLifetimeSettings>(),
                provider.GetRequiredService<WorldEventRules>(), provider.GetRequiredService<Serilog.ILogger>(),
                provider.GetRequiredService<Domain.Game.Services.CustomEventCatalog>(),
                provider.GetRequiredService<Domain.Game.Settings.LiveSettings<SnakeRulesOptions>>(),
                provider.GetRequiredService<Domain.Game.Settings.LiveSettings<MassDamageOptions>>(),
                food: provider.GetRequiredService<Domain.Game.Settings.LiveSettings<FoodOptions>>(),
                roomMap: provider.GetRequiredService<Domain.Game.Settings.LiveSettings<RoomMapOptions>>(),
                spawn: provider.GetRequiredService<Domain.Game.Settings.LiveSettings<SpawnOptions>>(),
                survival: provider.GetRequiredService<Domain.Game.Settings.LiveSettings<SurvivalOptions>>(),
                keptLives: provider.GetRequiredService<Domain.Game.Settings.LiveSettings<Domain.Game.Keeping.LifeKeepingOptions>>(),
                skillTree: provider.GetRequiredService<Domain.Game.Settings.LiveSettings<SkillTreeSettings>>(),
                ruleMechanics: provider.GetRequiredService<Domain.Game.Services.RuleMechanicCatalog>(),
                bots: provider.GetRequiredService<Domain.Game.Settings.LiveSettings<BotOptions>>(),
                botBrain: provider.GetRequiredService<Domain.Game.Settings.LiveSettings<BotBrainOptions>>()));
            services.AddSingleton<IEventTriggers, EventTriggers>();
            services.AddSingleton<RoomGameplayService>();
            services.AddHostedService<GameplaySyncWorkerService>();
            services.AddHostedService<BotNamesSyncWorkerService>();
            services.AddSingleton<Stats.ScoreReports>();
            services.AddSingleton<Library.Commons.Game.Domain.Interfaces.Services.IScoreReporter>(provider => provider.GetRequiredService<Stats.ScoreReports>());
            services.AddHostedService<ScoreReportWorkerService>();
            services.AddHostedService<BadgeSyncWorkerService>();
            services.AddHostedService<FoodGeneratorWorkerService>();
            services.AddSingleton<JoinRequestHandler>();
            services.AddSingleton<RoomCreateRequestHandler>();
            services.AddSingleton<IRoomClosedNotifier, HubRoomClosedNotifier>();
            services.AddSingleton<RoomCloser>();
            services.AddSingleton<IRoomCloser>(provider => provider.GetRequiredService<RoomCloser>());
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<EmptyRoomReaper>(provider => new EmptyRoomReaper(
                provider.GetRequiredService<IRoomsService>(), provider.GetRequiredService<IPlayerRoomService>(),
                provider.GetRequiredService<IRoomCloser>(), provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<RoomLifetimeSettings>()));
            services.AddHostedService<EmptyRoomReaperWorkerService>();
            services.AddHostedService<EventbusWorkerService>();
            services.AddHostedService<RoomHeartbeatWorkerService>();
            services.AddHostedService<GameWorkerService>();
        }

        private static void ConfigureEventbus(IServiceCollection services, IConfiguration configuration, AppSettings appSettings)
        {
            var builders = new RabbitMqBuilders(new Uri(appSettings.EventbusConfiguration.ConnectionString));
            services.Add(builders.BuildConsumer<PlayerJoinPayload>(builders.Connection).Configure(EventNames.PlayerJoinRequest, declareQueue: false));
            services.Add(builders.BuildConsumer<RoomCreatePayload>(builders.Connection).Configure(EventNames.RoomCreateRequest, declareQueue: false));
        }

        /// <summary>Called by the manager when an administrator deletes a room. Same API key the game server uses toward the manager.</summary>
        private static async Task<IResult> CloseRoomAsync(Guid roomId, HttpContext context, IConfiguration configuration, RoomCloser closer)
        {
            var expected = configuration["AppSettings:ManagementApiConfiguration:ApiKey"];
            var received = context.Request.Headers[AuthConstants.ApiKeyHeaderName].ToString();
            if (string.IsNullOrEmpty(expected) || received != expected) return Results.Unauthorized();
            return await closer.CloseAsync(roomId, cancellationToken: context.RequestAborted) ? Results.NoContent() : Results.NotFound();
        }

        private static bool IsManager(HttpContext context, IConfiguration configuration)
        {
            var expected = configuration["AppSettings:ManagementApiConfiguration:ApiKey"];
            return !string.IsNullOrEmpty(expected) && context.Request.Headers[AuthConstants.ApiKeyHeaderName].ToString() == expected;
        }

        /// <summary>Called by the manager when an administrator changes what a room does with the gameplay.</summary>
        private static IResult SetRoomGameplay(Guid roomId, Dictionary<string, string>? choices, HttpContext context, IConfiguration configuration, RoomGameplayService service)
        {
            if (!IsManager(context, configuration)) return Results.Unauthorized();
            return service.Set(roomId, Library.Commons.Game.Domain.Entities.RoomGameplay.FromMap(choices)) ? Results.NoContent() : Results.NotFound();
        }

        /// <summary>Called by the manager when an administrator starts a world event in a room.</summary>
        private static IResult TriggerRoomEvent(Guid roomId, string kind, HttpContext context, IConfiguration configuration, RoomGameplayService service)
        {
            if (!IsManager(context, configuration)) return Results.Unauthorized();
            return service.Trigger(roomId, kind) switch
            {
                TriggerResult.Started => Results.NoContent(),
                TriggerResult.NotNow => Results.Conflict(),
                TriggerResult.UnknownEvent => Results.BadRequest(),
                _ => Results.NotFound()
            };
        }

        private static void Configure(IApplicationBuilder app, IHostEnvironment env, AppSettings appSettings, CorsPolicyName corsPolicyName)
        {
            app.UseCors(corsPolicyName);
            app.UseHttpsRedirection();

            app.UseAuthorization();
            app.UseRouting();
            app.UseHealthChecks(HealthCheckDefaultValues.HealthCheckPath);
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapHub<GameHub>(endpoints.CreateHubEndPoint(HubEndpoints.Game)).Finally(c =>
                {

                });
                endpoints.MapDelete("/rooms/{roomId:guid}", CloseRoomAsync);
                endpoints.MapPut("/rooms/{roomId:guid}/gameplay", SetRoomGameplay);
                endpoints.MapPost("/rooms/{roomId:guid}/events/{kind}", TriggerRoomEvent);

            });
        }
    }
}