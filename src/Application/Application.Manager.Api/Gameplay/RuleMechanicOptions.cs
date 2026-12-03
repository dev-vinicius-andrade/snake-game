using System.Reflection;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Gameplay;

/// <summary>One input an expression of a rule may read, with the range it is kept in.</summary>
public sealed record RuleMechanicInputOption(string Name, double Min, double Max);

/// <summary>A trigger and the inputs it has of its own (besides <see cref="RuleMechanicOptionsView.CommonInputs"/>).</summary>
public sealed record RuleMechanicTriggerOption(string Name, IReadOnlyList<RuleMechanicInputOption> Inputs);

/// <summary>An effect and the fields it reads: its expressions, and for some a kind (<c>kind</c>) or a switch (<c>canKill</c>, <c>headsToo</c>).</summary>
public sealed record RuleMechanicEffectOption(string Name, IReadOnlyList<string> Fields);

/// <summary>What a rule mechanic is made of, for the editor and the MCP tools (docs/RULE_MECHANICS.md).</summary>
public sealed record RuleMechanicOptionsView(
    IReadOnlyList<RuleMechanicTriggerOption> Triggers,
    IReadOnlyList<RuleMechanicInputOption> CommonInputs,
    IReadOnlyList<RuleMechanicEffectOption> Effects,
    IReadOnlyList<string> Targets,
    IReadOnlyList<string> Statuses,
    IReadOnlyList<string> PowerUpKinds,
    IReadOnlyList<string> SettingInputs,
    IReadOnlyDictionary<string, object?> Limits);

/// <summary>
/// The options of rule mechanics, read from the domain (<see cref="RuleMechanicInputs"/>, <see cref="RuleMechanicRules.FieldsOf"/>,
/// <see cref="RuleMechanicLimits"/>), so a trigger, an input, an effect or a limit added there shows here with no code of its own.
/// </summary>
public static class RuleMechanicOptions
{
    /// <summary>
    /// The options as one caller may see them. <see cref="RuleMechanicOptionsView.SettingInputs"/> are the number settings an expression may read by name
    /// (<see cref="RuleMechanicSettings"/>), which never holds an owner-only setting, so no caller is shown one.
    /// </summary>
    public static RuleMechanicOptionsView View { get; } = Build();

    private static RuleMechanicOptionsView Build() => new(
        Enum.GetValues<RuleTrigger>().Select(trigger => new RuleMechanicTriggerOption(trigger.ToString(), RuleMechanicInputs.Of(trigger).Select(Input).ToList())).ToList(),
        RuleMechanicInputs.Common.Select(Input).ToList(),
        Enum.GetValues<RuleEffectKind>().Select(effect => new RuleMechanicEffectOption(effect.ToString(), FieldsOf(effect))).ToList(),
        Enum.GetNames<RuleTarget>(),
        Enum.GetNames<RuleMechanicStatus>(),
        PerkReward.PowerUpKinds.Select(kind => kind.Effect).ToList(),
        RuleMechanicSettings.ShortNames,
        Limits());

    /// <summary>The fields an effect reads, in the order the editor shows them: the kind of a power-up first, its expressions, then its switch.</summary>
    public static IReadOnlyList<string> FieldsOf(RuleEffectKind effect)
    {
        var fields = new List<string>();
        if (effect == RuleEffectKind.PowerUp) fields.Add("kind");
        fields.AddRange(RuleMechanicRules.FieldsOf(effect).Select(field => field.Name));
        if (effect == RuleEffectKind.TakeMass) fields.Add("canKill");
        if (effect == RuleEffectKind.Strike) fields.Add("headsToo");
        return fields;
    }

    private static RuleMechanicInputOption Input(Domain.Game.Settings.Formulas.FormulaInputDescriptor input) => new(input.Name, input.Min, input.Max);

    /// <summary>Every public constant of <see cref="RuleMechanicLimits"/>, by its name in camel case.</summary>
    private static SortedDictionary<string, object?> Limits()
        => new(typeof(RuleMechanicLimits).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .ToDictionary(field => char.ToLowerInvariant(field.Name[0]) + field.Name[1..], field => field.GetRawConstantValue()), StringComparer.Ordinal);
}
