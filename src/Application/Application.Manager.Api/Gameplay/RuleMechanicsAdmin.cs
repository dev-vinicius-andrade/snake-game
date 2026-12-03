using System.Text.Json;
using Domain.Game.Rules;
using McpChangeLog = Application.Manager.Api.Mcp.McpChangeLog;
using McpGameplayWrites = Application.Manager.Api.Mcp.McpGameplayWrites;

namespace Application.Manager.Api.Gameplay;

/// <summary>What an administrator's action on rule mechanics came to.</summary>
public enum RuleMechanicOutcome
{
    /// <summary>Saved, or nothing to save (<see cref="RuleMechanicResult.Lines"/> empty): <see cref="RuleMechanicResult.Rule"/> is the rule as it stands.</summary>
    Done,
    NotFound,
    /// <summary>The rule would not be accepted: see <see cref="RuleMechanicResult.Problems"/>.</summary>
    Invalid,
    /// <summary>The rule was saved by someone else since the version sent was read: see <see cref="RuleMechanicResult.Problems"/>. Nothing was saved.</summary>
    Stale,
    /// <summary>The gameplay config is no longer at the revision the change was worked out on (an MCP confirm). Nothing was saved.</summary>
    RevisionChanged,
}

/// <summary>The outcome, the rule as it now stands (when there is one), the reasons it was refused (<c>path: message</c>), and the lines that say what changed.</summary>
public sealed record RuleMechanicResult(RuleMechanicOutcome Outcome, RuleMechanicDefinition? Rule = null, IReadOnlyList<string>? Problems = null,
    IReadOnlyList<string>? Lines = null, string? Revision = null)
{
    public IReadOnlyList<string> Reasons => Problems ?? [];

    public IReadOnlyList<string> Changes => Lines ?? [];
}

/// <summary>
/// Everything an administrator can do with rule mechanics (docs/RULE_MECHANICS.md): list, read, check, create or replace (against the rule's
/// <see cref="RuleMechanicDefinition.Version"/>: a stale one is refused), set the status, delete. The admin page's routes and the MCP tools (the generic ones
/// and the generated <c>change_rule_&lt;id&gt;</c>) all go through it, so the rules hold in one place: every save is checked by
/// <see cref="RuleMechanicRules"/> with the rest of the list and the config's settings, any administrator may do everything, Live included
/// (docs/research/CONFIG_ENGINE.md, decision 7), and every change is written to the change log with who made it. The rules live in the gameplay config
/// (<see cref="GameplayConfig.RuleMechanics"/>), so they reach the game servers with its revision.
/// </summary>
public sealed class RuleMechanicsAdmin(IGameplayConfigStore store, McpChangeLog? history = null, ILogger<RuleMechanicsAdmin>? logger = null)
{
    public const string SaveTool = "save_rule_mechanic";
    public const string StatusTool = "set_rule_mechanic_status";
    public const string DeleteTool = "delete_rule_mechanic";

    /// <summary>How many times a change is tried when another writer moved the revision between the read and the save (no revision was asked for).</summary>
    private const int Attempts = 3;

    private sealed record Step(List<RuleMechanicDefinition>? Next, RuleMechanicResult? Stop, IReadOnlyList<string> Lines, string? Id)
    {
        public static Step Stopped(RuleMechanicResult result) => new(null, result, [], null);
    }

    /// <summary>The revision of the gameplay config the rules are in.</summary>
    public string Revision => store.Current.Revision;

    /// <summary>The rules in the order they were made.</summary>
    public IReadOnlyList<RuleMechanicDefinition> List() => store.Current.Config.RuleMechanics ?? [];

    public RuleMechanicDefinition? Get(string id) => Find(List(), id);

    /// <summary>
    /// The reasons the rule would be refused if saved now (<c>path: message</c>, a stale version aside); none when it would be accepted. Nothing is saved.
    /// What the whole list would say: but when the rules stored hold up (looked at once per revision) and the list stays within
    /// <see cref="RuleMechanicLimits.MaxRules"/>, only the rule checked can have an error (the others are the stored ones, and the rule takes the place of the
    /// one with its id, so no id is used twice), so only it is checked: the editor checks as the administrator types.
    /// </summary>
    public IReadOnlyList<string> Check(RuleMechanicDefinition rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var document = store.Current;
        var config = document.Config;
        var list = Replaced(config.RuleMechanics ?? [], rule);
        var errors = list.Count <= RuleMechanicLimits.MaxRules && StoredHoldUp(document)
            ? RuleMechanicRules.Errors(rule, config)
            : RuleMechanicRules.Errors(list, config);
        return RuleMechanicWords.Problems(errors, rule.Id);
    }

