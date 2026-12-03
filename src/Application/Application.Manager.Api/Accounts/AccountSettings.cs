using Application.Manager.Api.Gameplay;
using Domain.Game.Accounts;
using Domain.Game.Keeping;
using Domain.Game.Rules;

namespace Application.Manager.Api.Accounts;

/// <summary>
/// The manager-side settings groups of the gameplay config (docs/GAME_SETTINGS.md): progression, coins, kept lives, bot careers and cosmetic drops. Each
/// read looks at the config in force (kept in memory by the store), so a change made on the Rules tab or by MCP counts from the next request; nothing is
/// copied at startup. A caller reads a group once per piece of work, so one report is worked out with one set of numbers.
/// </summary>
public sealed class AccountSettings
{
    private readonly Func<GameplayConfig> _config;

    /// <summary>Reads the groups from <paramref name="config"/> each time.</summary>
    public AccountSettings(Func<GameplayConfig> config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _config = config;
    }

    /// <summary>Reads the groups from the config the store has in force.</summary>
    public AccountSettings(IGameplayConfigStore store) : this(() => store.Current.Config)
    {
        ArgumentNullException.ThrowIfNull(store);
    }

    /// <summary>The defaults, for a manager (or a test) with no gameplay config.</summary>
    public static AccountSettings Defaults { get; } = Of(new GameplayConfig());

    /// <summary>Always the groups of <paramref name="config"/>.</summary>
    public static AccountSettings Of(GameplayConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new AccountSettings(() => config);
    }

    public ProgressionOptions Progression => _config().Progression ?? new ProgressionOptions();

    public CoinOptions Coins => _config().Coins ?? new CoinOptions();

    public LifeKeepingOptions KeptLives => _config().KeptLives ?? new LifeKeepingOptions();

    public BotCareerOptions BotCareer => _config().BotCareer ?? new BotCareerOptions();

    public CosmeticDropOptions CosmeticDrops => _config().CosmeticDrops ?? new CosmeticDropOptions();
}
