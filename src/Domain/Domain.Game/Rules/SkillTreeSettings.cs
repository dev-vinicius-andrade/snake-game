using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// The numbers of the skill tree (docs/PROGRESSION.md), tuned key by key (<see cref="GameSettings"/>, <c>skillTree.*</c>, category Progression):
/// the points a level gives, what each rank of the nine skills adds and how many ranks each has, the ranks of a branch's first skill the others
/// need, and the most resistance skills reach. The shape of the tree (its skills, branches, effects and which needs which) is fixed. The manager
/// (spending points) and the game servers (what the skills do) both read the tree from here (<see cref="SkillTree.Of"/>), so there is one source.
/// A skill still gives at most <see cref="SkillTreeOptions.MaxShare"/> (and the magnet and regeneration their ceilings) at its cap.
/// </summary>
public sealed record SkillTreeSettings : ISettingsGroup
{
    /// <summary>The numbers the game always had.</summary>
    public static SkillTreeSettings Defaults { get; } = new();

    [Setting("Skill points per level", Category = SettingCategories.Progression, Description = "Skill points an account gets for each level past the first.", Min = 1, Max = 10, Step = 1, Unit = SettingUnits.Count)]
    public int PointsPerLevel { get; init; } = 1;

    [Setting("Ranks a branch's first skill needs", Category = SettingCategories.Progression, Description = "Ranks of the first skill of a branch the other skills of the branch need before they take any.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int RanksNeeded { get; init; } = 2;

    [Setting("Aim: per rank", Category = SettingCategories.Progression, Description = "Share each rank of aim takes off the angle between the shots of a volley.", Min = 0.001, Max = SkillTreeOptions.MaxShare, Step = 0.005, Unit = SettingUnits.Share)]
    public double AimPerRank { get; init; } = 0.04;

    [Setting("Aim: ranks", Category = SettingCategories.Progression, Description = "Ranks the aim skill has.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int AimRanks { get; init; } = 5;

    [Setting("Reload: per rank", Category = SettingCategories.Progression, Description = "Share each rank of reload takes off the shot cooldown.", Min = 0.001, Max = SkillTreeOptions.MaxShare, Step = 0.005, Unit = SettingUnits.Share)]
    public double ReloadPerRank { get; init; } = 0.02;

    [Setting("Reload: ranks", Category = SettingCategories.Progression, Description = "Ranks the reload skill has.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int ReloadRanks { get; init; } = 5;

    [Setting("Range: per rank", Category = SettingCategories.Progression, Description = "Added with each rank of range to how many times as far shots fly.", Min = 0.001, Max = SkillTreeOptions.MaxShare, Step = 0.005, Unit = SettingUnits.Share)]
    public double RangePerRank { get; init; } = 0.03;

    [Setting("Range: ranks", Category = SettingCategories.Progression, Description = "Ranks the range skill has.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int RangeRanks { get; init; } = 5;

    [Setting("Armor: per rank", Category = SettingCategories.Progression, Description = "Share less mass lost to a shot for each rank of armor.", Min = 0.001, Max = SkillTreeOptions.MaxShare, Step = 0.005, Unit = SettingUnits.Share)]
    public double ArmorPerRank { get; init; } = 0.02;

    [Setting("Armor: ranks", Category = SettingCategories.Progression, Description = "Ranks the armor skill has.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int ArmorRanks { get; init; } = 5;

    [Setting("Regeneration: per rank", Category = SettingCategories.Progression, Description = "Points of regeneration each rank gives.", Min = 0.01, Max = SkillTreeOptions.MaxRegeneration, Step = 0.05, Unit = SettingUnits.Count)]
    public double RegenerationPerRank { get; init; } = 0.2;

    [Setting("Regeneration: ranks", Category = SettingCategories.Progression, Description = "Ranks the regeneration skill has.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int RegenerationRanks { get; init; } = 5;

    [Setting("Resistance: per rank", Category = SettingCategories.Progression, Description = "Share less mass lost to lightning, meteors, mines and the zone for each rank of resistance.", Min = 0.001, Max = SkillTreeOptions.MaxShare, Step = 0.005, Unit = SettingUnits.Share)]
    public double ResistancePerRank { get; init; } = 0.04;

    [Setting("Resistance: ranks", Category = SettingCategories.Progression, Description = "Ranks the resistance skill has.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int ResistanceRanks { get; init; } = 5;

    [Setting("Magnet: per rank", Category = SettingCategories.Progression, Description = "World units around the head food is pulled in from, for each rank of magnet.", Min = 0.5, Max = SkillTreeOptions.MaxMagnet, Step = 0.5, Unit = SettingUnits.WorldUnits)]
    public double MagnetPerRank { get; init; } = 6;

    [Setting("Magnet: ranks", Category = SettingCategories.Progression, Description = "Ranks the magnet skill has.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int MagnetRanks { get; init; } = 5;

    [Setting("Boost: per rank", Category = SettingCategories.Progression, Description = "Share more time boosting for each mass spent, for each rank of boost.", Min = 0.001, Max = SkillTreeOptions.MaxShare, Step = 0.005, Unit = SettingUnits.Share)]
    public double BoostPerRank { get; init; } = 0.03;

    [Setting("Boost: ranks", Category = SettingCategories.Progression, Description = "Ranks the boost skill has.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int BoostRanks { get; init; } = 5;

    [Setting("Plunder: per rank", Category = SettingCategories.Progression, Description = "Share of the mass of a snake it kills that a snake takes at once, for each rank of plunder.", Min = 0.001, Max = SkillTreeOptions.MaxShare, Step = 0.005, Unit = SettingUnits.Share)]
    public double PlunderPerRank { get; init; } = 0.01;

    [Setting("Plunder: ranks", Category = SettingCategories.Progression, Description = "Ranks the plunder skill has.", Min = 1, Max = SkillTreeOptions.MaxRanksOfASkill, Step = 1, Unit = SettingUnits.Count)]
    public int PlunderRanks { get; init; } = 5;

    [Setting("Most event resistance", Category = SettingCategories.Progression, Description = "The most share of an event's damage that perks and the resistance skill together spare a snake.", Min = 0, Max = 0.99, Step = 0.01, Unit = SettingUnits.Share)]
    public double MostEventResistance { get; init; } = 0.95;

    /// <summary>The skills of the tree with these numbers, in the order they are shown. The first of each branch needs nothing.</summary>
    public IReadOnlyList<SkillDefinition> Skills() =>
    [
        new("aim", "shooting", SkillEffect.Precision, AimPerRank, AimRanks),
        new("reload", "shooting", SkillEffect.FasterReload, ReloadPerRank, ReloadRanks, "aim", RanksNeeded),
        new("range", "shooting", SkillEffect.ShotRange, RangePerRank, RangeRanks, "aim", RanksNeeded),
        new("armor", "body", SkillEffect.Armor, ArmorPerRank, ArmorRanks),
        new("regeneration", "body", SkillEffect.Regeneration, RegenerationPerRank, RegenerationRanks, "armor", RanksNeeded),
        new("resistance", "body", SkillEffect.EventResistance, ResistancePerRank, ResistanceRanks, "armor", RanksNeeded),
        new("magnet", "harvest", SkillEffect.Magnet, MagnetPerRank, MagnetRanks),
        new("boost", "harvest", SkillEffect.EfficientBoost, BoostPerRank, BoostRanks, "magnet", RanksNeeded),
        new("plunder", "harvest", SkillEffect.Plunder, PlunderPerRank, PlunderRanks, "magnet", RanksNeeded),
    ];

    /// <summary>The tree's options with these numbers.</summary>
    public SkillTreeOptions ToOptions() => new() { PointsPerLevel = PointsPerLevel, Skills = Skills(), MostEventResistance = MostEventResistance };

    /// <summary>
    /// Throws an <see cref="ArgumentException"/> naming the first number outside its range, a skill that gives more than its ceiling at its cap
    /// (on its per-rank number), or ranks needed above what the first skill of a branch has.
    /// </summary>
    public void EnsureValid()
    {
        SettingRanges.EnsureInRange(this);
        EnsureUnderCeiling(AimPerRank, AimRanks, SkillTreeOptions.MaxShare, nameof(AimPerRank));
        EnsureUnderCeiling(ReloadPerRank, ReloadRanks, SkillTreeOptions.MaxShare, nameof(ReloadPerRank));
        EnsureUnderCeiling(RangePerRank, RangeRanks, SkillTreeOptions.MaxShare, nameof(RangePerRank));
        EnsureUnderCeiling(ArmorPerRank, ArmorRanks, SkillTreeOptions.MaxShare, nameof(ArmorPerRank));
        EnsureUnderCeiling(RegenerationPerRank, RegenerationRanks, SkillTreeOptions.MaxRegeneration, nameof(RegenerationPerRank));
        EnsureUnderCeiling(ResistancePerRank, ResistanceRanks, SkillTreeOptions.MaxShare, nameof(ResistancePerRank));
        EnsureUnderCeiling(MagnetPerRank, MagnetRanks, SkillTreeOptions.MaxMagnet, nameof(MagnetPerRank));
        EnsureUnderCeiling(BoostPerRank, BoostRanks, SkillTreeOptions.MaxShare, nameof(BoostPerRank));
        EnsureUnderCeiling(PlunderPerRank, PlunderRanks, SkillTreeOptions.MaxShare, nameof(PlunderPerRank));
        var fewestFirst = Math.Min(AimRanks, Math.Min(ArmorRanks, MagnetRanks));
        if (RanksNeeded > fewestFirst)
            throw new ArgumentOutOfRangeException(nameof(RanksNeeded), RanksNeeded, $"Must be at most {fewestFirst}, the ranks of the first skill of a branch.");
        ToOptions().EnsureValid();
    }

    private static void EnsureUnderCeiling(double perRank, int ranks, double ceiling, string name)
    {
        var most = perRank * ranks;
        if (most > ceiling + SkillTreeOptions.CeilingTolerance)
            throw new ArgumentOutOfRangeException(name, perRank, $"At its cap of {ranks} ranks the skill would give {most}, more than {ceiling}.");
    }
}
