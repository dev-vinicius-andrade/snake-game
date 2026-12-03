using Domain.Game.Settings;
using Domain.Game.Settings.Formulas;

namespace Domain.Game.Rules;

/// <summary>
/// The numbers of the damage model, where a snake's mass is its life (<see cref="MassDamageRules"/>, docs/GAME_DESIGN.md). Shares are of
/// the target's mass; minimums and gains are in mass.
/// </summary>
public sealed record MassDamageOptions : ISettingsGroup
{
    /// <summary>The share of its mass a hit on the body takes between snakes of the same size.</summary>
    [Setting("Body hit share", Category = SettingCategories.Damage, Description = "Share of its mass a hit on the body takes between snakes of the same size.", Min = 0.001, Max = 1, Step = 0.005, Unit = SettingUnits.Share)]
    public double BodyShare { get; init; } = 0.08;

    /// <summary>The least mass a hit on the body takes.</summary>
    [Setting("Body hit least", Category = SettingCategories.Damage, Description = "The least mass a hit on the body takes.", Min = 0, Max = 1000, Step = 1, Unit = SettingUnits.Mass)]
    public long BodyMinimum { get; init; } = 3;

    /// <summary>The largest share of its mass a hit on the body takes, however much bigger the shooter is.</summary>
    [Setting("Body hit most", Category = SettingCategories.Damage, Description = "The largest share of its mass a hit on the body takes, however much bigger the shooter is.", Min = 0.001, Max = 1, Step = 0.005, Unit = SettingUnits.Share)]
    public double BodyMaxShare { get; init; } = 0.20;

    /// <summary>The share of its mass a hit on the head takes between snakes of the same size.</summary>
    [Setting("Head hit share", Category = SettingCategories.Damage, Description = "Share of its mass a hit on the head takes between snakes of the same size.", Min = 0.001, Max = 1, Step = 0.005, Unit = SettingUnits.Share)]
    public double HeadShare { get; init; } = 0.25;

    /// <summary>The least mass a hit on the head takes.</summary>
    [Setting("Head hit least", Category = SettingCategories.Damage, Description = "The least mass a hit on the head takes.", Min = 0, Max = 1000, Step = 1, Unit = SettingUnits.Mass)]
    public long HeadMinimum { get; init; } = 10;

    /// <summary>The largest share of its mass a hit on the head takes, however much bigger the shooter is. 1: a big enough shooter kills.</summary>
    [Setting("Head hit most", Category = SettingCategories.Damage, Description = "The largest share of its mass a hit on the head takes, however much bigger the shooter is; 1 lets a big enough shooter kill.", Min = 0.001, Max = 1, Step = 0.005, Unit = SettingUnits.Share)]
    public double HeadMaxShare { get; init; } = 0.60;

    /// <summary>How much the sizes count: a share is multiplied by (shooter size / target size) to this power. 0: sizes do not count.</summary>
    [Setting("Size ratio power", Category = SettingCategories.Damage, Description = "A share is multiplied by (shooter size / target size) to this power; 0: sizes do not count.", Min = 0, Max = 3, Step = 0.05)]
    public double SizeRatioExponent { get; init; } = 0.5;

    /// <summary>Mass a second that each point of regeneration gives.</summary>
    [Setting("Regeneration per point", Category = SettingCategories.Healing, Description = "Mass a second each point of regeneration gives.", Min = 0, Max = 10, Step = 0.01, Unit = SettingUnits.Mass)]
    public double RegenerationMassPerPoint { get; init; } = 0.05;

