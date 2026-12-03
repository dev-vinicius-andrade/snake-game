using Domain.Game.Settings;
using Domain.Game.Settings.Formulas;

namespace Domain.Game.Rules;

/// <summary>
/// What the expressions of a rule mechanic may read (docs/RULE_MECHANICS.md): the inputs every trigger has (the snake's <c>mass</c>, <c>length</c>,
/// <c>aliveSeconds</c>, <c>boosting</c>), the inputs of its trigger, and the number settings of the game by name (<c>shotCostMass</c>). An input is
/// kept inside its range before an expression reads it, as the formulas' inputs are. No input tells a bot from a person.
/// </summary>
public static class RuleMechanicInputs
{
    /// <summary>The inputs of every trigger, in their slots 0 to 3.</summary>
    public static IReadOnlyList<FormulaInputDescriptor> Common { get; } =
    [
        new("mass", "Mass of the snake", 0, 100_000, 200),
        new("length", "Segments of the snake", 0, 2_000, 40),
        new("aliveSeconds", "Seconds the snake has been alive", 0, 86_400, 60),
        new("boosting", "1 while the snake boosts, else 0", 0, 1, 0),
    ];

    private static readonly FormulaInputDescriptor Head = new("head", "1 when the hit was on the head, else 0", 0, 1, 0);
    private static readonly FormulaInputDescriptor MassTaken = new("massTaken", "Mass the hit took", 0, 100_000, 10);
    private static readonly FormulaInputDescriptor OtherMass = new("otherMass", "Mass of the other snake", 0, 100_000, 200);

    private static readonly IReadOnlyList<FormulaInputDescriptor>[] ByTrigger =
    [
        // Eat
        [new("foodValue", "Mass of the food eaten", 0, 1_000, 1)],
        // Hit
        [Head, MassTaken, OtherMass],
        // Hurt
        [Head, MassTaken, new("cause", "What hit it: 0 a shot, 1 a strike, 2 a mine, 3 the zone", 0, 3, 0)],
        // Kill
        [OtherMass, new("otherLength", "Segments of the snake killed", 0, 2_000, 40)],
        // Spawn
        [new("livesKept", "1 when the snake came back with a life that was kept, else 0", 0, 1, 0)],
        // Tick
        [new("inZone", "1 when the head is inside the safe zone or there is none, else 0", 0, 1, 1),
         new("distanceToEdge", "How far the head is from the rim of the safe zone (the most when there is none)", 0, 100_000, 1_000)],
        // Boost
        [new("massSpent", "Mass the boost spent", 0, 10_000, 1)],
        // EnterEvent
        [new("strikes", "1 when the event marks strikes, else 0", 0, 1, 0), new("secondsLeft", "Seconds until the event ends", 0, 3_600, 30)],
        // PickPerk
        [new("tier", "Tier of the perk taken (0 for a reward without a perk)", 0, 20, 1), new("perksHeld", "Perks the snake has", 0, 100, 2)],
        // LevelUp
        [new("level", "The level the account reached", 1, 1_000, 2)],
    ];

    /// <summary>The most inputs a trigger has of its own.</summary>
    public const int MostOfTrigger = 3;

    /// <summary>The inputs <paramref name="trigger"/> has of its own, in their slots after the common ones.</summary>
    public static IReadOnlyList<FormulaInputDescriptor> Of(RuleTrigger trigger)
        => (int)trigger >= 0 && (int)trigger < ByTrigger.Length ? ByTrigger[(int)trigger] : [];

    /// <summary>Every input of <paramref name="trigger"/>: the common ones first, then its own.</summary>
    public static IReadOnlyList<FormulaInputDescriptor> AllOf(RuleTrigger trigger) => [.. Common, .. Of(trigger)];

    /// <summary>Whether the moments of <paramref name="trigger"/> have another snake an effect may act on (<see cref="RuleTarget.Other"/>).</summary>
    public static bool HasOther(RuleTrigger trigger) => trigger is RuleTrigger.Hit or RuleTrigger.Hurt or RuleTrigger.Kill;

    /// <summary>The names an expression of <paramref name="trigger"/> may read, in the order of their slots: the inputs, then the settings.</summary>
    public static IReadOnlyList<string> SlotNames(RuleTrigger trigger)
        => [.. AllOf(trigger).Select(input => input.Name), .. RuleMechanicSettings.Names];
}

/// <summary>
/// The number settings of the game an expression of a rule mechanic may read by name: every <c>number</c> or <c>integer</c> setting of the schema
/// (<see cref="GameSettings.Schema"/>) that is not for the owner only, always under its key (<c>snakeRules.shotCostMass</c>), and also under the part
/// of its key after the group (<c>shotCostMass</c>) when no other group has that part and no input or function has that name. Their values are those
/// of the config in force: a rule sees a change of a setting with the revision that brings it. A test keeps the short names two groups share to a fixed
/// list, so a setting added later never takes a short name a stored rule reads.
/// </summary>
public static class RuleMechanicSettings
{
    private static readonly Lazy<(string[] Names, string[] Keys, string[] ShortNames)> Model = new(Build);

    /// <summary>The names, in the order of their slots: the short names, then every key.</summary>
    public static IReadOnlyList<string> Names => Model.Value.Names;

    /// <summary>The short names only (<c>shotCostMass</c>), as the editor offers them; every key is a name too.</summary>
    public static IReadOnlyList<string> ShortNames => Model.Value.ShortNames;

    /// <summary>The value of each of <see cref="Names"/> in <paramref name="config"/> (the defaults when null), in the same order.</summary>
    public static double[] ValuesOf(GameplayConfig? config)
    {
        var keys = Model.Value.Keys;
        if (keys.Length == 0) return [];
        var values = config is null ? GameSettings.Defaults : GameSettings.Read(config);
        return keys.Select(key => values.TryGetValue(key, out var value) ? Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture) : 0).ToArray();
    }

    private static (string[] Names, string[] Keys, string[] ShortNames) Build()
    {
        var inputs = Enum.GetValues<RuleTrigger>().SelectMany(RuleMechanicInputs.AllOf).Select(input => input.Name).ToHashSet(StringComparer.Ordinal);
        var readable = GameSettings.Schema
            .Where(setting => !setting.OwnerOnly && setting.Type is SettingTypes.Number or SettingTypes.Integer)
            .Select(setting => (Name: setting.Key[(setting.Key.IndexOf('.', StringComparison.Ordinal) + 1)..], setting.Key))
            .ToArray();
        var unique = readable
            .Where(setting => !inputs.Contains(setting.Name) && !FormulaFunctions.Arity.ContainsKey(setting.Name))
            .GroupBy(setting => setting.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .Select(group => group.First())
            .ToArray();
        // Every key is a name too, whether or not its short name is: a dotted name is never an input's nor a function's.
        var settings = unique.Concat(readable.Select(setting => (Name: setting.Key, setting.Key))).ToArray();
        return (settings.Select(setting => setting.Name).ToArray(), settings.Select(setting => setting.Key).ToArray(), unique.Select(setting => setting.Name).ToArray());
    }
}
