using System.Reflection;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp.Generated;
using Application.Manager.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// Wires the MCP server of the manager (docs/MCP.md), served at <see cref="Path"/> (on the site, <c>/api/mcp</c>), streamable HTTP, stateless, behind
/// <see cref="McpAuthMiddleware"/>. It is always mapped, and answers 404 while no key works (none in the settings, none made on the admin page): the first key
/// made on the page switches it on and revoking the last switches it off, with no restart.
/// </summary>
public static class McpServiceCollectionExtensions
{
    public const string Path = "/mcp";

    public static IServiceCollection AddSnakeMcp(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        var (ring, notes) = McpKeyRing.Load(configuration);
        // For the admin page's MCP tab: what it says about the keys of the settings, and the stored history of changes.
        services.TryAddSingleton(McpOverview.Of(ring, notes));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(provider => new McpChangeLog(provider.GetService<IDbContextFactory<SnakeDbContext>>(), provider.GetRequiredService<TimeProvider>(),
            provider.GetService<ILogger<McpChangeLog>>()));
        // The keys: the ring of the settings (not a service of its own) and the ones made on the admin page.
        services.TryAddSingleton(provider => new McpKeyStore(provider.GetService<IDbContextFactory<SnakeDbContext>>(), provider.GetService<ILogger<McpKeyStore>>()));
        services.TryAddSingleton(provider => new McpKeys(ring, provider.GetRequiredService<McpKeyStore>(), provider.GetRequiredService<TimeProvider>()));
        services.TryAddSingleton<McpKeyAdmin>(provider => new McpKeyAdmin(provider.GetRequiredService<McpKeyStore>(), provider.GetRequiredService<McpKeys>(),
            provider.GetRequiredService<McpChangeLog>(), provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<Library.Commons.Api.Entities.Configurations.AuthConfiguration>>(),
            provider.GetRequiredService<TimeProvider>(), provider.GetService<ILogger<McpKeyAdmin>>()));
        services.AddHttpContextAccessor();
        services.AddSingleton<McpFailureThrottle>();
        services.AddSingleton<McpConfirmTokens>();
        services.AddSingleton<McpGameplayWrites>();
        services.AddSingleton<McpCustomEventWrites>();
        services.AddSingleton<McpAchievementWrites>();
        services.AddSingleton<McpCosmeticWrites>();
        services.AddSingleton<McpGameSettingsWrites>();
        services.AddSingleton<McpRuleMechanicWrites>();
        services.AddGameSettings();
        // Generated tools (docs/MCP.md, "Generated tools"): the sources, the registry that serves them next to the attribute tools, the watcher of the config
        // revision that tells the sources, and the tool collection through which the SDK tells connected clients the list changed.
        services.TryAddSingleton<McpToolCollection>();
        services.TryAddSingleton(provider => new McpConfigRevisionWatcher(provider.GetRequiredService<IGameplayConfigStore>(),
            provider.GetRequiredService<TimeProvider>(), provider.GetService<ILogger<McpConfigRevisionWatcher>>()));
        services.AddHostedService(provider => provider.GetRequiredService<McpConfigRevisionWatcher>());
        services.AddSingleton<IMcpGeneratedToolSource>(provider => new GameSettingsToolSource(provider.GetRequiredService<IGameSettingsService>(),
            provider.GetRequiredService<McpGameSettingsWrites>(), provider.GetRequiredService<McpConfigRevisionWatcher>()));
        services.AddSingleton<IMcpGeneratedToolSource>(provider => new RuleMechanicToolSource(provider.GetRequiredService<RuleMechanicsAdmin>(),
            provider.GetRequiredService<McpRuleMechanicWrites>(), provider.GetRequiredService<McpConfigRevisionWatcher>()));
        services.TryAddSingleton(provider => new McpGeneratedTools(provider.GetServices<IMcpGeneratedToolSource>(), provider.GetRequiredService<McpToolCollection>(),
            provider.GetService<ILogger<McpGeneratedTools>>()));
        // The SDK fills the server's tool collection with the attribute tools; they are moved into ours, which can say the list changed.
        services.AddOptions<McpServerOptions>().PostConfigure<McpToolCollection>((options, collection) =>
        {
            if (ReferenceEquals(options.ToolCollection, collection)) return;
            foreach (var tool in options.ToolCollection ?? []) collection.TryAdd(tool);
            options.ToolCollection = collection;
        });
        services.AddSingleton<McpGamePresetWrites>();
        var version = typeof(McpServiceCollectionExtensions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0";
        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "snake-game-manager", Version = version };
                options.ServerInstructions = McpDescriptions.Instructions;
            })
            .WithHttpTransport(options => options.Stateless = true)
            .WithRequestFilters(filters =>
            {
                filters.AddListToolsFilter(McpToolGate.ListFilter);
                filters.AddCallToolFilter(McpToolGate.CallFilter);
            })
            // Typed as IEnumerable<Type> on purpose: a list would bind to the generic WithTools<T>(target) overload and register no tool at all.
            .WithTools((IEnumerable<Type>)McpToolGate.ToolTypes, McpResults.Json)
            // The generated tools: listed after the attribute tools, and called when the name is not an attribute tool's.
            .WithListToolsHandler(McpGeneratedTools.ListHandler)
            .WithCallToolHandler(McpGeneratedTools.CallHandler)
            // Stateless, so the only way to tell a client its tools changed is the stream of its own subscriptions/listen request (MCP 2026-07-28).
            .WithSubscriptionsListenHandler(McpToolListListener.ListenHandler);
        return services;
    }

    /// <summary>Puts the key check in front of <see cref="Path"/>, and logs why configured MCP keys were left out.</summary>
    public static IApplicationBuilder UseSnakeMcp(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var logger = app.ApplicationServices.GetService<ILoggerFactory>()?.CreateLogger(typeof(McpServiceCollectionExtensions).FullName!);
        var configuration = app.ApplicationServices.GetService<IConfiguration>();
        if (configuration is not null)
            foreach (var note in McpKeyRing.Load(configuration).Notes) logger?.LogWarning("{Note}", note);
        if (app.ApplicationServices.GetService<McpKeys>() is not { } keys) return app;
        if (keys.Settings.IsEmpty)
            logger?.LogInformation("The MCP server at {Path} has no key in the settings: it answers 404 until a key is made on the admin page", Path);
        else
            logger?.LogInformation("The MCP server is on at {Path}", Path);
        return app.UseWhen(http => http.Request.Path.StartsWithSegments(Path), branch => branch.UseMiddleware<McpAuthMiddleware>());
    }

    /// <summary>Maps <see cref="Path"/>, always: the key check in front of it answers 404 while no key works.</summary>
    public static IEndpointRouteBuilder MapSnakeMcp(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        if (endpoints.ServiceProvider.GetService<McpKeys>() is not null) endpoints.MapMcp(Path);
        return endpoints;
    }
}
