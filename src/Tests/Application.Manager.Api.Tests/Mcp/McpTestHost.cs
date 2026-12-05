using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Entities.Configurations;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Telemetry;
using Library.Commons.Api.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// The manager's MCP server on an in-memory web host, wired as <c>Program</c> wires it (<c>AddSnakeMcp</c>, <c>UseSnakeMcp</c>, <c>MapSnakeMcp</c>) over the
/// manager's own services in memory, and spoken to with the SDK's own MCP client.
/// </summary>
internal sealed class McpTestHost : IAsyncDisposable
{
    // Test values only: made up for these tests, never a real key.
    public const string ReadKey = "test-read-key-0123456789abcdefghijklmnopqrstuvwxyz";
    public const string AdminKey = "test-admin-key-0123456789abcdefghijklmnopqrstuvwxyz";
    public const string SiteAdminKey = "test-site-admin-key-0123456789abcdefghijklmnopqrstuvwxyz";

    private readonly WebApplication _app;

    private McpTestHost(WebApplication app, FakeTimeProvider time, LogCapture logs, IGameServerClient servers)
    {
        Servers = servers;
        _app = app;
        Time = time;
        Logs = logs;
        Http = app.GetTestClient();
    }

    /// <summary>The game servers as the manager calls them: nothing answers unless a test says so.</summary>
    public IGameServerClient Servers { get; }

    public FakeTimeProvider Time { get; }
    public LogCapture Logs { get; }
    public HttpClient Http { get; }
    public IServiceProvider Services => _app.Services;
    public IGameplayConfigStore Store => Services.GetRequiredService<IGameplayConfigStore>();

    public static Dictionary<string, string?> Keys() => new()
    {
        [McpKeyRing.ReadKeysKey + ":0"] = ReadKey,
        [McpKeyRing.AdminKeysKey + ":0"] = AdminKey,
        ["AuthConfiguration:AdminApiKeys:0"] = SiteAdminKey,
    };

    public static async Task<McpTestHost> StartAsync(Dictionary<string, string?>? settings = null, IDbContextFactory<SnakeDbContext>? database = null,
        IAchievementCatalog? achievements = null, ICosmeticCatalog? cosmetics = null, Action<IServiceCollection>? configure = null)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var logs = new LogCapture();
        var servers = Substitute.For<IGameServerClient>();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(settings ?? Keys());
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);
        var services = builder.Services;
        services.AddSingleton<TimeProvider>(time);
        services.AddSingleton<IGameplayConfigStore>(new GameplayConfigStore());
        services.AddSingleton<RoomRegistry>();
        services.AddSingleton(servers);
        services.AddSingleton<RoomAdminService>();
        services.AddSingleton<CustomEventsAdmin>(provider => new CustomEventsAdmin(provider.GetRequiredService<IGameplayConfigStore>(), provider.GetRequiredService<RoomAdminService>()));
        services.AddSingleton<PerfReportStore>();
        services.AddSingleton(new SimulatedRooms(new SimulatedRoomsOptions()));
        if (database is not null) services.AddSingleton(database);
        services.AddApiKeyAuth(builder.Configuration);
        services.AddAccounts(builder.Configuration);
        // The catalog the achievements are written to: the accounts have the code's own list (read only) unless a test gives a database one.
        if (achievements is not null) services.AddSingleton(achievements);
        if (cosmetics is not null) services.AddSingleton(cosmetics);
        services.AddControllers().AddApplicationPart(typeof(AdminMcpController).Assembly);
        // A test's own services, before the server's, so they win where the server only adds what is missing (a game settings service with its own schema).
        configure?.Invoke(services);
        services.AddSnakeMcp(builder.Configuration);
        var ruleCheckRateLimit = builder.Configuration.GetSection(RuleCheckRateLimitOptions.SectionName)
            .Get<RuleCheckRateLimitOptions>() ?? new RuleCheckRateLimitOptions();
        services.AddRateLimiter(options =>
        {
            options.AddPolicy("RuleCheck", context =>
            {
                var key = context.Request.Headers[AdminAuth.HeaderName].ToString();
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
        var app = builder.Build();
        app.UseRouting();
        app.UseRateLimiter();
        app.UseSnakeMcp();
        app.UseEndpoints(endpoints =>
        {
            endpoints.MapControllers();
            endpoints.MapSnakeMcp();
        });
        await app.StartAsync();
        return new McpTestHost(app, time, logs, servers);
    }

    public Task<McpClient> ClientAsync(string key)
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(Http.BaseAddress!, McpServiceCollectionExtensions.Path),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + key },
        }, Http, NullLoggerFactory.Instance, ownsHttpClient: false);
        return McpClient.CreateAsync(transport);
    }

    public static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}

internal sealed class LogCapture : ILoggerProvider
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(this);

    public void Dispose()
    {
    }

    private sealed class Logger(LogCapture owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => owner.Lines.Enqueue(formatter(state, exception) + (exception is null ? "" : " " + exception));
    }
}
