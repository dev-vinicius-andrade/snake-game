using Domain.Game.Rules;
using Domain.Game.Settings.Formulas;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Services;

/// <summary>A number field of an effect, compiled: the expression and the range its result is kept in.</summary>
internal readonly record struct CompiledNumber(CompiledFormula Formula, double Min, double Max, bool Integer)
{
    /// <summary>The value for these slots, kept in the range and rounded when whole; the least when the expression gives no number.</summary>
    public double Evaluate(ReadOnlySpan<double> slots)
    {
        var value = Formula.Evaluate(slots);
        value = double.IsFinite(value) ? Math.Clamp(value, Min, Max) : Min;
        return Integer ? Math.Round(value, MidpointRounding.AwayFromZero) : value;
    }
}

/// <summary>An effect of a rule, compiled: its numbers in the order of <see cref="RuleMechanicRules.FieldsOf"/> (a power-up's amount only when its kind reads one).</summary>
internal sealed class CompiledRuleEffect(RuleMechanicEffect effect, CompiledNumber[] numbers, PowerUpKind? powerUp)
{
    public RuleEffectKind Kind { get; } = effect.Effect;
    public RuleTarget Target { get; } = effect.Target;
    public bool CanKill { get; } = effect.CanKill;
    public bool HeadsToo { get; } = effect.HeadsToo;
    public PowerUpKind? PowerUp { get; } = powerUp;
    public CompiledNumber[] Numbers { get; } = numbers;
}

/// <summary>A rule of the revision in force, compiled once: its condition, its pace and its effects. <see cref="Index"/> is its place in the revision.</summary>
internal sealed class CompiledRule(RuleMechanicDefinition definition, int index, CompiledFormula? when, CompiledRuleEffect[] effects)
{
    private int _failures;
    private string? _switchedOff;

    public RuleMechanicDefinition Definition { get; } = definition;
    public int Index { get; } = index;
    public RuleTrigger Trigger { get; } = definition.Trigger;
    public CompiledFormula? When { get; } = when;
    public double Chance { get; } = definition.Chance;
    public TimeSpan Cooldown { get; } = TimeSpan.FromSeconds(definition.CooldownSeconds);
    public int MostPerLife { get; } = definition.MostPerLife;
    public TimeSpan Every { get; } = TimeSpan.FromSeconds(definition.EverySeconds ?? 0);
    public CompiledRuleEffect[] Effects { get; } = effects;

    /// <summary>Why the server switched it off until the revision changes; null while it runs.</summary>
    public string? SwitchedOff => Volatile.Read(ref _switchedOff);

    /// <summary>Counts a failure. True when it is the one that switches the rule off on the server.</summary>
    public bool Failed(string reason)
    {
        if (Interlocked.Increment(ref _failures) < RuleMechanicLimits.FailuresToSwitchOff || SwitchedOff is not null) return false;
        return Interlocked.CompareExchange(ref _switchedOff, reason, null) is null;
    }

    /// <summary>The rule fired without failing: its failures were not in a row.</summary>
    public void Succeeded()
    {
        if (Volatile.Read(ref _failures) != 0) Interlocked.Exchange(ref _failures, 0);
    }
}

/// <summary>The rules of one revision, compiled and indexed by trigger, with the values of the settings their expressions read.</summary>
internal sealed class RuleSet
{
    public static RuleSet Empty { get; } = new([], []);

    private RuleSet(CompiledRule[] all, double[] settings)
    {
        All = all;
        Settings = settings;
        var triggers = Enum.GetValues<RuleTrigger>();
        ByTrigger = new CompiledRule[triggers.Max(trigger => (int)trigger) + 1][];
        Wanted = new bool[ByTrigger.Length];
        foreach (var trigger in triggers)
        {
            ByTrigger[(int)trigger] = all.Where(rule => rule.Trigger == trigger).ToArray();
            Wanted[(int)trigger] = ByTrigger[(int)trigger].Length > 0;
        }
        WantsSnakes = Wanted[(int)RuleTrigger.Tick] || Wanted[(int)RuleTrigger.EnterEvent];
    }

    /// <summary>Every rule that may run (not Off), in id order.</summary>
    public CompiledRule[] All { get; }

    /// <summary>The rules of each trigger, in id order.</summary>
    public CompiledRule[][] ByTrigger { get; }

    /// <summary>Whether a trigger has a rule: the one check a moment costs.</summary>
    public bool[] Wanted { get; }

    /// <summary>Whether the runner looks at every living snake each frame (Tick or EnterEvent rules).</summary>
    public bool WantsSnakes { get; }

    /// <summary>The values of <see cref="RuleMechanicSettings.Names"/> in the config of the revision.</summary>
    public double[] Settings { get; }

    public bool IsEmpty => All.Length == 0;

    /// <summary>The slots an expression of <paramref name="trigger"/> reads: its inputs, then the settings.</summary>
    public int SlotCount(RuleTrigger trigger) => RuleMechanicInputs.Common.Count + RuleMechanicInputs.Of(trigger).Count + Settings.Length;

