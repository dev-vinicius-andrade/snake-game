using Domain.Game.Settings.Formulas;

namespace Domain.Game.Rules;

/// <summary>The inputs of <see cref="MassDamageOptions.BodyDamageFormula"/> and <see cref="MassDamageOptions.HeadDamageFormula"/>.</summary>
public readonly record struct DamageInputs(
    [property: FormulaInput("Mass of the snake hit", Min = 0, Max = 1_000_000, Example = 100)] double Mass,
    [property: FormulaInput("Size of the shooter, in segments", Min = 1, Max = 1_000_000, Example = 20)] double ShooterSize,
    [property: FormulaInput("Size of the snake hit, in segments", Min = 1, Max = 1_000_000, Example = 20)] double TargetSize) : IFormulaInputs
{
    /// <summary>The size both snakes have when a heal or a mend asks what a hit by a snake of the same size takes.</summary>
    public const double EvenSize = 20;

    /// <summary>The inputs of a hit on a snake with <paramref name="mass"/> by a snake of its own size.</summary>
    public static DamageInputs Even(double mass) => new(mass, EvenSize, EvenSize);

    /// <inheritdoc />
    public void Write(Span<double> slots)
    {
        slots[0] = Mass;
        slots[1] = ShooterSize;
        slots[2] = TargetSize;
    }
}

/// <summary>The inputs of <see cref="MassDamageOptions.HealFormula"/>.</summary>
public readonly record struct HealInputs(
    [property: FormulaInput("Points of the heal", Min = 0, Max = 1_000_000, Example = 40)] double Points,
    [property: FormulaInput("Mass of the snake healed", Min = 0, Max = 1_000_000, Example = 100)] double Mass,
    [property: FormulaInput("Mass a body hit by a snake of the same size takes", Min = 0, Max = 1_000_000_000, Example = 8)] double BodyHit) : IFormulaInputs
{
    /// <inheritdoc />
    public void Write(Span<double> slots)
    {
        slots[0] = Points;
        slots[1] = Mass;
        slots[2] = BodyHit;
    }
}

/// <summary>The formulas of <see cref="MassDamageOptions"/>, for the rules that work them out.</summary>
internal static class MassDamageFormulas
{
    public static readonly FormulaDefinition<MassDamageOptions> BodyDamage = FormulaDefinitions<MassDamageOptions>.Get(nameof(MassDamageOptions.BodyDamageFormula));
    public static readonly FormulaDefinition<MassDamageOptions> HeadDamage = FormulaDefinitions<MassDamageOptions>.Get(nameof(MassDamageOptions.HeadDamageFormula));
    public static readonly FormulaDefinition<MassDamageOptions> Heal = FormulaDefinitions<MassDamageOptions>.Get(nameof(MassDamageOptions.HealFormula));
}
