using Domain.Game.Settings;

namespace Domain.Game.Accounts;

/// <summary>
/// When the career of a bot snake ends (docs/BOTS.md). A bot plays far more than a person, so left alone it ends up with records and achievements no
/// person has, which gives it away. Past any of these it stops playing: its account stays as a player that quit, and a new bot under a new name starts
/// from nothing. Read by the manager at each report of a bot's life. **Owner only**: left out of the schema, the values and the whole config for anyone
/// else (docs/research/CONFIG_ENGINE.md, section 4).
/// </summary>
public sealed record BotCareerOptions : ISettingsGroup
{
    [Setting("Bots retire", Category = SettingCategories.Bots, Description = "Off: no bot is ever retired.", OwnerOnly = true)]
    public bool Enabled { get; init; } = true;

    [Setting("Achievements before retiring", Category = SettingCategories.Bots, Description = "Achievements a bot unlocks before it stops, about.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Count, OwnerOnly = true)]
    public int MaxAchievements { get; init; } = 12;

    [Setting("Best score before retiring", Category = SettingCategories.Bots, Description = "The best score a bot reaches before it stops, about.", Min = 1, Max = 10_000_000, Step = 50, Unit = SettingUnits.Mass, OwnerOnly = true)]
    public long MaxBestScore { get; init; } = 600;

    [Setting("Lives before retiring", Category = SettingCategories.Bots, Description = "Lives a bot plays before it stops, about.", Min = 1, Max = 1_000_000, Step = 10, Unit = SettingUnits.Count, OwnerOnly = true)]
    public long MaxGames { get; init; } = 300;

    /// <summary>How far the limits of one bot are from the ones above, 0 to 1: with 0.4 each bot has its own between 60% and 140% of them.</summary>
    [Setting("Spread of the limits", Category = SettingCategories.Bots, Description = "How far each bot's own limits are from the ones above: 0.4 puts them between 60% and 140%, so bots do not all stop at the same numbers.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, OwnerOnly = true)]
    public double Spread { get; init; } = 0.4;

    /// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> naming the first setting out of its range.</summary>
    public void EnsureValid() => SettingRanges.EnsureInRange(this);
}
