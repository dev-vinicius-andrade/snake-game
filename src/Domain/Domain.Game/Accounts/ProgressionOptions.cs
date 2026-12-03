using Domain.Game.Settings;
using Domain.Game.Settings.Formulas;

namespace Domain.Game.Accounts;

/// <summary>
/// How much experience playing gives and what level it makes (docs/PROGRESSION.md). The manager reads it from the gameplay config on every report and
/// every look at a level, so a change counts from the next one; the game servers never use it. A level is worked out from the experience an account has,
/// so changing how much a level takes moves every account to the level its experience now makes.
/// </summary>
public sealed record ProgressionOptions : ISettingsGroup
{
    [Setting("Most experience a life gives", Category = SettingCategories.Progression, Description = "The most experience one life gives by what it did, whatever happened in it (achievements and the daily experience come on top).", Min = 0, Max = 100_000, Step = 10, Unit = SettingUnits.Experience)]
    public int MaxPerLife { get; init; } = 400;

    [Setting("Foods per experience", Category = SettingCategories.Progression, Description = "Foods eaten for one experience.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Count)]
    public int FoodsPerXp { get; init; } = 2;

    [Setting("Experience per kill", Category = SettingCategories.Progression, Description = "Experience each kill gives.", Min = 0, Max = 10_000, Step = 1, Unit = SettingUnits.Experience)]
    public int PerKill { get; init; } = 15;

    [Setting("Experience per feat", Category = SettingCategories.Progression, Description = "Experience each feat of an event gives (a bounty, a maze prize, a zone survived, a boss kill).", Min = 0, Max = 10_000, Step = 1, Unit = SettingUnits.Experience)]
    public int PerFeat { get; init; } = 30;

    [Setting("Seconds per experience", Category = SettingCategories.Progression, Description = "Seconds played for one experience; 12 is 5 a minute.", Min = 1, Max = 3600, Step = 1, Unit = SettingUnits.Seconds)]
    public int SecondsPerXp { get; init; } = 12;

    [Setting("Experience per achievement", Category = SettingCategories.Progression, Description = "Experience each achievement unlocked in a life gives.", Min = 0, Max = 100_000, Step = 10, Unit = SettingUnits.Experience)]
    public int PerAchievement { get; init; } = 100;

    [Setting("Daily experience", Category = SettingCategories.Progression, Description = "Experience the first life reported in a UTC day gives on top.", Min = 0, Max = 100_000, Step = 10, Unit = SettingUnits.Experience)]
    public int Daily { get; init; } = 100;

    [Setting("Highest level", Category = SettingCategories.Progression, Description = "The highest level; experience is still counted beyond what it takes.", Min = 2, Max = 100, Step = 1, Unit = SettingUnits.Count)]
    public int MaxLevel { get; init; } = 30;

    [Setting("Experience per level step", Category = SettingCategories.Progression, Description = "With the default formula, going from a level to the next takes this much times the level.", Min = 1, Max = 100_000, Step = 10, Unit = SettingUnits.Experience)]
    public int XpPerLevelStep { get; init; } = 100;

    /// <summary>The experience an account has when it reaches a level: 0 for the first, then 100, 300, 600... with the defaults.</summary>
    [Formula("Experience to reach a level", Category = SettingCategories.Progression, Description = "The experience an account has when it reaches a level. The first level always takes 0, and each level must take more than the one before.", Min = 0, Max = 1_000_000_000_000, Integer = true, Inputs = typeof(LevelInputs))]
    public string XpToReachFormula { get; init; } = "xpPerLevelStep * level * (level - 1) / 2";

    /// <summary>The experience an account has at the moment it reaches <paramref name="level"/> (kept within 1 to <see cref="MaxLevel"/>): 0 for the first.</summary>
    public long XpToReach(int level)
    {
        var reached = Math.Clamp(level, 1, MaxLevel);
        return reached <= 1 ? 0 : (long)Formulas.XpToReach.Evaluate(this, new LevelInputs(reached));
    }

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first setting out of its range, or when a level does not take more than the one before.</summary>
    public void EnsureValid()
    {
        SettingRanges.EnsureInRange(this);
        FormulaDefinitions<ProgressionOptions>.EnsureParsed(this);
        for (var level = 1; level < MaxLevel; level++)
        {
            var (from, to) = (XpToReach(level), XpToReach(level + 1));
            if (to <= from)
                throw new ArgumentException($"Level {level + 1} must take more experience than level {level} ({to} is not more than {from}).");
        }
    }

    /// <summary>Read once, the first time a level is worked out (not while the group's formulas are being read, which makes a new record).</summary>
    private static class Formulas
    {
        public static readonly FormulaDefinition<ProgressionOptions> XpToReach = FormulaDefinitions<ProgressionOptions>.Get(nameof(XpToReachFormula));
    }
}

/// <summary>The input of the formula of the experience a level takes.</summary>
public readonly record struct LevelInputs(
    [property: FormulaInput("Level", Min = 1, Max = 100, Example = 10)] double Level) : IFormulaInputs
{
    /// <inheritdoc />
    public void Write(Span<double> slots) => slots[0] = Level;
}
