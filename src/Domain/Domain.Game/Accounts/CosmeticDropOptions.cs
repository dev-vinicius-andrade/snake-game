using Domain.Game.Settings;

namespace Domain.Game.Accounts;

/// <summary>
/// The cosmetics the manager makes by itself every day (docs/COSMETICS.md, "Drops and uniques"). Read by the manager each time it looks (every few
/// minutes) and by the admin page's samples; the game servers never use it.
/// </summary>
public sealed record CosmeticDropOptions : ISettingsGroup
{
    /// <summary>The most made for one day, whatever the settings say.</summary>
    public const int MaxPerDay = 12;

    [Setting("Make cosmetics", Category = SettingCategories.Coins, Description = "On: the manager makes cosmetics every UTC day (with a database). Off: nothing is made; what was made before stays.")]
    public bool Enabled { get; init; }

    [Setting("Cosmetics a day", Category = SettingCategories.Coins, Description = "Cosmetics made each UTC day that anyone can buy while they are in the shop.", Min = 0, Max = MaxPerDay, Step = 1, Unit = SettingUnits.Count)]
    public int PerDay { get; init; } = 3;

    [Setting("Hours in the shop", Category = SettingCategories.Coins, Description = "How long what was made stays in the shop, from the start of its day.", Min = 1, Max = 720, Step = 1, Unit = SettingUnits.Hours)]
    public int Hours { get; init; } = 48;

    [Setting("A unique one a day", Category = SettingCategories.Coins, Description = "Whether each day also has one cosmetic that only one account can ever own.")]
    public bool Unique { get; init; } = true;

    /// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> naming the first setting out of its range.</summary>
    public void EnsureValid() => SettingRanges.EnsureInRange(this);
}
