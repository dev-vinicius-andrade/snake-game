using Domain.Game.Accounts;
using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>
/// Tells whether a bot did enough to stop (docs/BOTS.md), by the numbers of <see cref="BotCareerOptions"/> (the owner-only settings group
/// <c>botCareer</c> of the gameplay config), read at each call. The limits of a bot come from its account id, so they are always the same for it.
/// </summary>
public sealed class BotCareer
{
    private readonly AccountSettings _settings;

    public BotCareer(AccountSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    /// <summary>Always these numbers.</summary>
    public BotCareer(BotCareerOptions options) : this(AccountSettings.Of(new Domain.Game.Rules.GameplayConfig { BotCareer = options ?? throw new ArgumentNullException(nameof(options)) }))
    {
    }

    public bool IsOver(Guid accountId, AccountStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        var options = _settings.BotCareer;
        if (!options.Enabled) return false;
        var share = ShareOf(accountId, options.Spread);
        return stats.Unlocked.Count >= Limit(options.MaxAchievements, share)
               || stats.ValueOf(StatKeys.BestScore) >= Limit(options.MaxBestScore, share)
               || stats.ValueOf(StatKeys.Games) >= Limit(options.MaxGames, share);
    }

    private static double Limit(long about, double share) => Math.Max(1, about * share);

    /// <summary>What this bot's limits are of the ones in the settings: 1 minus the spread to 1 plus the spread.</summary>
    private static double ShareOf(Guid accountId, double spread)
    {
        spread = Math.Clamp(spread, 0, 1);
        var bytes = accountId.ToByteArray();
        var unit = (BitConverter.ToUInt32(bytes, 0) ^ BitConverter.ToUInt32(bytes, 8)) / (double)uint.MaxValue;
        return 1 - spread + 2 * spread * unit;
    }
}
