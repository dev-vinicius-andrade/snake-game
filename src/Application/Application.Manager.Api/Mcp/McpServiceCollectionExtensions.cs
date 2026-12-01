using System.Reflection;
using Application.Manager.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// Wires the MCP server of the manager (docs/MCP.md): off unless an MCP key is configured, and then served at <see cref="Path"/> (on the site,
/// <c>/api/mcp</c>), streamable HTTP, stateless, behind <see cref="McpAuthMiddleware"/>. With no key nothing of it is registered and the path answers 404.
/// </summary>
public static class McpServiceCollectionExtensions
{
    public const string Path = "/mcp";

    public static IServiceCollection AddSnakeMcp(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        var (keys, notes) = McpKeyRing.Load(configuration);
        // For the admin page's MCP tab, on or off: what it says about the keys, and the stored history of changes.
        services.TryAddSingleton(McpOverview.Of(keys, notes));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(provider => new McpChangeLog(provider.GetService<IDbContextFactory<SnakeDbContext>>(), provider.GetRequiredService<TimeProvider>(),
            provider.GetService<ILogger<McpChangeLog>>()));
        if (keys.IsEmpty) return services;
        services.AddSingleton(keys);
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<McpFailureThrottle>();
        services.AddSingleton<McpConfirmTokens>();
        services.AddSingleton<McpGameplayWrites>();
        services.AddSingleton<McpCustomEventWrites>();
        services.AddSingleton<McpAchievementWrites>();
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
            .WithTools((IEnumerable<Type>)McpToolGate.ToolTypes, McpResults.Json);
        return services;
    }

    /// <summary>Puts the key check in front of <see cref="Path"/>, and logs why configured MCP keys were left out. Does nothing more when MCP is off.</summary>
    public static IApplicationBuilder UseSnakeMcp(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var logger = app.ApplicationServices.GetService<ILoggerFactory>()?.CreateLogger(typeof(McpServiceCollectionExtensions).FullName!);
        var configuration = app.ApplicationServices.GetService<IConfiguration>();
        if (configuration is not null)
            foreach (var note in McpKeyRing.Load(configuration).Notes) logger?.LogWarning("{Note}", note);
        if (app.ApplicationServices.GetService<McpKeyRing>() is null)
        {
            logger?.LogInformation("The MCP server is off: no MCP key is configured");
            return app;
        }
        logger?.LogInformation("The MCP server is on at {Path}", Path);
        return app.UseWhen(http => http.Request.Path.StartsWithSegments(Path), branch => branch.UseMiddleware<McpAuthMiddleware>());
    }

    /// <summary>Maps <see cref="Path"/> when MCP is on.</summary>
    public static IEndpointRouteBuilder MapSnakeMcp(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        if (endpoints.ServiceProvider.GetService<McpKeyRing>() is not null) endpoints.MapMcp(Path);
        return endpoints;
    }
}
