using Domain.Game.Settings.Formulas;

namespace Domain.Game.Rules;

/// <summary>The input of <see cref="SnakeRulesOptions.ShotCostFormula"/>.</summary>
public readonly record struct ShotCostInputs(
    [property: FormulaInput("Mass of the shooter before the volley", Min = 0, Max = 1_000_000, Example = 100)] double Mass) : IFormulaInputs
{
    /// <inheritdoc />
    public void Write(Span<double> slots) => slots[0] = Mass;
}

/// <summary>The inputs of <see cref="SnakeRulesOptions.LengthFormula"/>.</summary>
public readonly record struct LengthInputs(
    [property: FormulaInput("Segments of a new snake", Min = 1, Max = 1000, Example = 6)] double InitialLength,
    [property: FormulaInput("Mass", Min = 0, Max = 90_000, Example = 100)] double Mass) : IFormulaInputs
{
    /// <inheritdoc />
    public void Write(Span<double> slots)
    {
        slots[0] = InitialLength;
        slots[1] = Mass;
    }
}

/// <summary>The input of <see cref="SnakeRulesOptions.WidthFormula"/>.</summary>
public readonly record struct WidthInputs(
    [property: FormulaInput("Mass", Min = 0, Max = 1_000_000, Example = 100)] double Mass) : IFormulaInputs
{
    /// <inheritdoc />
    public void Write(Span<double> slots) => slots[0] = Mass;
}

/// <summary>The input of <see cref="SnakeRulesOptions.DeathPelletsFormula"/>.</summary>
public readonly record struct DeathPelletsInputs(
    [property: FormulaInput("Mass of the dead snake", Min = 1, Max = 1_000_000, Example = 100)] double Mass) : IFormulaInputs
{
    /// <inheritdoc />
    public void Write(Span<double> slots) => slots[0] = Mass;
}

/// <summary>The inputs of <see cref="SnakeRulesOptions.BoostTicksPerMassFormula"/>.</summary>
public readonly record struct BoostTicksInputs(
    [property: FormulaInput("Mass", Min = 0, Max = 1_000_000, Example = 100)] double Mass,
    [property: FormulaInput("How many times longer one mass lasts, from perks", Min = 0, Max = 16, Example = 1)] double BoostLengthFactor) : IFormulaInputs
{
    /// <inheritdoc />
    public void Write(Span<double> slots)
    {
        slots[0] = Mass;
        slots[1] = BoostLengthFactor;
    }
}

/// <summary>The formulas of <see cref="SnakeRulesOptions"/>, for the rules that work them out.</summary>
internal static class SnakeRulesFormulas
{
    public static readonly FormulaDefinition<SnakeRulesOptions> ShotCost = FormulaDefinitions<SnakeRulesOptions>.Get(nameof(SnakeRulesOptions.ShotCostFormula));
    public static readonly FormulaDefinition<SnakeRulesOptions> Length = FormulaDefinitions<SnakeRulesOptions>.Get(nameof(SnakeRulesOptions.LengthFormula));
    public static readonly FormulaDefinition<SnakeRulesOptions> Width = FormulaDefinitions<SnakeRulesOptions>.Get(nameof(SnakeRulesOptions.WidthFormula));
    public static readonly FormulaDefinition<SnakeRulesOptions> DeathPellets = FormulaDefinitions<SnakeRulesOptions>.Get(nameof(SnakeRulesOptions.DeathPelletsFormula));
    public static readonly FormulaDefinition<SnakeRulesOptions> BoostTicksPerMass = FormulaDefinitions<SnakeRulesOptions>.Get(nameof(SnakeRulesOptions.BoostTicksPerMassFormula));
}
