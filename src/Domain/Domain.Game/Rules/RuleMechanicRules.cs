using System.Globalization;
using System.Text.RegularExpressions;
using Domain.Game.Settings.Formulas;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

/// <summary>
/// Why a field of a rule mechanic is refused: the rule's id (empty for what is about the list), the field (camel case, an effect's as
/// <c>effects[0].seconds</c>; empty for the list), and for an expression that does not parse, the index (0 based) of the character it is about.
/// </summary>
public sealed record RuleMechanicError(string RuleId, string Field, string Message)
{
    public int? Position { get; init; }

    /// <summary>The error in one line: <c>Rule 'giant-slayer', effects[0].seconds: ...</c>.</summary>
    public string Describe()
    {
        var who = string.IsNullOrWhiteSpace(RuleId) ? "Rule mechanics" : $"Rule '{RuleId}'";
        return string.IsNullOrEmpty(Field) ? $"{who}: {Message}" : $"{who}, {Field}: {Message}";
    }
}

/// <summary>Rule mechanics that do not hold up: every error, by field.</summary>
public sealed class RuleMechanicInvalidException(IReadOnlyList<RuleMechanicError> errors)
    : ArgumentException(string.Join(" ", errors.Select(error => error.Describe())))
{
    public IReadOnlyList<RuleMechanicError> Errors { get; } = errors;
}

/// <summary>What one expression of a rule gave (<see cref="RuleMechanicRules.Evaluate"/>): the value, or the errors instead.</summary>
public sealed record RuleExpressionValue(double? Value, IReadOnlyList<RuleMechanicError> Errors);

/// <summary>One number field of an effect: its name, what it is, the range it is kept in, and whether it is a whole number.</summary>
public sealed record RuleEffectField(string Name, string Label, double Min, double Max, bool Integer, string? Default = null);

/// <summary>
/// The rules of rule mechanics (docs/RULE_MECHANICS.md, docs/research/CONFIG_ENGINE.md 3c): what a rule may be (every limit of
/// <see cref="RuleMechanicLimits"/>), the fields of each effect and the range each is kept in. Every expression must parse with only the names its
/// trigger may read (<see cref="RuleMechanicInputs"/>) and, on the sample grid of the formulas (3b) over the inputs it reads, give finite values
/// inside its field's range.
/// </summary>
public static partial class RuleMechanicRules
{
    /// <summary>The kind of a room toggle that switches a rule: <c>rule:&lt;id&gt;</c>.</summary>
    public const string ToggleKind = "rule";

    /// <summary>The most evaluations the sample grid of one expression takes, as for the formulas.</summary>
    public const int MostGridEvaluations = 2000;

    private const int MostValuesPerInput = 64;

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex IdPattern();

    /// <summary>The number fields <paramref name="effect"/> reads, in order. The range of a power-up's amount depends on its kind (<see cref="PowerUpAmountField"/>).</summary>
    public static IReadOnlyList<RuleEffectField> FieldsOf(RuleEffectKind effect) => effect switch
    {
        RuleEffectKind.GiveMass => [new("amount", "Mass given", 0, RuleMechanicLimits.MaxGiveMass, true)],
        RuleEffectKind.TakeMass => [new("amount", "Mass taken (at most 60% of the snake's mass)", 0, RuleMechanicLimits.MaxTakeMass, true)],
        RuleEffectKind.PowerUp =>
        [
            new("seconds", "Seconds it lasts", 0, PerkReward.MaxPowerUpSeconds, true),
            new("amount", "How strong it is", 0, 1000, false),
        ],
        RuleEffectKind.DropFood =>
        [
            new("count", "Foods that fall", 0, RuleMechanicLimits.MaxDropFoodCount, true),
            new("value", "Mass of each food", RuleMechanicLimits.MinFoodValue, RuleMechanicLimits.MaxFoodValue, true, "1"),
        ],
        RuleEffectKind.Strike =>
        [
            new("radius", "How far it reaches", RuleMechanicLimits.MinStrikeRadius, RuleMechanicLimits.MaxStrikeRadius, true),
            new("warningMilliseconds", "Milliseconds it is marked before it falls", RuleMechanicLimits.MinStrikeWarningMilliseconds,
                RuleMechanicLimits.MaxStrikeWarningMilliseconds, true, RuleMechanicLimits.DefaultStrikeWarningMilliseconds),
        ],
        RuleEffectKind.GiveCoins => [new("amount", "Coins counted for the life", 0, RuleMechanicLimits.MaxCoinsPerFiring, true)],
        RuleEffectKind.GiveXp => [new("amount", "Experience counted for the life", 0, RuleMechanicLimits.MaxXpPerFiring, true)],
        _ => []
    };

