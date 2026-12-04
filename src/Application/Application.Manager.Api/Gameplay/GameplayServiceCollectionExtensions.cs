using Application.Manager.Api.Persistence;
using Domain.Game.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Application.Manager.Api.Gameplay;

public static class GameplayServiceCollectionExtensions
{
    /// <summary>The file the gameplay config lives in without a database, and is read from once to fill an empty database.</summary>
    public const string StorePathKey = "GameplayConfiguration:StorePath";

    /// <summary>The named HTTP client the game styles are read from GitHub with.</summary>
    public const string GameStylesHttpClient = "game-styles";

    /// <summary>
    /// The gameplay config store: the database tables when a connection string is configured (an empty database is filled from the old gameplay file
    /// when it exists, else the defaults), else the file (or memory only, with no path).
    /// </summary>
    public static IServiceCollection AddGameplayConfig(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddDatabase(configuration);
        services.AddSingleton<IGameplayConfigStore>(provider => configuration.HasDatabase()
            ? new EfGameplayConfigStore(
                provider.GetRequiredService<IDbContextFactory<SnakeDbContext>>(),
                provider.GetService<TimeProvider>() ?? TimeProvider.System,
                () => SeedFromFile(configuration[StorePathKey], provider.GetService<ILoggerFactory>()),
                provider.GetService<ILoggerFactory>()?.CreateLogger<EfGameplayConfigStore>())
            : new GameplayConfigStore(configuration[StorePathKey], provider.GetService<ILoggerFactory>()?.CreateLogger<GameplayConfigStore>()));
        services.AddSingleton<CustomEventsAdmin>(provider => new CustomEventsAdmin(
            provider.GetRequiredService<IGameplayConfigStore>(), provider.GetService<Rooms.RoomAdminService>()));
        services.AddGameSettings();
        return services;
    }

    /// <summary>
    /// The game settings service (docs/GAME_SETTINGS.md) over the gameplay config store, writing to the change log when there is one. Added once, by whichever
    /// of the gameplay config and the MCP server is wired first.
    /// </summary>
    public static IServiceCollection AddGameSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IGameSettingsService>(provider => new GameSettingsService(
            provider.GetRequiredService<IGameplayConfigStore>(), provider.GetService<Mcp.McpChangeLog>(), provider.GetService<ILogger<GameSettingsService>>()));
        // The rule mechanics (docs/RULE_MECHANICS.md): the Mechanics tab and the MCP tools go through it, and it writes to the same change log.
        services.TryAddSingleton(provider => new RuleMechanicsAdmin(
            provider.GetRequiredService<IGameplayConfigStore>(), provider.GetService<Mcp.McpChangeLog>(), provider.GetService<ILogger<RuleMechanicsAdmin>>()));
        // Presets, export and import (the table gameplay_presets with a database, else memory), and the change log read by key.
        services.TryAddSingleton<IGameplayPresetStore>(provider => provider.GetService<IDbContextFactory<SnakeDbContext>>() is { } factory
            ? new EfGameplayPresetStore(factory, provider.GetService<ILogger<EfGameplayPresetStore>>())
            : new InMemoryGameplayPresetStore());
        services.TryAddSingleton(provider => new GameSettingsTransfer(provider.GetRequiredService<IGameSettingsService>(), provider.GetRequiredService<IGameplayPresetStore>(),
            provider.GetService<TimeProvider>(), provider.GetService<Mcp.McpChangeLog>()));
        services.TryAddSingleton(provider => new GameSettingsHistory(provider.GetRequiredService<IGameSettingsService>(), provider.GetService<Mcp.McpChangeLog>()));
        // The game styles (docs/GAME_STYLES.md): read live from the repository on GitHub, cached; a test gives its own source.
        services.AddHttpClient(GameStylesHttpClient);
        services.TryAddSingleton<IGameStylesSource>(provider => new GitHubGameStylesSource(
            provider.GetService<IConfiguration>()?.GetSection(GameStylesOptions.SectionName).Get<GameStylesOptions>() ?? new GameStylesOptions(),
            () => provider.GetRequiredService<IHttpClientFactory>().CreateClient(GameStylesHttpClient),
            provider.GetService<TimeProvider>(), provider.GetService<ILogger<GitHubGameStylesSource>>()));
        services.TryAddSingleton(provider => new GameStyles(provider.GetRequiredService<IGameStylesSource>(), provider.GetRequiredService<IGameSettingsService>(),
            provider.GetRequiredService<IGameplayConfigStore>()));
        // The revision pushed: game servers' held requests woken, admin pages told over the manager's hub.
        services.TryAddSingleton<GameplayRevisions>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, GameplayRevisionWatcher>());
        return services;
    }

    private static GameplayConfig SeedFromFile(string? path, ILoggerFactory? loggers)
        => string.IsNullOrWhiteSpace(path) || !File.Exists(path)
            ? GameplayConfig.Defaults
            : new GameplayConfigStore(path, loggers?.CreateLogger<GameplayConfigStore>()).Current.Config;
}
