using Domain.Game.Rules;
using Application.Manager.Api.Gameplay;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Application.Manager.Api.Accounts.OAuth;
using Application.Manager.Api.Persistence;

namespace Application.Manager.Api.Accounts;

public static class AccountsServiceCollectionExtensions
{
    /// <summary>The JSON file accounts are kept in. Empty or missing: memory only, gone at restart (like the gameplay config store).</summary>
    public const string StorePathKey = "AccountsConfiguration:StorePath";

    /// <summary>The secret that keys the hash of social account ids. Keep it: changing it makes every social account look new.</summary>
    public const string LoginPepperKey = "AccountsConfiguration:LoginPepper";

    /// <summary>The JSON file stats and unlocked achievements are kept in. Empty or missing: memory only, gone at restart.</summary>
    public const string StatsPathKey = "AccountsConfiguration:StatsPath";

    /// <summary>
    /// The manager-side settings groups (<see cref="AccountSettings"/>), read live from the gameplay config store when there is one, else the defaults.
    /// Added once, by whichever of the accounts and the cosmetic drops is wired first.
    /// </summary>
    public static IServiceCollection AddAccountSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(provider => provider.GetService<Gameplay.IGameplayConfigStore>() is { } store
            ? new AccountSettings(store)
            : AccountSettings.Defaults);
        return services;
    }

    /// <summary>Everything <see cref="AccountService"/> and <see cref="AchievementService"/> need, as singletons.</summary>
    public static IServiceCollection AddAccounts(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.TryAddSingleton(TimeProvider.System);
        services.AddDatabase(configuration);
        services.AddAccountSettings();
        if (configuration.HasDatabase())
            services.AddSingleton<IAccountStore, EfAccountStore>();
        else
            services.AddSingleton<IAccountStore>(provider =>
                new FileAccountStore(configuration[StorePathKey], provider.GetService<ILoggerFactory>()?.CreateLogger<FileAccountStore>()));
        if (configuration.HasDatabase())
            services.AddSingleton<IRoleStore, EfRoleStore>();
        else
            services.AddSingleton<IRoleStore, MemoryRoleStore>();
        services.AddSingleton<IWordFilter>(SimpleWordFilter.Default);
        services.AddSingleton(_ => new RecoveryPhrase());
        services.AddSingleton(_ => new SecretHasher());
        services.AddSingleton(provider => AccountThrottles.Create(provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton(provider => new AccountService(
            provider.GetRequiredService<IAccountStore>(),
            provider.GetRequiredService<AccountThrottles>(),
            provider.GetRequiredService<IWordFilter>(),
            provider.GetRequiredService<RecoveryPhrase>(),
            provider.GetRequiredService<SecretHasher>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetService<ILogger<AccountService>>(),
            loginPepper: configuration[LoginPepperKey]));
        services.AddSingleton(configuration.GetSection(OAuthOptions.SectionName).Get<OAuthOptions>() ?? new OAuthOptions());
        services.AddHttpClient<IOAuthClient, HttpOAuthClient>(client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton(provider => new OAuthService(
            provider.GetRequiredService<OAuthOptions>(),
            provider.GetRequiredService<IOAuthClient>(),
            provider.GetRequiredService<AccountService>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetService<ILogger<OAuthService>>()));
        if (configuration.HasDatabase())
            services.AddSingleton<IStatsStore, EfStatsStore>();
        else
            services.AddSingleton<IStatsStore>(provider =>
                new FileStatsStore(configuration[StatsPathKey], provider.GetService<ILoggerFactory>()?.CreateLogger<FileStatsStore>()));
        if (configuration.HasDatabase())
            services.AddSingleton<IAchievementCatalog>(provider => new EfAchievementCatalog(
                provider.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<SnakeDbContext>>(), provider.GetRequiredService<TimeProvider>()));
        else
            services.AddSingleton<IAchievementCatalog, CodeAchievementCatalog>();
        if (configuration.HasDatabase())
        {
            services.AddSingleton<IWalletStore, EfWalletStore>();
            services.AddSingleton<ICosmeticCatalog>(provider => new EfCosmeticCatalog(
                provider.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<SnakeDbContext>>(), provider.GetRequiredService<TimeProvider>()));
        }
        else
        {
            services.AddSingleton<IWalletStore, MemoryWalletStore>();
            services.AddSingleton<ICosmeticCatalog, CodeCosmeticCatalog>();
        }
        if (configuration.HasDatabase())
            services.AddSingleton<IProgressStore, EfProgressStore>();
        else
            services.AddSingleton<IProgressStore, MemoryProgressStore>();
        services.AddSingleton(provider => new ProgressionService(provider.GetRequiredService<IProgressStore>(), provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<AccountSettings>()));
        if (configuration.HasDatabase())
            services.AddSingleton<ISkillStore, EfSkillStore>();
        else
            services.AddSingleton<ISkillStore, MemorySkillStore>();
        services.AddSingleton(provider =>
        {
            // The tree of the gameplay config in force (skillTree.*, docs/GAME_SETTINGS.md): the game servers read the same numbers.
            var gameplay = provider.GetService<IGameplayConfigStore>();
            return new SkillService(provider.GetRequiredService<ISkillStore>(), provider.GetRequiredService<ProgressionService>(),
                () => gameplay is null ? SkillTree.Default : SkillTree.Of(gameplay.Current.Config.SkillTree ?? SkillTreeSettings.Defaults),
                () => gameplay?.Current.Config.BotBrain ?? BotBrainOptions.Defaults);
        });
        if (configuration.HasDatabase())
            services.AddSingleton<IControlPreferenceStore, EfControlPreferenceStore>();
        else
            services.AddSingleton<IControlPreferenceStore, MemoryControlPreferenceStore>();
        services.AddSingleton(provider => new ControlPreferenceService(provider.GetRequiredService<IControlPreferenceStore>(), provider.GetRequiredService<IAccountStore>(),
            provider.GetRequiredService<TimeProvider>(), provider.GetService<ILogger<ControlPreferenceService>>()));
        services.AddSingleton(provider => new CosmeticsService(
            provider.GetRequiredService<IWalletStore>(), provider.GetRequiredService<ICosmeticCatalog>(), provider.GetRequiredService<TimeProvider>(),
            stats: provider.GetRequiredService<IStatsStore>(), settings: provider.GetRequiredService<AccountSettings>()));
        services.AddSingleton(provider => new AchievementService(
            provider.GetRequiredService<IAccountStore>(),
            provider.GetRequiredService<IStatsStore>(),
            provider.GetRequiredService<TimeProvider>(),
            logger: provider.GetService<ILogger<AchievementService>>(),
            catalog: provider.GetRequiredService<IAchievementCatalog>(),
            career: new BotCareer(provider.GetRequiredService<AccountSettings>()),
            cosmetics: provider.GetRequiredService<CosmeticsService>(),
            progression: provider.GetRequiredService<ProgressionService>()));
        if (configuration.HasDatabase())
            services.AddSingleton<IKeptLifeStore, EfKeptLifeStore>();
        else
            services.AddSingleton<IKeptLifeStore, MemoryKeptLifeStore>();
        services.AddSingleton(provider => new KeptLifeService(
            provider.GetRequiredService<IKeptLifeStore>(),
            provider.GetRequiredService<AccountSettings>(),
            provider.GetRequiredService<AchievementService>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetService<ILogger<KeptLifeService>>()));
        if (configuration.HasDatabase())
            services.AddSingleton<IScoreBoardStore, EfScoreBoardStore>();
        else
            services.AddSingleton<IScoreBoardStore, MemoryScoreBoardStore>();
        services.AddSingleton(provider => new ScoreIntake(
            provider.GetRequiredService<IAccountStore>(),
            provider.GetRequiredService<IScoreBoardStore>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IWordFilter>()));
        services.AddSingleton(provider => new BotAccountService(provider.GetRequiredService<IAccountStore>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton(provider => new BadgeService(provider.GetRequiredService<AchievementService>(), provider.GetRequiredService<IStatsStore>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton(provider => new PlayerDirectory(
            provider.GetRequiredService<IAccountStore>(),
            provider.GetRequiredService<IStatsStore>(),
            provider.GetRequiredService<AchievementService>(),
            provider.GetRequiredService<BadgeService>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ProgressionService>()));
        services.AddSingleton(provider => new BadgeCatalog(
            provider.GetRequiredService<AchievementService>(),
            provider.GetRequiredService<BadgeService>(),
            provider.GetRequiredService<PlayerDirectory>(),
            provider.GetRequiredService<IStatsStore>()));
        services.AddSingleton(provider => new LeaderboardService(
            provider.GetRequiredService<IAccountStore>(),
            provider.GetRequiredService<IStatsStore>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IScoreBoardStore>(),
            provider.GetRequiredService<BadgeService>(),
            provider.GetRequiredService<ProgressionService>()));
        return services;
    }
}