    /// <summary>
    /// The amount of a power-up of <paramref name="kind"/>, in the ranges of the rewards' power-ups: a share below 1, a strength up to the kind's most;
    /// null for a switch, which reads no amount.
    /// </summary>
    public static RuleEffectField? PowerUpAmountField(PowerUpKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (kind.IsSwitch) return null;
        return kind.IsShare
            ? new RuleEffectField("amount", $"How strong the {kind.Effect} is (a share)", 0, 0.99, false)
            : new RuleEffectField("amount", $"How strong the {kind.Effect} is", 0, kind.MaxAmount, false);
    }

    /// <summary>The text of a field of <paramref name="effect"/>, or null when it is left out.</summary>
    public static string? TextOf(RuleMechanicEffect effect, string field)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return field switch
        {
            "amount" => effect.Amount,
            "seconds" => effect.Seconds,
            "count" => effect.Count,
            "value" => effect.Value,
            "radius" => effect.Radius,
            "warningMilliseconds" => effect.WarningMilliseconds,
            _ => null
        };
    }

    /// <summary>
    /// The value of one expression of a <paramref name="trigger"/> rule at the given inputs (the editor's calculator): parsed with only the names the trigger may
    /// read, each input kept inside its range as at run time, an input not given at its example, the settings at the values of <paramref name="settings"/> (null:
    /// the defaults). Errors (field <c>trigger</c>, <c>expression</c> or <c>inputs.&lt;name&gt;</c>) instead of a value when the trigger is not known, an input is
    /// not one of the trigger's, the expression does not parse, or it gives no number.
    /// </summary>
    public static RuleExpressionValue Evaluate(RuleTrigger trigger, string? expression, IReadOnlyDictionary<string, double>? inputs, GameplayConfig? settings = null)
    {
        var errors = new List<RuleMechanicError>();
        if (!Enum.IsDefined(trigger))
            return new RuleExpressionValue(null, [new RuleMechanicError("", "trigger", $"The trigger must be one of {string.Join(", ", Enum.GetNames<RuleTrigger>())}.")]);
        if (InputsSizeError(inputs?.Count ?? 0, inputs?.Keys) is { } tooMany) return new RuleExpressionValue(null, [tooMany]);
        var known = RuleMechanicInputs.AllOf(trigger);
        foreach (var name in inputs?.Keys ?? Enumerable.Empty<string>())
            if (!known.Any(input => input.Name == name)) errors.Add(new RuleMechanicError("", $"inputs.{name}", $"A {trigger} rule has no input {name}."));
        if (string.IsNullOrWhiteSpace(expression))
        {
            errors.Add(new RuleMechanicError("", "expression", "It is empty."));
            return new RuleExpressionValue(null, errors);
        }
        var slots = RuleMechanicInputs.SlotNames(trigger);
        var parsed = Formula.Parse(expression, slots.ToHashSet(StringComparer.Ordinal));
        if (parsed.Tree is not { } tree)
        {
            var error = parsed.Errors[0];
            errors.Add(new RuleMechanicError("", "expression", error.Describe()) { Position = error.Position });
            return new RuleExpressionValue(null, errors);
        }
        if (errors.Count > 0) return new RuleExpressionValue(null, errors);
        var values = new double[slots.Count];
        for (var index = 0; index < known.Count; index++)
        {
            var input = known[index];
            var given = inputs is not null && inputs.TryGetValue(input.Name, out var value) && double.IsFinite(value) ? value : input.Example;
            values[index] = Math.Clamp(given, input.Min, input.Max);
        }
        var settingValues = RuleMechanicSettings.ValuesOf(settings);
        for (var index = 0; index < settingValues.Length && known.Count + index < values.Length; index++) values[known.Count + index] = settingValues[index];
        var result = FormulaCompiler.Compile(tree, slots).Evaluate(values);
        return double.IsFinite(result)
            ? new RuleExpressionValue(result, [])
            : new RuleExpressionValue(null, [new RuleMechanicError("", "expression", $"Gives {Text(result)} at these inputs; it must give a number.")]);
    }

    /// <summary>
    /// Why the inputs of a call of the calculator are too many to read (more than <see cref="RuleMechanicLimits.MaxEvaluateInputs"/>, or a name longer than
    /// <see cref="RuleMechanicLimits.MaxInputNameLength"/>); null when they are not. Checked before anything is worked out.
    /// </summary>
    public static RuleMechanicError? InputsSizeError(int count, IEnumerable<string>? names)
    {
        if (count > RuleMechanicLimits.MaxEvaluateInputs) return new RuleMechanicError("", "inputs", $"At most {RuleMechanicLimits.MaxEvaluateInputs} inputs are taken.");
        return names?.Any(name => name is null || name.Length > RuleMechanicLimits.MaxInputNameLength) == true
            ? new RuleMechanicError("", "inputs", $"An input's name is at most {RuleMechanicLimits.MaxInputNameLength} characters.")
            : null;
    }

    /// <summary>Throws <see cref="RuleMechanicInvalidException"/> with every error when the rules would not be accepted.</summary>
    /// <param name="settings">The config whose settings the expressions read (the one being saved); null: the defaults.</param>
    public static void EnsureValid(IReadOnlyList<RuleMechanicDefinition> rules, GameplayConfig? settings = null)
    {
        var errors = Errors(rules, settings);
        if (errors.Count > 0) throw new RuleMechanicInvalidException(errors);
    }

    /// <summary>
    /// Every error of the rules: those of each rule first, then those of the list (ids used twice). Too many rules is the only error said: none of them is
    /// checked, so a list far too long costs nothing to refuse.
    /// </summary>
    public static IReadOnlyList<RuleMechanicError> Errors(IReadOnlyList<RuleMechanicDefinition> rules, GameplayConfig? settings = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var errors = new List<RuleMechanicError>();
        if (rules.Count == 0) return errors;
        if (rules.Count > RuleMechanicLimits.MaxRules) return [new RuleMechanicError("", "", $"There may be at most {RuleMechanicLimits.MaxRules} rule mechanics.")];
        var values = RuleMechanicSettings.ValuesOf(settings);
        foreach (var rule in rules)
        {
            if (rule is null) errors.Add(new RuleMechanicError("", "", "A rule is empty."));
            else errors.AddRange(Errors(rule, values));
        }
        var repeated = rules.Where(rule => rule is not null).GroupBy(rule => rule.Id, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1);
        errors.AddRange(repeated.Select(group => new RuleMechanicError(group.Key, "id", "Two rules share this id.")));
        return errors;
    }

    /// <summary>Every error of one rule, by field.</summary>
    /// <param name="settings">The config whose settings the expressions read; null: the defaults.</param>
    public static IReadOnlyList<RuleMechanicError> Errors(RuleMechanicDefinition rule, GameplayConfig? settings = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Errors(rule, RuleMechanicSettings.ValuesOf(settings));
    }

    private static List<RuleMechanicError> Errors(RuleMechanicDefinition rule, double[] settings)
    {
        var errors = new List<RuleMechanicError>();
        var id = rule.Id ?? "";
        void Add(string field, string message, int? position = null) => errors.Add(new RuleMechanicError(id, field, message) { Position = position });

        IdErrors(id, Add);
        if (rule.Version < RuleMechanicDefinition.CurrentVersion) Add("version", $"The version counts the saves of the rule, from {RuleMechanicDefinition.CurrentVersion}.");
        if (!Enum.IsDefined(rule.Status)) Add("status", "The status must be Off, Trial or Live.");
        TextErrors("nameEn", rule.NameEn, RuleMechanicLimits.MaxNameLength, Add);
        TextErrors("namePt", rule.NamePt, RuleMechanicLimits.MaxNameLength, Add);
        TextErrors("description", rule.Description, RuleMechanicLimits.MaxDescriptionLength, Add);
        if (!Enum.IsDefined(rule.Trigger))
        {
            Add("trigger", $"The trigger must be one of {string.Join(", ", Enum.GetNames<RuleTrigger>())}.");
            return errors;
        }
        PaceErrors(rule, Add);
        // A rule too big to check is refused for its size alone: no expression of it is parsed nor run on the grid.
        if (SizeErrors(rule, id, Add)) return errors;
        var check = new ExpressionCheck(rule.Trigger, settings);
        if (!string.IsNullOrWhiteSpace(rule.When)) check.Run("when", rule.When, double.NegativeInfinity, double.PositiveInfinity, Add);
        EffectErrors(rule, check, Add);
        return errors;
    }

    /// <summary>The fields of an effect that hold an expression.</summary>
    private static readonly string[] ExpressionFields = ["amount", "seconds", "count", "value", "radius", "warningMilliseconds"];

    /// <summary>
    /// Whether the rule is too big to check: an id, a name or a description too long (their errors are said where they are checked), more than
    /// <see cref="RuleMechanicLimits.MaxEffects"/> effects, or an expression longer than the formulas' <see cref="Formula.MaxLength"/>; the last two are said here.
    /// </summary>
    private static bool SizeErrors(RuleMechanicDefinition rule, string id, Action<string, string, int?> add)
    {
        var effects = rule.Effects ?? [];
        if (effects.Count > RuleMechanicLimits.MaxEffects)
        {
            add("effects", $"A rule has {RuleMechanicLimits.MinEffects} to {RuleMechanicLimits.MaxEffects} effects.", null);
            return true;
        }
        var oversize = id.Length > RuleMechanicLimits.MaxIdLength || (rule.NameEn?.Length ?? 0) > RuleMechanicLimits.MaxNameLength
                       || (rule.NamePt?.Length ?? 0) > RuleMechanicLimits.MaxNameLength || (rule.Description?.Length ?? 0) > RuleMechanicLimits.MaxDescriptionLength;
        var tooLong = $"It is longer than {Formula.MaxLength} characters.";
        if (rule.When is { Length: > Formula.MaxLength })
        {
            add("when", tooLong, null);
            oversize = true;
        }
        for (var index = 0; index < effects.Count; index++)
        {
            if (effects[index] is not { } effect) continue;
            foreach (var field in ExpressionFields.Where(field => TextOf(effect, field) is { Length: > Formula.MaxLength }))
            {
                add($"effects[{index}].{field}", tooLong, null);
                oversize = true;
            }
        }
        return oversize;
    }

    private static void IdErrors(string id, Action<string, string, int?> add)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            add("id", "A rule needs an id.", null);
            return;
        }
        if (id.Length is < RuleMechanicLimits.MinIdLength or > RuleMechanicLimits.MaxIdLength || !IdPattern().IsMatch(id))
            add("id", $"The id must be {RuleMechanicLimits.MinIdLength} to {RuleMechanicLimits.MaxIdLength} small letters, digits or dashes.", null);
        else if (ReservedIds.Contains(id))
            add("id", $"The id '{id}' is taken: its tool rule_{id.Replace('-', '_')} is a tool of the MCP server already. Pick another.", null);
    }

    /// <summary>
    /// The ids a rule may not have: each makes <c>rule_&lt;id&gt;</c> or <c>change_rule_&lt;id&gt;</c> (dashes as underscores) the name of a tool the MCP server
    /// already has (<c>rule_mechanics</c>, <c>rule_mechanic_options</c>, <c>rule_rewards</c>), so the rule could have no tools of its own. A test of the manager
    /// works them out from the tools it registers and holds this list to them (docs/MCP.md).
    /// </summary>
    public static IReadOnlySet<string> ReservedIds { get; } = new HashSet<string>(StringComparer.Ordinal) { "mechanics", "mechanic-options", "rewards" };

    private static void TextErrors(string field, string? text, int maxLength, Action<string, string, int?> add)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (text.Length > maxLength) add(field, $"It is longer than {maxLength} characters.", null);
        if (text.Any(char.IsControl)) add(field, "It has a control character (a line break or a tab).", null);
        if (text.Contains('<') || text.Contains('>')) add(field, "It may not hold < or >.", null);
    }

    private static void PaceErrors(RuleMechanicDefinition rule, Action<string, string, int?> add)
    {
        if (!(rule.Chance >= 0 && rule.Chance <= 1)) add("chance", "The chance must be 0 to 1.", null);
        if (!(rule.CooldownSeconds >= 0 && rule.CooldownSeconds <= RuleMechanicLimits.MaxCooldownSeconds))
            add("cooldownSeconds", $"The cooldown must be 0 to {RuleMechanicLimits.MaxCooldownSeconds} seconds.", null);
        if (rule.MostPerLife is < 1 or > RuleMechanicLimits.MaxPerLife) add("mostPerLife", $"A rule fires 1 to {RuleMechanicLimits.MaxPerLife} times a life.", null);
        if (rule.Trigger == RuleTrigger.Tick)
        {
            if (rule.EverySeconds is not { } every || !(every >= RuleMechanicLimits.MinEverySeconds && every <= RuleMechanicLimits.MaxEverySeconds))
                add("everySeconds", $"A Tick rule comes every {RuleMechanicLimits.MinEverySeconds} to {RuleMechanicLimits.MaxEverySeconds} seconds.", null);
        }
        else if (rule.EverySeconds is not null) add("everySeconds", "Only a Tick rule has everySeconds.", null);
    }

    private static void EffectErrors(RuleMechanicDefinition rule, ExpressionCheck check, Action<string, string, int?> add)
    {
        var effects = rule.Effects ?? [];
        if (effects.Count < RuleMechanicLimits.MinEffects || effects.Count > RuleMechanicLimits.MaxEffects)
            add("effects", $"A rule has {RuleMechanicLimits.MinEffects} to {RuleMechanicLimits.MaxEffects} effects.", null);
        for (var index = 0; index < effects.Count; index++)
        {
            var effect = effects[index];
            var at = $"effects[{index}]";
            if (effect is null)
            {
                add(at, "The effect is empty.", null);
                continue;
            }
            if (!Enum.IsDefined(effect.Effect))
            {
                add($"{at}.effect", $"The effect must be one of {string.Join(", ", Enum.GetNames<RuleEffectKind>())}.", null);
                continue;
            }
            if (!Enum.IsDefined(effect.Target)) add($"{at}.target", "The target must be Self or Other.", null);
            else if (effect.Target == RuleTarget.Other && !RuleMechanicInputs.HasOther(rule.Trigger))
                add($"{at}.target", $"A {rule.Trigger} rule has no other snake: the target must be Self.", null);
            foreach (var field in FieldsToCheck(effect, at, add))
            {
                var text = TextOf(effect, field.Name) ?? field.Default;
                if (string.IsNullOrWhiteSpace(text)) add($"{at}.{field.Name}", "It is missing.", null);
                else check.Run($"{at}.{field.Name}", text, field.Min, field.Max, add);
            }
        }
    }

    /// <summary>The fields of the effect to check; for a power-up, the amount only when its kind reads one, and the kind itself is checked.</summary>
    private static IEnumerable<RuleEffectField> FieldsToCheck(RuleMechanicEffect effect, string at, Action<string, string, int?> add)
    {
        if (effect.Effect != RuleEffectKind.PowerUp) return FieldsOf(effect.Effect);
        if (PerkReward.PowerUpKindOf(effect.Kind) is not { } kind)
        {
            add($"{at}.kind", $"The power-up must be one of {string.Join(", ", PerkReward.PowerUpKinds.Select(known => known.Effect))}.", null);
            return [FieldsOf(RuleEffectKind.PowerUp)[0]];
        }
        return PowerUpAmountField(kind) is { } amount ? [FieldsOf(RuleEffectKind.PowerUp)[0], amount] : [FieldsOf(RuleEffectKind.PowerUp)[0]];
    }

    /// <summary>Parses expressions of one trigger and runs them over the sample grid of the inputs they read.</summary>
    private sealed class ExpressionCheck(RuleTrigger trigger, double[] settings)
    {
        private readonly IReadOnlyList<FormulaInputDescriptor> _inputs = RuleMechanicInputs.AllOf(trigger);
        private readonly IReadOnlyList<string> _slots = RuleMechanicInputs.SlotNames(trigger);
        private IReadOnlySet<string>? _allowed;

        public void Run(string field, string text, double least, double most, Action<string, string, int?> add)
        {
            var parsed = Formula.Parse(text, _allowed ??= _slots.ToHashSet(StringComparer.Ordinal));
            if (parsed.Tree is not { } tree)
            {
                var error = parsed.Errors[0];
                add(field, error.Describe(), error.Position);
                return;
            }
            var compiled = FormulaCompiler.Compile(tree, _slots);
            if (GridProblem(compiled, least, most) is { } problem) add(field, problem, null);
        }

        /// <summary>The first point of the grid where the expression is not finite or out of range, described; null when there is none.</summary>
        private string? GridProblem(CompiledFormula compiled, double least, double most)
        {
            var slots = new double[_slots.Count];
            for (var index = 0; index < _inputs.Count; index++) slots[index] = _inputs[index].Example;
            for (var index = 0; index < settings.Length && _inputs.Count + index < slots.Length; index++) slots[_inputs.Count + index] = settings[index];
            var used = compiled.UsedSlots.Where(slot => slot < _inputs.Count).ToArray();
            var grid = Grid(used.Select(slot => _inputs[slot]).ToArray());
            var position = new int[used.Length];
            while (true)
            {
                for (var input = 0; input < used.Length; input++) slots[used[input]] = grid[input][position[input]];
                var result = compiled.Evaluate(slots);
                if (!double.IsFinite(result)) return $"Gives {Text(result)} at {InputsText(used, slots)}; it must give a number.";
                if (result < least || result > most)
                    return $"Gives {Text(result)} at {InputsText(used, slots)}; it must give {Text(least)} to {Text(most)}.";
                if (!Advance(position, grid)) return null;
            }
        }

        private string InputsText(int[] used, double[] slots)
            => used.Length == 0 ? "any input" : string.Join(", ", used.Select(slot => $"{_inputs[slot].Name} = {Text(slots[slot])}"));
    }

    private static bool Advance(int[] position, double[][] grid)
    {
        for (var input = 0; input < position.Length; input++)
        {
            if (++position[input] < grid[input].Length) return true;
            position[input] = 0;
        }
        return false;
    }

    /// <summary>
    /// The values the sample grid takes for each input, as the formulas' grid (3b): its least, its largest, its example and points between, closer
    /// together near the least, as many as fit in <see cref="MostGridEvaluations"/> over all inputs.
    /// </summary>
    private static double[][] Grid(IReadOnlyList<FormulaInputDescriptor> inputs)
    {
        if (inputs.Count == 0) return [];
        var count = Math.Min(MostValuesPerInput, (int)Math.Floor(Math.Pow(MostGridEvaluations, 1.0 / inputs.Count) + 1e-9));
        return inputs.Select(input =>
        {
            var between = Math.Max(0, count - 3);
            var values = Enumerable.Range(1, between).Select(step => input.Min + (input.Max - input.Min) * Math.Pow((double)step / (between + 1), 3));
            return values.Append(input.Min).Append(input.Max).Append(input.Example).Distinct().Order().ToArray();
        }).ToArray();
    }

    private static string Text(double value)
        => double.IsNaN(value) ? "NaN" : double.IsPositiveInfinity(value) ? "infinity" : double.IsNegativeInfinity(value) ? "-infinity"
            : value.ToString("G10", CultureInfo.InvariantCulture);
}
