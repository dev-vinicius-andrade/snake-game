using Domain.Game.Settings;

namespace Domain.Game.Accounts;

/// <summary>
/// How many coins playing gives and how much cheaper the offer of the day is (docs/COSMETICS.md). The manager reads it from the gameplay config on every
/// report and every look at the shop, so a change counts from the next one; the game servers never use it.
/// </summary>
public sealed record CoinOptions : ISettingsGroup
{
    [Setting("Most coins a life gives", Category = SettingCategories.Coins, Description = "The most coins one life gives by what it did, whatever happened in it (achievements and the daily coins come on top).", Min = 0, Max = 100_000, Step = 5, Unit = SettingUnits.Coins)]
    public int MaxPerLife { get; init; } = 60;

    [Setting("Best score per coin", Category = SettingCategories.Coins, Description = "Mass of the best score of a life for one coin.", Min = 1, Max = 100_000, Step = 1, Unit = SettingUnits.Mass)]
    public int ScorePerCoin { get; init; } = 10;

    [Setting("Coins per kill", Category = SettingCategories.Coins, Description = "Coins each kill gives.", Min = 0, Max = 10_000, Step = 1, Unit = SettingUnits.Coins)]
    public int PerKill { get; init; } = 2;

    [Setting("Coins per feat", Category = SettingCategories.Coins, Description = "Coins each feat of an event gives (a bounty, a maze prize, a zone survived, a boss kill).", Min = 0, Max = 10_000, Step = 1, Unit = SettingUnits.Coins)]
    public int PerFeat { get; init; } = 5;

    [Setting("Foods per coin", Category = SettingCategories.Coins, Description = "Foods eaten for one coin.", Min = 1, Max = 10_000, Step = 1, Unit = SettingUnits.Count)]
    public int FoodsPerCoin { get; init; } = 20;

    [Setting("Seconds per coin", Category = SettingCategories.Coins, Description = "Seconds alive for one coin.", Min = 1, Max = 3600, Step = 1, Unit = SettingUnits.Seconds)]
    public int SecondsPerCoin { get; init; } = 30;

    [Setting("Coins per achievement", Category = SettingCategories.Coins, Description = "Coins each achievement unlocked in a life gives.", Min = 0, Max = 100_000, Step = 5, Unit = SettingUnits.Coins)]
    public int PerAchievement { get; init; } = 25;

    [Setting("Daily coins", Category = SettingCategories.Coins, Description = "Coins the first life of a UTC day that earned coins by what it did gives on top; a life that did nothing does not use the day up.", Min = 0, Max = 100_000, Step = 5, Unit = SettingUnits.Coins)]
    public int Daily { get; init; } = 20;

    [Setting("Offer of the day", Category = SettingCategories.Coins, Description = "How much cheaper the offer of the day is, in percent; 0: no offer.", Min = 0, Max = 100, Step = 5, Unit = SettingUnits.Percent)]
    public int OfferPercent { get; init; } = 30;

    /// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> naming the first setting out of its range.</summary>
    public void EnsureValid() => SettingRanges.EnsureInRange(this);
}
