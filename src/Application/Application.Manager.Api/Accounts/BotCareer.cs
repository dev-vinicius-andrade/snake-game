using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>
/// When the career of a bot snake ends (docs/BOTS.md). Bound from the <c>BotCareer</c> section. A bot plays far more than a person, so left
/// alone it ends up with records and achievements no person has, which gives it away. Past any of these it stops playing: its account stays
/// as a player that quit, and a new bot under a new name starts from nothing.
/// </summary>
public sealed record BotCareerOptions
{
    public const string SectionName = "BotCareer";

    /// <summary>Off: no bot is ever retired.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Achievements a bot unlocks before it stops, about.</summary>
    public int MaxAchievements { get; init; } = 12;

    /// <summary>The best score a bot reaches before it stops, about.</summary>
    public long MaxBestScore { get; init; } = 600;

    /// <summary>Lives a bot plays before it stops, about.</summary>
    public long MaxGames { get; init; } = 300;

    /// <summary>
    /// How far the limits of one bot are from the ones above, 0 to 1: with 0.4 each bot has its own between 60% and 140% of them, so
    /// they do not all stop at the same numbers.
    /// </summary>
    public double Spread { get; init; } = 0.4;
}

/// <summary>Tells whether a bot did enough to stop. The limits of a bot come from its account id, so they are always the same for it.</summary>
public sealed class BotCareer
{
    private readonly BotCareerOptions _options;

    public BotCareer(BotCareerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    public bool IsOver(Guid accountId, AccountStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        if (!_options.Enabled) return false;
        var share = ShareOf(accountId);
        return stats.Unlocked.Count >= Limit(_options.MaxAchievements, share)
               || stats.ValueOf(StatKeys.BestScore) >= Limit(_options.MaxBestScore, share)
               || stats.ValueOf(StatKeys.Games) >= Limit(_options.MaxGames, share);
    }

    private static double Limit(long about, double share) => Math.Max(1, about * share);

    /// <summary>What this bot's limits are of the ones in the settings: 1 minus the spread to 1 plus the spread.</summary>
    private double ShareOf(Guid accountId)
    {
        var spread = Math.Clamp(_options.Spread, 0, 1);
        var bytes = accountId.ToByteArray();
        var unit = (BitConverter.ToUInt32(bytes, 0) ^ BitConverter.ToUInt32(bytes, 8)) / (double)uint.MaxValue;
        return 1 - spread + 2 * spread * unit;
    }
}
