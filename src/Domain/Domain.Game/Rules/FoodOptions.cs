using Domain.Game.Settings;
using Domain.Game.Settings.Formulas;

namespace Domain.Game.Rules;

/// <summary>
/// How a room is given food (<see cref="FoodSupplyRules"/>): what a food is worth, how often a room is given more and how many a pass. The
/// defaults are the numbers the game always had: food worth 1, a pass a second, one food a pass for every 50 the room holds.
/// </summary>
public sealed record FoodOptions : ISettingsGroup
{
    /// <summary>The mass of a food a room is given (the food that grows by itself, not what a death, a boost or an event leaves).</summary>
    [Setting("Food value", Category = SettingCategories.Food, Description = "Mass of a food the room grows by itself; what a death, a boost trail or an event leaves keeps its own value.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Mass)]
    public long FoodValue { get; init; } = 1;

    /// <summary>Time between two passes that give the rooms food.</summary>
    [Setting("Refill interval", Category = SettingCategories.Food, Description = "Time between two passes that give every room food.", Min = 100, Max = 60_000, Step = 100, Unit = SettingUnits.Milliseconds)]
    public int RefillIntervalMilliseconds { get; init; } = 1000;

    /// <summary>A room is given one food a pass for every this many it can hold (by the default refill formula).</summary>
    [Setting("Foods held per food a pass", Category = SettingCategories.Food, Description = "A room is given one food a pass for every this many it can hold, so a big room grows back as fast as a small one.", Min = 1, Max = 100_000, Step = 1, Unit = SettingUnits.Count)]
    public int FoodsHeldPerFoodAPass { get; init; } = 50;

    /// <summary>How many foods a room is given in one pass, before what it is missing limits it (<see cref="FoodSupplyRules.FoodsToAdd"/>).</summary>
    [Formula("Refill formula", Category = SettingCategories.Food, Description = "Foods a room is given in one pass; never more than it is missing. By default one for every foods held per food a pass it can hold, at least one.", Min = 1, Max = 1_000_000, Integer = true, Inputs = typeof(FoodRefillInputs))]
    public string RefillFormula { get; init; } = "max(1, ceil(maxFoods / foodsHeldPerFoodAPass))";

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first property out of its range, or a formula that is missing, does not parse or leaves its range on its sample grid.</summary>
    public void EnsureValid()
    {
        if (FoodValue < 1)
            throw new ArgumentOutOfRangeException(nameof(FoodValue), FoodValue, "Must be at least 1.");
        if (RefillIntervalMilliseconds < 1)
            throw new ArgumentOutOfRangeException(nameof(RefillIntervalMilliseconds), RefillIntervalMilliseconds, "Must be at least 1.");
        if (FoodsHeldPerFoodAPass < 1)
            throw new ArgumentOutOfRangeException(nameof(FoodsHeldPerFoodAPass), FoodsHeldPerFoodAPass, "Must be at least 1.");
        SettingRanges.EnsureHolds(this);
    }
}

/// <summary>The inputs of <see cref="FoodOptions.RefillFormula"/>.</summary>
public readonly record struct FoodRefillInputs(
    [property: FormulaInput("Most foods the room keeps", Min = 0, Max = 1_000_000, Example = 450)] double MaxFoods,
    [property: FormulaInput("Foods in the room now", Min = 0, Max = 1_000_000, Example = 400)] double InRoom) : IFormulaInputs
{
    /// <inheritdoc />
    public void Write(Span<double> slots)
    {
        slots[0] = MaxFoods;
        slots[1] = InRoom;
    }
}

/// <summary>The formulas of <see cref="FoodOptions"/>, for the rules that work them out.</summary>
internal static class FoodFormulas
{
    public static readonly FormulaDefinition<FoodOptions> Refill = FormulaDefinitions<FoodOptions>.Get(nameof(FoodOptions.RefillFormula));
}
