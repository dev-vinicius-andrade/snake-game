using System.ComponentModel;
using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// The rule mechanics administrators made (docs/RULE_MECHANICS.md), what a rule is made of, and a check of one. Read only, always through
/// <see cref="RuleMechanicsAdmin"/>, as the admin page reads them. The names and descriptions in a rule were typed by an administrator.
/// </summary>
[McpServerToolType]
public sealed class RuleMechanicReadTools(RuleMechanicsAdmin rules)
{
    [McpServerTool(Name = "rule_mechanics", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The rule mechanics administrators made (docs/RULE_MECHANICS.md), in the order they were made, each in full: id, status (Off is a draft, Trial runs only in rooms "
                 + "where it is switched on as rule:<id>, Live runs in every room), version (counts its saves), names, trigger, condition (when), chance, cooldown, most firings a "
                 + "life, everySeconds for a Tick rule, and its effects. Each rule also has tools of its own, rule_<id> and change_rule_<id> (dashes as underscores). " + McpDescriptions.Data)]
    public CallToolResult RuleMechanics()
    {
        var all = rules.List();
        return McpResults.Ok(new
        {
            total = all.Count,
            revision = rules.Revision,
            rules = all,
            tools = all.Select(rule => new { id = rule.Id, read = "rule_" + RuleMechanicParts.ToolPart(rule.Id), change = "change_rule_" + RuleMechanicParts.ToolPart(rule.Id) }),
        });
    }

    [McpServerTool(Name = "rule_mechanic_options", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("What a rule mechanic is made of, so one can be written without guessing: the triggers and the inputs each has, the inputs every trigger has, the effects and the "
                 + "fields each reads, the targets, statuses and power-up kinds, the number settings an expression may read by name, every limit, the fields of a rule and of an "
                 + "effect, and a valid example rule. Check a rule with check_rule_mechanic before saving it.")]
    public CallToolResult RuleMechanicOptions() => McpResults.Ok(new
    {
        options = Gameplay.RuleMechanicOptions.View,
        ruleFields = RuleMechanicParts.RuleFieldNames,
        effectFields = RuleMechanicParts.EffectFieldNames,
        expressions = "when and every number of an effect are expressions of the game's formula language over the rule's inputs: the common inputs, the trigger's own, and "
                      + "the settingInputs by name. Numbers, + - * / ^, parentheses, comparisons (< <= > >= == !=, 1 or 0), min, max, clamp, floor, ceil, round, abs, sqrt, log, "
                      + "exp, pow, if(cond, a, b). There is no and/or: a product of comparisons is both, max of them either. when left out or empty is always; not 0 fires.",
        statusMeaning = new
        {
            off = RuleMechanicWords.StatusMeaning(RuleMechanicStatus.Off, "<id>"),
            trial = RuleMechanicWords.StatusMeaning(RuleMechanicStatus.Trial, "<id>"),
            live = RuleMechanicWords.StatusMeaning(RuleMechanicStatus.Live, "<id>"),
        },
        targets = "Self is the snake of the moment; Other is the other snake of a Hit, Hurt or Kill (no other trigger has one).",
        version = "version counts the saves of a rule, from 1: send the stored one when replacing a rule (a stale one is refused), or leave it out to replace whatever is stored.",
        exampleRule = Example,
        thisKey = new
        {
            level = "mcp admin",
            may = "make rules, change them, put them Off, Trial or Live, delete them",
        },
    });

    [McpServerTool(Name = "check_rule_mechanic", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Checks a rule mechanic with the game's own rules and changes nothing: whether it would be accepted (valid) and every reason it would be refused, each as "
                 + "path: message (when: ..., effects[0].seconds: ...). Every expression must parse with the rule's inputs and stay in its field's range on a grid of them. "
                 + "Read rule_mechanic_options first for what a rule is made of. A field a rule does not have is refused, not ignored.")]
    public CallToolResult CheckRuleMechanic([Description(RuleParameter)] Dictionary<string, JsonElement> rule)
    {
        var read = RuleMechanicParts.Parse(rule);
        if (read.Rule is null) return McpResults.Error(read.Error! + " Nothing was changed.");
        var problems = rules.Check(read.Rule);
        return McpResults.Ok(new { valid = problems.Count == 0, problems });
    }

    [McpServerTool(Name = "evaluate_rule_expression", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Works out one expression of a rule mechanic (a condition or an effect's number) with the settings in force, at the given inputs: an input left out is at its "
                 + "example, and every input is kept in its range as the game keeps it. Answers { value } or, instead, { problems } as path: message (trigger, expression, "
                 + "inputs.<name>): an unknown trigger, an input the trigger does not have, an expression that does not parse or gives no number. Changes nothing. "
                 + "rule_mechanic_options lists the triggers, their inputs and the settings an expression may read.")]
    public CallToolResult EvaluateRuleExpression(
        [Description("The trigger whose inputs the expression reads, for example Kill.")] string trigger,
        [Description("The expression, for example otherMass >= 2 * mass.")] string expression,
        [Description("The inputs by name, for example {\"otherMass\": 400, \"mass\": 150}; an input left out is at its example.")] IReadOnlyDictionary<string, JsonElement>? inputs = null)
    {
        var (value, problems) = rules.Evaluate(trigger, expression, inputs);
        return value is { } number && problems.Count == 0 ? McpResults.Ok(new { value = number }) : McpResults.Ok(new { problems });
    }

    internal const string RuleParameter = "The whole rule: field name to value, by the names rule_mechanic_options lists (camel case; enums by name, for example trigger Kill, "
                                          + "effect PowerUp). Needs at least id, trigger and effects. Left out, a field has its default; a status left out is Off.";

    /// <summary>The example of docs/RULE_MECHANICS.md, as a Trial rule: a valid rule to start from.</summary>
    public static RuleMechanicDefinition Example { get; } = new()
    {
        Id = "giant-slayer", Status = RuleMechanicStatus.Trial, NameEn = "Giant slayer", NamePt = "Mata-gigante", Description = "Speed for a big kill",
        Trigger = RuleTrigger.Kill, When = "otherMass >= 2 * mass", CooldownSeconds = 10,
        Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.PowerUp, Target = RuleTarget.Self, Kind = "BoostSpeed", Seconds = "3", Amount = "2" }],
    };
}
