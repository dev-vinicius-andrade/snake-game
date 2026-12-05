
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Entities.Configurations;
using Application.Manager.Api.Hubs;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Rooms;
using Docker.DotNet;
using Library.Commons.Api.Contants;
using Library.Commons.Api.Entities;
using Library.Commons.Api.Extensions;
using Library.Commons.Eventbus.RabbitMq.Builders;
using Library.Commons.Game.Domain.Constants;
using Library.Commons.Game.Server.Constants;
using Library.Commons.Game.Server.Extensions;
using Library.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using System.Text.Json;
using Library.Commons.Eventbus.RabbitMq.Configurations;
using Library.Commons.Eventbus.RabbitMq.Enums;
using Library.Commons.Eventbus.RabbitMq.Interfaces;
using System.Threading.RateLimiting;

namespace Application.Manager.Api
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
            ConfigureEventbus(services, configuration, appSettings);
            ConfigureRedis(services, appSettings);
            
            services.AddSignalR().AddJsonProtocol();
            services.AddHealthChecks();
            services.AddControllers();
            services.AddEndpointsApiExplorer();
            services.AddSwaggerDocumentation(appSettings.SwaggerConfiguration);
            services.AddDefaultRequestExceptionHandler();
            services.AddApiKeyAuth(configuration);
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<Telemetry.PerfReportStore>();
            services.AddSingleton<RoomRegistry>();
            services.AddSingleton(new SimulatedRooms(configuration.GetSection(SimulatedRoomsOptions.SectionName).Get<SimulatedRoomsOptions>() ?? new SimulatedRoomsOptions()));
            services.AddSingleton<InviteCodeGenerator>();
            services.AddSingleton<IRoomCreatePublisher, EventbusRoomCreatePublisher>();
            services.AddSingleton<RoomCreationService>();
            services.AddHttpClient<IGameServerClient, HttpGameServerClient>(client => client.Timeout = TimeSpan.FromSeconds(5));
            services.AddSingleton<RoomAdminService>();
            services.AddGameplayConfig(configuration);
            services.AddAccounts(configuration);
            services.AddCosmeticDrops(configuration);
            services.AddHostedService<RoomRegistryPruneService>();
            services.AddHostedService<Application.Manager.Api.Accounts.KeptLifeCleanupService>();
            services.AddSnakeMcp(configuration);
            var ruleCheckRateLimit = configuration.GetSection(Entities.Configurations.RuleCheckRateLimitOptions.SectionName)
                .Get<Entities.Configurations.RuleCheckRateLimitOptions>() ?? new Entities.Configurations.RuleCheckRateLimitOptions();
            services.AddRateLimiter(options =>
            {
                options.AddPolicy("RuleCheck", context =>
                {
                    var key = context.Request.Headers[Rooms.AdminAuth.HeaderName].ToString();
                    if (string.IsNullOrEmpty(key))
                        key = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                    return RateLimitPartition.GetSlidingWindowLimiter(key,
                        _ => new SlidingWindowRateLimiterOptions
                        {
                            PermitLimit = ruleCheckRateLimit.PermitLimit,
                            Window = TimeSpan.FromSeconds(ruleCheckRateLimit.WindowSeconds),
                            SegmentsPerWindow = Math.Max(1, ruleCheckRateLimit.WindowSeconds),
                            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                            QueueLimit = 0
                        });
                });
                options.OnRejected = async (context, token) =>
                {
                    context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    await context.HttpContext.Response.WriteAsJsonAsync(new { problems = new[] { "Too many requests. Try again later." } }, token);
                };
            });

            services.AddJsonSerializeOptions(() => new JsonSerializerOptions()
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true,
                WriteIndented = true,
                AllowTrailingCommas = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,

            });
            return services;
        }

        private static void ConfigureRedis(IServiceCollection services, AppSettings appSettings)
        {
            services.AddStackExchangeRedisCache(options =>
            {
                var redisSettings = appSettings.RedisConfiguration;
                options.ConfigurationOptions = new ConfigurationOptions
                {
                    AbortOnConnectFail = false,
                    ChannelPrefix = string.IsNullOrWhiteSpace(redisSettings.ChannelPrefix)
                        ? string.Empty
                        : redisSettings.ChannelPrefix,
                    Password = redisSettings.Password,
                    EndPoints = { { redisSettings.Host, redisSettings.Port ?? 6379 } }
                };
                options.ConnectionMultiplexerFactory = async () =>
                {
                    options.ConfigurationOptions.EndPoints.Add(redisSettings.Host, redisSettings.Port ?? 6379);
                    options.ConfigurationOptions.SetDefaultPorts();
                    var connection = await ConnectionMultiplexer.ConnectAsync(options.ConfigurationOptions);
                    connection.ConnectionRestored += (sender, args) =>
                        Console.WriteLine("Connection to Redis restored...");
                    connection.ConnectionFailed += (_, e) =>
                        Console.WriteLine("Connection to Redis failed...");

                    Console.WriteLine(!connection.IsConnected
                        ? $"Could not stablish connection with redis:{redisSettings.Host}:{redisSettings.Port}"
                        : $"Connection stablished with redis:{redisSettings.Host}:{redisSettings.Port}");

                    return connection;
                };
            });
        }
        private static void ConfigureEventbus(IServiceCollection services, IConfiguration configuration, AppSettings appSettings)
        {
            var builders = new RabbitMqBuilders(new Uri(appSettings.EventbusConfiguration.ConnectionString));
            var setups = new List<IEventbusSetup>
            {
                builders.BuidlEventbusSetup(new RabbitMqPublisherConfiguration
                {
                    Name = EventNames.PlayerJoinRequest,
                    CreateDefaultQueue = true,
                    Durable = true,
                    Type = ExchangeTypeEnum.Fanout,
                    QueuesConfiguration =
                    {
                        new RabbitMqReaderConfiguration()
                        {
                            Name = EventNames.PlayerJoinRequest,
                            Durable = true,
                            AutoDelete = false,
                            Exclusive = false
                        }
                    }

                }),
                builders.BuidlEventbusSetup(new RabbitMqPublisherConfiguration
                {
                    Name = EventNames.RoomCreateRequest,
                    CreateDefaultQueue = true,
                    Durable = true,
                    Type = ExchangeTypeEnum.Fanout,
                    QueuesConfiguration =
                    {
                        new RabbitMqReaderConfiguration()
                        {
                            Name = EventNames.RoomCreateRequest,
                            Durable = true,
                            AutoDelete = false,
                            Exclusive = false
                        }
                    }
                })
            };
            foreach (var setup in setups)
                setup.Configure();

            services.Add(builders.BuildPublisher());
        }

        private static void Configure(IApplicationBuilder app, IHostEnvironment env, AppSettings appSettings, CorsPolicyName corsPolicyName)
        {
            app.UseSwaggerDocumentation(appSettings.SwaggerConfiguration);
            app.ConfigureExceptionHandling(env);
            app.UseCors(corsPolicyName);
            if (env.IsDevelopment())
                app.UseSwaggerDocumentation(appSettings.SwaggerConfiguration);

            app.UseHttpsRedirection();


            app.UseRouting();
            app.UseHealthChecks(HealthCheckDefaultValues.HealthCheckPath);
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseRateLimiter();
            app.UseSnakeMcp();
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();
                endpoints.MapHub<ManagerHub>(endpoints.CreateHubEndPoint(HubEndpoints.Manager));
                endpoints.MapSnakeMcp();
            });
        }

    }
}