    /// <summary>The document whose stored rules were last looked at, and whether they held up.</summary>
    private volatile Tuple<GameplayDocument, bool>? _storedHoldUp;

    /// <summary>Whether the rules of <paramref name="document"/> hold up as they are, worked out once per document.</summary>
    private bool StoredHoldUp(GameplayDocument document)
    {
        if (_storedHoldUp is { } known && ReferenceEquals(known.Item1, document)) return known.Item2;
        var rules = document.Config.RuleMechanics ?? [];
        var holdUp = rules.All(rule => rule is not null) && RuleMechanicRules.Errors(rules, document.Config).Count == 0;
        _storedHoldUp = Tuple.Create(document, holdUp);
        return holdUp;
    }

    /// <summary>
    /// The value of one expression of a <paramref name="trigger"/> rule at <paramref name="inputs"/> (the editor's calculator), with the settings in force: the
    /// same names and parsing as a saved rule, an input not given at its example, every input kept in its range as at run time. Problems (<c>path: message</c>)
    /// instead of a value for an unknown trigger, an input of the wrong kind or not of the trigger, an expression that does not parse or gives no number.
    /// Nothing is saved.
    /// </summary>
    public (double? Value, IReadOnlyList<string> Problems) Evaluate(string? trigger, string? expression, IEnumerable<KeyValuePair<string, JsonElement>>? inputs)
    {
        // Refused for the size before anything is read or worked out (a read key may call this).
        var given = inputs?.Take(RuleMechanicLimits.MaxEvaluateInputs + 1).ToList() ?? [];
        if (RuleMechanicRules.InputsSizeError(given.Count, given.Select(input => input.Key)) is { } tooMany) return (null, RuleMechanicWords.Problems([tooMany], null));
        if (expression is { Length: > Domain.Game.Settings.Formulas.Formula.MaxLength })
            return (null, [$"expression: It is longer than {Domain.Game.Settings.Formulas.Formula.MaxLength} characters."]);
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(trigger) || int.TryParse(trigger, out _) || !Enum.TryParse<RuleTrigger>(trigger.Trim(), ignoreCase: true, out var known) || !Enum.IsDefined(known))
        {
            problems.Add($"trigger: The trigger must be one of {string.Join(", ", Enum.GetNames<RuleTrigger>())}.");
            known = default;
        }
        var numbers = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (name, value) in given)
        {
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)) numbers[name] = number;
            else problems.Add($"inputs.{name}: It is a number.");
        }
        if (problems.Count > 0) return (null, problems);
        var result = RuleMechanicRules.Evaluate(known, expression, numbers, store.Current.Config);
        return (result.Value, RuleMechanicWords.Problems(result.Errors, null));
    }

    /// <summary>
    /// Creates the rule (version 1), or replaces the one with its id when <paramref name="rule"/> carries that one's version (then one more). The same rule
    /// again changes nothing. <paramref name="tool"/> names the change in the change log; <paramref name="expectedRevision"/>, when given, is the revision
    /// the change was worked out on (an MCP confirm): another one refuses it.
    /// </summary>
    public RuleMechanicResult Save(RuleMechanicDefinition rule, GameSettingsActor actor, string? tool = null, string? expectedRevision = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Mutate(tool ?? SaveTool, actor, expectedRevision, config =>
        {
            var current = config.RuleMechanics ?? [];
            var existing = Find(current, rule.Id);
            if (existing is not null && existing.Version != rule.Version)
                return Step.Stopped(new RuleMechanicResult(RuleMechanicOutcome.Stale, existing, [StaleProblem(existing, rule.Version)]));
            var next = rule with { Id = existing?.Id ?? rule.Id, Version = existing is null ? RuleMechanicDefinition.CurrentVersion : existing.Version + 1 };
            if (existing is not null && Same(existing, next with { Version = existing.Version }))
                return Step.Stopped(new RuleMechanicResult(RuleMechanicOutcome.Done, existing, Lines: []));
            var list = Replaced(current, next);
            var problems = RuleMechanicWords.Problems(RuleMechanicRules.Errors(list, config), next.Id);
            if (problems.Count > 0) return Step.Stopped(new RuleMechanicResult(RuleMechanicOutcome.Invalid, Problems: problems));
            return new Step(list, null, existing is null ? RuleMechanicWords.DescribeNew(next) : RuleMechanicWords.Differences(existing, next), next.Id);
        });
    }

    /// <summary>Sets Off, Trial or Live (any administrator, Live included). The version goes up, so an editor holding the old one is told.</summary>
    public RuleMechanicResult SetStatus(string id, RuleMechanicStatus status, GameSettingsActor actor, string? tool = null, string? expectedRevision = null)
        => Mutate(tool ?? StatusTool, actor, expectedRevision, config =>
        {
            var current = config.RuleMechanics ?? [];
            if (Find(current, id) is not { } existing) return Step.Stopped(new RuleMechanicResult(RuleMechanicOutcome.NotFound));
            if (!Enum.IsDefined(status))
                return Step.Stopped(new RuleMechanicResult(RuleMechanicOutcome.Invalid, Problems: ["status: The status must be Off, Trial or Live."]));
            if (existing.Status == status) return Step.Stopped(new RuleMechanicResult(RuleMechanicOutcome.Done, existing, Lines: []));
            var next = existing with { Status = status, Version = existing.Version + 1 };
            return new Step(Replaced(current, next), null, RuleMechanicWords.StatusChange(existing, status), next.Id);
        });

    /// <summary>Removes the rule; a game server stops it with the revision that no longer has it.</summary>
    public RuleMechanicResult Delete(string id, GameSettingsActor actor, string? tool = null, string? expectedRevision = null)
        => Mutate(tool ?? DeleteTool, actor, expectedRevision, config =>
        {
            var current = config.RuleMechanics ?? [];
            if (Find(current, id) is not { } existing) return Step.Stopped(new RuleMechanicResult(RuleMechanicOutcome.NotFound));
            return new Step(current.Where(other => !SameId(other.Id, existing.Id)).ToList(), null, RuleMechanicWords.Deletion(existing), null);
        });

    /// <summary>What a stale save is told.</summary>
    public static string StaleProblem(RuleMechanicDefinition stored, int sent)
        => $"version: The rule was changed since it was read: it is at version {stored.Version}, not {sent}. Read it again and make the change on that.";

    private RuleMechanicResult Mutate(string tool, GameSettingsActor actor, string? expectedRevision, Func<GameplayConfig, Step> step)
    {
        ArgumentNullException.ThrowIfNull(actor);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var revision = string.IsNullOrWhiteSpace(expectedRevision) ? store.Current.Revision : expectedRevision;
            Step? made = null;
            GameplayDocument? saved;
            try
            {
                saved = store.UpdateIf(revision, config =>
                {
                    made = step(config);
                    return made.Next is null ? null : config with { RuleMechanics = made.Next };
                });
            }
            catch (ArgumentException exception)
            {
                // The config as a whole did not hold up (GameplayConfig.EnsureValid).
                var problems = exception is RuleMechanicInvalidException invalid ? RuleMechanicWords.Problems(invalid.Errors, null) : [McpGameplayWrites.Refusal(exception)];
                return new RuleMechanicResult(RuleMechanicOutcome.Invalid, Problems: problems);
            }
            if (saved is null)
            {
                if (!string.IsNullOrWhiteSpace(expectedRevision)) return new RuleMechanicResult(RuleMechanicOutcome.RevisionChanged, Revision: store.Current.Revision);
                continue;
            }
            if (made?.Next is null) return (made?.Stop ?? new RuleMechanicResult(RuleMechanicOutcome.Done, Lines: [])) with { Revision = saved.Revision };
            history?.RecordSettings(actor.Channel, actor.Label, tool, made.Lines, applied: true, null, revision, saved.Revision);
            logger?.LogInformation("Rule mechanics changed through {Channel} by {Actor} with {Tool}: {Summary}; revision {OldRevision} to {NewRevision}",
                actor.Channel, actor.Label, tool, string.Join("; ", made.Lines), revision, saved.Revision);
            var rule = made.Id is null ? null : Find(saved.Config.RuleMechanics ?? [], made.Id);
            return new RuleMechanicResult(RuleMechanicOutcome.Done, rule, Lines: made.Lines, Revision: saved.Revision);
        }
        return new RuleMechanicResult(RuleMechanicOutcome.RevisionChanged, Revision: store.Current.Revision);
    }

    /// <summary><paramref name="rules"/> with <paramref name="rule"/> in the place of the one with its id, or added at the end.</summary>
    private static List<RuleMechanicDefinition> Replaced(IReadOnlyList<RuleMechanicDefinition> rules, RuleMechanicDefinition rule)
    {
        var next = rules.ToList();
        var index = next.FindIndex(other => other is not null && SameId(other.Id, rule.Id));
        if (index >= 0) next[index] = rule;
        else next.Add(rule);
        return next;
    }

    private static bool Same(RuleMechanicDefinition left, RuleMechanicDefinition right)
        => JsonSerializer.Serialize(left, GameplayConfig.Json) == JsonSerializer.Serialize(right, GameplayConfig.Json);

    private static RuleMechanicDefinition? Find(IEnumerable<RuleMechanicDefinition> rules, string? id)
        => rules.FirstOrDefault(other => other is not null && SameId(other.Id, id ?? ""));

    private static bool SameId(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