    /// <summary>The points of a heal (a heal pulse, a script's heal) that give back what one hit on the body by a snake of the same size takes.</summary>
    [Setting("Heal points per body hit", Category = SettingCategories.Healing, Description = "Points of a heal that give back what one body hit by a snake of the same size takes.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Count)]
    public double HealPointsPerBodyHit { get; init; } = 40;

    /// <summary>
    /// The most mass one heal gives, whatever the snake's size and the points of the heal: a heal answers a hit, it is not a way to
    /// grow. Without it a snake of 2000 would get 240 from a heal pulse, more than it could eat in the time the pulse takes to be ready.
    /// </summary>
    [Setting("Most one heal gives", Category = SettingCategories.Healing, Description = "The most mass one heal gives, whatever the snake's size: a heal answers a hit, it is not a way to grow.", Min = 1, Max = 10000, Step = 1, Unit = SettingUnits.Mass)]
    public long HealMost { get; init; } = 40;

    /// <summary>The mass a hit on the body takes before armor and rounding (<see cref="MassDamageRules.MassLost"/>); at even sizes, the base of a heal.</summary>
    [Formula("Body hit formula", Category = SettingCategories.Damage, Description = "Mass a hit on the body takes, before armor and rounding; a hit still takes at least 1 while it takes anything and never more than the mass.", Min = 0, Max = 1_000_000_000, Inputs = typeof(DamageInputs))]
    public string BodyDamageFormula { get; init; } = "max(bodyMinimum, min(bodyMaxShare, bodyShare * (shooterSize / targetSize) ^ sizeRatioExponent) * mass)";

    /// <summary>The mass a hit on the head takes before armor and rounding (<see cref="MassDamageRules.MassLost"/>); at even sizes, a mend.</summary>
    [Formula("Head hit formula", Category = SettingCategories.Damage, Description = "Mass a hit on the head takes, before armor and rounding; at even sizes it is also what a mend gives.", Min = 0, Max = 1_000_000_000, Inputs = typeof(DamageInputs))]
    public string HeadDamageFormula { get; init; } = "max(headMinimum, min(headMaxShare, headShare * (shooterSize / targetSize) ^ sizeRatioExponent) * mass)";

    /// <summary>The mass a heal of this many points gives (<see cref="MassDamageRules.HealMass"/>); bodyHit is the body hit formula at even sizes.</summary>
    [Formula("Heal formula", Category = SettingCategories.Healing, Description = "Mass a heal of this many points gives; bodyHit is what the body hit formula takes between snakes of the same size.", Min = 0, Max = 1_000_000_000, Integer = true, Inputs = typeof(HealInputs))]
    public string HealFormula { get; init; } = "min(healMost, round(points / healPointsPerBodyHit * bodyHit))";

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first property out of its range, a most below its share, or a formula that does not parse or leaves its range on its sample grid.</summary>
    public void EnsureValid()
    {
        EnsureShare(BodyShare, nameof(BodyShare));
        EnsureShare(BodyMaxShare, nameof(BodyMaxShare));
        EnsureAtLeast(BodyMaxShare, BodyShare, nameof(BodyMaxShare));
        EnsureNotNegative(BodyMinimum, nameof(BodyMinimum));
        EnsureShare(HeadShare, nameof(HeadShare));
        EnsureShare(HeadMaxShare, nameof(HeadMaxShare));
        EnsureAtLeast(HeadMaxShare, HeadShare, nameof(HeadMaxShare));
        EnsureNotNegative(HeadMinimum, nameof(HeadMinimum));
        EnsureNotNegative(SizeRatioExponent, nameof(SizeRatioExponent));
        EnsureNotNegative(RegenerationMassPerPoint, nameof(RegenerationMassPerPoint));
        if (HealMost < 1)
            throw new ArgumentOutOfRangeException(nameof(HealMost), HealMost, "Must be at least 1.");
        if (HealPointsPerBodyHit <= 0)
            throw new ArgumentOutOfRangeException(nameof(HealPointsPerBodyHit), HealPointsPerBodyHit, "Must be greater than zero.");
        SettingRanges.EnsureHolds(this);
    }

    private static void EnsureShare(double value, string name)
    {
        if (value is <= 0 or > 1) throw new ArgumentOutOfRangeException(name, value, "Must be in (0, 1].");
    }

    private static void EnsureAtLeast(double value, double least, string name)
    {
        if (value < least) throw new ArgumentOutOfRangeException(name, value, $"Must be at least {least}.");
    }

    private static void EnsureNotNegative(double value, string name)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(name, value, "Must not be negative.");
    }
}