    /// <summary>The rules that may run, compiled; the rules must have been checked.</summary>
    public static RuleSet Compile(IReadOnlyList<RuleMechanicDefinition> rules, double[] settings)
    {
        var runnable = rules.Where(rule => rule.Enabled).OrderBy(rule => rule.Id, StringComparer.Ordinal).ToArray();
        if (runnable.Length == 0) return settings.Length == 0 ? Empty : new RuleSet([], settings);
        var compiled = runnable.Select((rule, index) => CompileRule(rule, index)).ToArray();
        return new RuleSet(compiled, settings);
    }

    private static CompiledRule CompileRule(RuleMechanicDefinition rule, int index)
    {
        var slots = RuleMechanicInputs.SlotNames(rule.Trigger);
        CompiledFormula Compile(string text)
        {
            var entry = FormulaCache.Get($"ruleMechanics.{rule.Trigger}", text, slots);
            return entry.Compiled ?? throw new ArgumentException($"Rule '{rule.Id}': {entry.Error?.Describe()}");
        }

        var when = string.IsNullOrWhiteSpace(rule.When) ? null : Compile(rule.When);
        var effects = rule.Effects.Select(effect =>
        {
            var powerUp = effect.Effect == RuleEffectKind.PowerUp ? PerkReward.PowerUpKindOf(effect.Kind) : null;
            var fields = effect.Effect == RuleEffectKind.PowerUp
                ? new[] { RuleMechanicRules.FieldsOf(RuleEffectKind.PowerUp)[0], powerUp is null ? null : RuleMechanicRules.PowerUpAmountField(powerUp) }
                    .OfType<RuleEffectField>().ToArray()
                : RuleMechanicRules.FieldsOf(effect.Effect).ToArray();
            var numbers = fields.Select(field => new CompiledNumber(Compile(RuleMechanicRules.TextOf(effect, field.Name) ?? field.Default ?? "0"),
                field.Min, field.Max, field.Integer)).ToArray();
            return new CompiledRuleEffect(effect, numbers, powerUp);
        }).ToArray();
        return new CompiledRule(rule, index, when, effects);
    }
}

/// <summary>
/// The rule mechanics this game server runs (docs/RULE_MECHANICS.md): the rules of the config revision in force, compiled once and indexed by trigger,
/// and those it switched off because they failed <see cref="RuleMechanicLimits.FailuresToSwitchOff"/> times in a row (counted across the rooms of the
/// server). A new revision brings every rule back.
/// </summary>
public sealed class RuleMechanicCatalog
{
    private volatile RuleSet _set = RuleSet.Empty;
    private volatile IReadOnlyList<RuleMechanicDefinition> _rules = [];

    public RuleMechanicCatalog(IReadOnlyList<RuleMechanicDefinition>? rules = null, GameplayConfig? settings = null)
    {
        if (rules is not null) Reconfigure(rules, settings);
    }

    /// <summary>The rules in force, whatever their status.</summary>
    public IReadOnlyList<RuleMechanicDefinition> Rules => _rules;

    internal RuleSet Current => _set;

    /// <summary>Takes the rules (and the settings their expressions read) of a new config revision.</summary>
    public void Reconfigure(GameplayConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        Reconfigure(config.RuleMechanics ?? [], config);
    }

    /// <summary>Takes the rules of a new revision; rules that do not hold up are refused whole and the old ones stay.</summary>
    /// <param name="settings">The config whose settings the expressions read; null: the defaults.</param>
    public void Reconfigure(IReadOnlyList<RuleMechanicDefinition> rules, GameplayConfig? settings = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        RuleMechanicRules.EnsureValid(rules, settings);
        Take(rules, settings);
    }

    /// <summary>
    /// Takes the rules of a config that was checked whole (<see cref="GameplayConfig.EnsureValid"/>, which checks its rules with its settings) without
    /// checking them again: a revision is checked once.
    /// </summary>
    public void ReconfigureChecked(GameplayConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        Take(config.RuleMechanics ?? [], config);
    }

    private void Take(IReadOnlyList<RuleMechanicDefinition> rules, GameplayConfig? settings)
    {
        var values = rules.Count == 0 ? [] : RuleMechanicSettings.ValuesOf(settings);
        _set = RuleSet.Compile(rules, values);
        _rules = rules.ToArray();
    }

    /// <summary>Whether a rule may answer <paramref name="trigger"/>: one array check, so a moment without a rule costs nothing more.</summary>
    public bool Wants(RuleTrigger trigger)
    {
        var wanted = _set.Wanted;
        var index = (int)trigger;
        return (uint)index < (uint)wanted.Length && wanted[index];
    }

    /// <summary>The rules switched off on this server and why, until the next revision.</summary>
    public IReadOnlyDictionary<string, string> SwitchedOff
        => _set.All.Where(rule => rule.SwitchedOff is not null).ToDictionary(rule => rule.Definition.Id, rule => rule.SwitchedOff!);

    /// <summary>Whether the rule <paramref name="id"/> is switched off on this server.</summary>
    public bool IsSwitchedOff(string id) => _set.All.Any(rule => rule.SwitchedOff is not null && string.Equals(rule.Definition.Id, id, StringComparison.OrdinalIgnoreCase));
}
