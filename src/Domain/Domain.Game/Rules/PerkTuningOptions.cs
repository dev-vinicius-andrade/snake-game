using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// The side numbers of the perks (docs/PERKS.md): how the magnet pulls, when a snake that uses its abilities by itself sets them off, and
/// the floors and caps that perks, skills and power-ups of the same effect stack up to. The perk list and its amounts stay in
/// <see cref="PerkOptions"/> with their own editor; these are tuned key by key (<see cref="GameSettings"/>, <c>perkTuning.*</c>).
/// </summary>
public sealed record PerkTuningOptions : ISettingsGroupWithin
{
    /// <summary>The numbers the game always had.</summary>
    public static PerkTuningOptions Defaults { get; } = new();

    /// <summary>World units a magnet pulls food closer to the head each tick.</summary>
    [Setting("Magnet pull a tick", Category = SettingCategories.Perks, Description = "World units a magnet (perk, skill, vacuum burst) pulls food closer to the head each tick.", Min = 0.5, Max = 100, Step = 0.5, Unit = SettingUnits.WorldUnits)]
    public double MagnetPullPerTick { get; init; } = 6;

    /// <summary>A shot closer to the head than this sets off a shield burst of a snake that uses its abilities by itself.</summary>
    [Setting("Shield burst trigger distance", Category = SettingCategories.Perks, Description = "A shot closer to the head than this sets off the shield burst of a snake that uses its abilities by itself.", Min = 0, Max = 2000, Step = 10, Unit = SettingUnits.WorldUnits)]
    public double ShieldTriggerDistance { get; init; } = 120;

    /// <summary>Foods in reach for a vacuum burst to be worth using by itself.</summary>
    [Setting("Vacuum burst trigger foods", Category = SettingCategories.Perks, Description = "Foods in reach for the vacuum burst of a snake that uses its abilities by itself to go off.", Min = 1, Max = 100, Step = 1, Unit = SettingUnits.Count)]
    public int VacuumTriggerFoods { get; init; } = 3;

    /// <summary>The least share of the shot cooldown that is left, whatever reduces it (perks, skills, power-ups).</summary>
    [Setting("Reload floor", Category = SettingCategories.Perks, Description = "The least share of the shot cooldown left, however many reload perks, skills and power-ups stack.", Min = 0.01, Max = 1, Step = 0.01, Unit = SettingUnits.Share)]
    public double MinReloadFactor { get; init; } = 0.2;

    /// <summary>The least share of the mass a shot takes that is still lost, whatever armor stacks up.</summary>
    [Setting("Armor floor", Category = SettingCategories.Perks, Description = "The least share of the mass a shot takes that is still lost, however much armor stacks.", Min = 0.01, Max = 1, Step = 0.01, Unit = SettingUnits.Share)]
    public double MinDamageFactor { get; init; } = 0.2;

    /// <summary>The tightest a volley can be made: precision never folds the fan into one line.</summary>
    [Setting("Precision floor", Category = SettingCategories.Perks, Description = "The least share of the angle between the shots of a volley left, however much precision stacks.", Min = 0.01, Max = 1, Step = 0.01, Unit = SettingUnits.Share)]
    public double MinSpreadFactor { get; init; } = 0.1;

    /// <summary>Most a ratio effect (armor, reload, deep lungs) can be after a tier scaled it: a perk can never make a snake immune.</summary>
    [Setting("Most a tier makes a share", Category = SettingCategories.Perks, Description = "The most a share effect (armor, reload, precision, resistance) can be once a tier multiplied it.", Min = 0.05, Max = 0.99, Step = 0.01, Unit = SettingUnits.Share)]
    public double MaxScaledRatio { get; init; } = 0.95;

    /// <summary>The most extra lives a snake holds from its perks; a perk that gives more is refused.</summary>
    [Setting("Most extra lives", Category = SettingCategories.Perks, Description = "The most extra lives a snake holds from its perks; a perk that gives more is refused.", Min = 1, Max = 20, Step = 1, Unit = SettingUnits.Count)]
    public int MaxExtraLives { get; init; } = 5;

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first number outside its range.</summary>
    public void EnsureValid() => SettingRanges.EnsureInRange(this);

    /// <summary>Throws when a perk of <paramref name="config"/> gives more extra lives than <see cref="MaxExtraLives"/>.</summary>
    public void EnsureValidWithin(GameplayConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        try
        {
            _ = new PerkRules(config.Perks, this);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException(exception.Message, nameof(MaxExtraLives), exception);
        }
    }
}
