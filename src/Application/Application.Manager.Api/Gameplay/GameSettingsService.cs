using System.Globalization;
using Domain.Game.Rules;
using Domain.Game.Settings;
using McpChangeLog = Application.Manager.Api.Mcp.McpChangeLog;
using McpGameplayWrites = Application.Manager.Api.Mcp.McpGameplayWrites;

namespace Application.Manager.Api.Gameplay;

/// <summary>Who changes settings: the channel (<see cref="GameSettingsChannels"/>) and a label that is never a key nor an account id.</summary>
public sealed record GameSettingsActor(string Channel, string Label);

/// <summary>The channels a change of the game settings comes through, as the change log names them.</summary>
public static class GameSettingsChannels
{
    /// <summary>The admin page (the Rules tab), or a script with the site admin key.</summary>
    public const string Admin = "admin";

    /// <summary>The MCP server, with an MCP admin key.</summary>
    public const string Mcp = "mcp";
}

/// <summary>The schema as one caller may see it: the categories that hold a setting it sees, and those settings.</summary>
public sealed record GameSettingsSchemaView(IReadOnlyList<string> Categories, IReadOnlyList<SettingDescriptor> Settings);

/// <summary>The values in force as one caller may see them, the defaults, and the revision of the config they are in.</summary>
public sealed record GameSettingsState(string Revision, IReadOnlyDictionary<string, object> Values, IReadOnlyDictionary<string, object> Defaults);

/// <summary>A value that a change would make different: the key, what it is and what it would be.</summary>
public sealed record GameSettingsDifference(string Key, object Old, object New);

/// <summary>
/// What a change would do, worked out without saving: the errors (nothing can be saved while there are any) and what would differ; <see cref="RuleLines"/>
/// what a change that also replaces the rule mechanics would do to them (<see cref="RuleMechanicReplacement"/>), empty otherwise.
/// </summary>
public sealed record GameSettingsPreview(string Revision, IReadOnlyList<SettingError> Errors, IReadOnlyList<GameSettingsDifference> Differences)
{
    public IReadOnlyList<string> RuleLines { get; init; } = [];
}

/// <summary>Which settings a reset puts back to their defaults: these keys, every setting of a category, or all of them. Exactly one is given.</summary>
public sealed record GameSettingsReset(IReadOnlyList<string>? Keys = null, string? Category = null, bool All = false);

public enum GameSettingsStatus
{
    /// <summary>Saved (or nothing to save): <see cref="GameSettingsOutcome.State"/> is what is in force now.</summary>
    Saved,

    /// <summary>Refused: <see cref="GameSettingsOutcome.Errors"/> says why, one per key. Nothing was saved.</summary>
    Invalid,

    /// <summary>The config is no longer at the revision the change was made on. Nothing was saved; <see cref="GameSettingsOutcome.Revision"/> is the one in force.</summary>
    RevisionChanged,
}

/// <summary>How a change or a reset ended; <see cref="RuleLines"/> what a change that also replaced the rule mechanics did to them.</summary>
public sealed record GameSettingsOutcome(GameSettingsStatus Status, GameSettingsState? State, IReadOnlyList<SettingError> Errors, string Revision, IReadOnlyList<GameSettingsDifference> Differences)
{
    public IReadOnlyList<string> RuleLines { get; init; } = [];

    public static GameSettingsOutcome Invalid(IReadOnlyList<SettingError> errors, string revision) => new(GameSettingsStatus.Invalid, null, errors, revision, []);
}

/// <summary>
/// The one way the game settings of the gameplay config are read and changed (docs/GAME_SETTINGS.md), by the admin page and the MCP server alike: the
/// schema and values by key, all-or-nothing changes checked by <see cref="GameSettings.Apply"/>, resets to the defaults, a stale revision refused, every saved
/// change written to the change log. Settings marked owner only are left out for anyone else, and refused to them as unknown.
/// </summary>
public interface IGameSettingsService
{
    GameSettingsSchemaView Schema(bool isOwner);

    GameSettingsState Current(bool isOwner);

    /// <summary>What is wrong with <paramref name="changes"/>, one error per key; empty when they would be saved. Saves nothing.</summary>
    IReadOnlyList<SettingError> Check(IReadOnlyCollection<SettingChange> changes, bool isOwner);

    /// <summary>
    /// The errors of <paramref name="changes"/> and, when there are none, what they would change. With <paramref name="ruleMechanics"/>, also what replacing
    /// the rule mechanics with that list would do (<see cref="ReplaceAll"/>). Saves nothing.
    /// </summary>
    GameSettingsPreview Preview(IReadOnlyCollection<SettingChange> changes, bool isOwner, IReadOnlyList<RuleMechanicDefinition>? ruleMechanics = null);

    /// <summary>A few points of every formula among <paramref name="changes"/> that parses (<see cref="GameSettings.Samples"/>); keys the caller may not see are skipped. Saves nothing.</summary>
    IReadOnlyList<FormulaSamples> Samples(IReadOnlyCollection<SettingChange> changes, bool isOwner);

    /// <summary>Works out a formula against the config in force (<see cref="GameSettings.Evaluate"/>); a key the caller may not see is an unknown setting. Saves nothing.</summary>
    FormulaEvaluation Evaluate(FormulaEvaluationRequest request, bool isOwner);

    /// <summary>
    /// Saves <paramref name="changes"/>, all or nothing, provided the config is still at <paramref name="expectedRevision"/>. <paramref name="tool"/> names
    /// the change in the change log (a generated MCP tool, <c>change_rules_shots</c>); left out, <see cref="GameSettingsService.ChangeTool"/>.
    /// </summary>
    GameSettingsOutcome Change(IReadOnlyCollection<SettingChange> changes, string? expectedRevision, GameSettingsActor actor, bool isOwner, string? tool = null);

    /// <summary>
    /// Saves <paramref name="changes"/> and replaces the rule mechanics with <paramref name="ruleMechanics"/> as one change, all or nothing, provided the config
    /// is still at <paramref name="expectedRevision"/> (a game style, docs/GAME_STYLES.md). A rule that stays as it is keeps its version, a rule replaced gets
    /// the next one, a new rule 1 (<see cref="RuleMechanicReplacement"/>); the whole config is checked as any save. <paramref name="title"/>, when given, is the
    /// first line of the change log's entry.
    /// </summary>
    GameSettingsOutcome ReplaceAll(IReadOnlyCollection<SettingChange> changes, IReadOnlyList<RuleMechanicDefinition> ruleMechanics, string? expectedRevision,
        GameSettingsActor actor, bool isOwner, string tool, string? title = null);

    /// <summary>The changes that put back what <paramref name="reset"/> names, or why it names nothing a caller may reset.</summary>
    (IReadOnlyList<SettingChange> Changes, IReadOnlyList<SettingError> Errors) ResetChanges(GameSettingsReset reset, bool isOwner);

    /// <summary>Puts back to their defaults the settings <paramref name="reset"/> names, as <see cref="Change"/> saves.</summary>
    GameSettingsOutcome Reset(GameSettingsReset reset, string? expectedRevision, GameSettingsActor actor, bool isOwner);
}

/// <param name="schema">The settings described; <see cref="GameSettings.Schema"/> unless a test marks some owner only.</param>
public sealed class GameSettingsService(IGameplayConfigStore store, McpChangeLog? history = null, ILogger<GameSettingsService>? logger = null,
    IReadOnlyList<SettingDescriptor>? schema = null) : IGameSettingsService
{
    public const string ChangeTool = "change_game_settings";
    public const string ResetTool = "reset_game_settings";

    /// <summary>What a change to a key the caller may not see is told: the same words as a key that does not exist.</summary>
    public const string UnknownSetting = "Unknown setting.";

    /// <summary>The key a refusal about the rule mechanics of a change that replaces them is said on.</summary>
    public const string RuleMechanicsKey = "ruleMechanics";

    private readonly IReadOnlyList<SettingDescriptor> _schema = schema ?? GameSettings.Schema;

    /// <summary>What a change makes of a config: the config, the errors, the settings that differ and what it does to the rule mechanics.</summary>
    private sealed record Worked(GameplayConfig Changed, IReadOnlyList<SettingError> Errors, IReadOnlyList<GameSettingsDifference> Differences, IReadOnlyList<string> RuleLines)
    {
        public bool Changes => Differences.Count > 0 || RuleLines.Count > 0;
    }

    public GameSettingsSchemaView Schema(bool isOwner)
    {
        var settings = Visible(isOwner).ToList();
        var used = settings.Select(setting => setting.Category).ToHashSet(StringComparer.Ordinal);
        return new GameSettingsSchemaView(SettingCategories.All.Where(used.Contains).ToList(), settings);
    }

    public GameSettingsState Current(bool isOwner) => StateOf(store.Current, isOwner);

    public IReadOnlyList<SettingError> Check(IReadOnlyCollection<SettingChange> changes, bool isOwner) => Preview(changes, isOwner).Errors;

    public GameSettingsPreview Preview(IReadOnlyCollection<SettingChange> changes, bool isOwner, IReadOnlyList<RuleMechanicDefinition>? ruleMechanics = null)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var current = store.Current;
        var worked = Work(current.Config, changes, isOwner, ruleMechanics);
        return new GameSettingsPreview(current.Revision, worked.Errors, worked.Differences) { RuleLines = worked.RuleLines };
    }

    public IReadOnlyList<FormulaSamples> Samples(IReadOnlyCollection<SettingChange> changes, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var hidden = Hidden(isOwner);
        return GameSettings.Samples(store.Current.Config, changes.Where(change => !hidden.Contains(change.Key ?? "")).ToList());
    }

    public FormulaEvaluation Evaluate(FormulaEvaluationRequest request, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = request.Key ?? "";
        return Hidden(isOwner).Contains(key)
            ? new FormulaEvaluation([new SettingError(key, UnknownSetting)], [])
            : GameSettings.Evaluate(store.Current.Config, request);
    }

    public GameSettingsOutcome Change(IReadOnlyCollection<SettingChange> changes, string? expectedRevision, GameSettingsActor actor, bool isOwner, string? tool = null)
        => Save(string.IsNullOrWhiteSpace(tool) ? ChangeTool : tool, changes, null, expectedRevision, actor, isOwner, null);

    public GameSettingsOutcome ReplaceAll(IReadOnlyCollection<SettingChange> changes, IReadOnlyList<RuleMechanicDefinition> ruleMechanics, string? expectedRevision,
        GameSettingsActor actor, bool isOwner, string tool, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(ruleMechanics);
        ArgumentException.ThrowIfNullOrWhiteSpace(tool);
        return Save(tool, changes, ruleMechanics, expectedRevision, actor, isOwner, title);
    }

    public (IReadOnlyList<SettingChange> Changes, IReadOnlyList<SettingError> Errors) ResetChanges(GameSettingsReset reset, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(reset);
        var asked = (reset.Keys is { Count: > 0 } ? 1 : 0) + (string.IsNullOrWhiteSpace(reset.Category) ? 0 : 1) + (reset.All ? 1 : 0);
        if (asked != 1) return ([], [new SettingError("", "Say what to reset: keys, a category or all, one of them.")]);
        var visible = Visible(isOwner).ToList();
        if (reset.All) return (visible.Select(ToDefault).ToList(), []);
        if (reset.Category is { } category && !string.IsNullOrWhiteSpace(category))
        {
            var inCategory = visible.Where(setting => string.Equals(setting.Category, category.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            return inCategory.Count > 0
                ? (inCategory.Select(ToDefault).ToList(), [])
                : ([], [new SettingError(category, $"Unknown category. They are: {string.Join(", ", Schema(isOwner).Categories)}.")]);
        }
        var byKey = visible.ToDictionary(setting => setting.Key, StringComparer.OrdinalIgnoreCase);
        var errors = reset.Keys!.Where(key => !byKey.ContainsKey(key ?? "")).Select(key => new SettingError(key ?? "", UnknownSetting)).ToList();
        return errors.Count > 0
            ? ([], errors)
            : (reset.Keys!.Distinct(StringComparer.OrdinalIgnoreCase).Select(key => ToDefault(byKey[key])).ToList(), []);
    }

    public GameSettingsOutcome Reset(GameSettingsReset reset, string? expectedRevision, GameSettingsActor actor, bool isOwner)
    {
        var (changes, errors) = ResetChanges(reset, isOwner);
        return errors.Count > 0 ? GameSettingsOutcome.Invalid(errors, store.Current.Revision) : Save(ResetTool, changes, null, expectedRevision, actor, isOwner, null);
    }

    private GameSettingsOutcome Save(string tool, IReadOnlyCollection<SettingChange> changes, IReadOnlyList<RuleMechanicDefinition>? ruleMechanics,
        string? expectedRevision, GameSettingsActor actor, bool isOwner, string? title)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(actor);
        if (string.IsNullOrWhiteSpace(expectedRevision))
            return GameSettingsOutcome.Invalid([new SettingError("expectedRevision", "Send the revision the changes were made on.")], store.Current.Revision);
        if (changes.Count == 0 && ruleMechanics is null) return GameSettingsOutcome.Invalid([new SettingError("", "No changes were given.")], store.Current.Revision);
        Worked? worked = null;
        GameplayDocument? saved;
        try
        {
            saved = store.UpdateIf(expectedRevision, config =>
            {
                worked = Work(config, changes, isOwner, ruleMechanics);
                return worked.Errors.Count > 0 || !worked.Changes ? null : worked.Changed;
            });
        }
        catch (ArgumentException exception)
        {
            // The changed config as a whole did not hold up (GameplayConfig.EnsureValid): said on every key changed.
            var message = McpGameplayWrites.Refusal(exception);
            var keys = changes.Select(change => change.Key ?? "").ToList();
            if (ruleMechanics is not null) keys.Add(RuleMechanicsKey);
            return GameSettingsOutcome.Invalid(keys.Distinct(StringComparer.Ordinal).Select(key => new SettingError(key, message)).ToList(), store.Current.Revision);
        }
        if (saved is null)
        {
            var revision = store.Current.Revision;
            return new GameSettingsOutcome(GameSettingsStatus.RevisionChanged, null, [], revision, []);
        }
        if (worked is null) return new GameSettingsOutcome(GameSettingsStatus.Saved, StateOf(saved, isOwner), [], saved.Revision, []);
        if (worked.Errors.Count > 0) return GameSettingsOutcome.Invalid(worked.Errors, saved.Revision);
        if (worked.Changes)
        {
            var lines = worked.Differences.Select(Line).Concat(worked.RuleLines).ToList();
            if (!string.IsNullOrWhiteSpace(title)) lines.Insert(0, title);
            history?.RecordSettings(actor.Channel, actor.Label, tool, lines, applied: true, null, expectedRevision, saved.Revision);
            logger?.LogInformation("Game settings changed through {Channel} by {Actor} with {Tool}: {Summary}; revision {OldRevision} to {NewRevision}",
                actor.Channel, actor.Label, tool, string.Join("; ", lines), expectedRevision, saved.Revision);
        }
        return new GameSettingsOutcome(GameSettingsStatus.Saved, StateOf(saved, isOwner), [], saved.Revision, worked.Differences) { RuleLines = worked.RuleLines };
    }

    /// <summary>
    /// The config <paramref name="changes"/> make of <paramref name="config"/>, the errors (keys the caller may not see refused as unknown, the rest by
    /// <see cref="GameSettings.Apply"/>) and the values that would differ; with <paramref name="ruleMechanics"/>, the rule mechanics replaced by that list.
    /// </summary>
    private Worked Work(GameplayConfig config, IReadOnlyCollection<SettingChange> changes, bool isOwner, IReadOnlyList<RuleMechanicDefinition>? ruleMechanics)
    {
        var hidden = Hidden(isOwner);
        var refused = changes.Where(change => hidden.Contains(change.Key ?? "")).Select(change => new SettingError(change.Key ?? "", UnknownSetting)).ToList();
        var allowed = changes.Where(change => !hidden.Contains(change.Key ?? "")).ToList();
        var errors = refused.Concat(GameSettings.Check(config, allowed)).ToList();
        if (errors.Count > 0) return new Worked(config, errors, [], []);
        var changed = allowed.Count > 0 ? GameSettings.Apply(config, allowed) : config;
        var before = GameSettings.Read(config);
        var after = GameSettings.Read(changed);
        var differences = _schema.Where(setting => before.ContainsKey(setting.Key) && !Equals(before[setting.Key], after[setting.Key]))
            .Select(setting => new GameSettingsDifference(setting.Key, before[setting.Key], after[setting.Key]))
            .ToList();
        IReadOnlyList<string> ruleLines = [];
        if (ruleMechanics is not null && RuleMechanicReplacement.Of(config.RuleMechanics ?? [], ruleMechanics) is { Changes: true } replacement)
        {
            changed = changed with { RuleMechanics = replacement.Next };
            ruleLines = replacement.Lines;
        }
        if (differences.Count == 0 && ruleLines.Count == 0) return new Worked(changed, [], differences, ruleLines);
        var keys = differences.Select(difference => difference.Key).ToList();
        if (ruleLines.Count > 0) keys.Add(RuleMechanicsKey);
        var whole = WholeConfigErrors(changed, keys);
        return whole.Count > 0 ? new Worked(config, whole, [], []) : new Worked(changed, [], differences, ruleLines);
    }

    /// <summary>
    /// What the whole config refuses once the changes are made (<see cref="GameplayConfig.EnsureValid"/>, as the save does): a rule mechanic that reads a
    /// changed setting and now leaves its range, a perk or an event a changed bound no longer holds. Said on every key that changed, naming the rule and its
    /// field (<c>With this change, Rule 'cost-gift', effects[0].amount: ...</c>), so the check, the preview and the MCP plan tell what the save would refuse.
    /// </summary>
    private static IReadOnlyList<SettingError> WholeConfigErrors(GameplayConfig changed, IReadOnlyList<string> keys)
    {
        string message;
        try
        {
            GameplayConfigStore.Prepare(changed);
            return [];
        }
        catch (RuleMechanicInvalidException invalid)
        {
            message = "With this change, " + string.Join(" ", invalid.Errors.Select(error => error.Describe()));
        }
        catch (ArgumentException exception)
        {
            message = McpGameplayWrites.Refusal(exception);
        }
        return keys.Select(key => new SettingError(key, message)).ToList();
    }

    /// <summary>The keys the caller may not see, any case.</summary>
    private HashSet<string> Hidden(bool isOwner)
        => _schema.Where(setting => setting.OwnerOnly && !isOwner).Select(setting => setting.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private IEnumerable<SettingDescriptor> Visible(bool isOwner) => _schema.Where(setting => isOwner || !setting.OwnerOnly);

    private GameSettingsState StateOf(GameplayDocument document, bool isOwner)
    {
        var values = GameSettings.Read(document.Config);
        var visible = Visible(isOwner).Where(setting => values.ContainsKey(setting.Key)).ToList();
        return new GameSettingsState(document.Revision,
            visible.ToDictionary(setting => setting.Key, setting => values[setting.Key]),
            visible.ToDictionary(setting => setting.Key, setting => setting.Default));
    }

    private static SettingChange ToDefault(SettingDescriptor setting) => new(setting.Key, setting.Default);

    /// <summary>A value as the schema writes it: numbers in invariant culture, switches as true or false.</summary>
    public static string Text(object value) => value switch
    {
        bool flag => flag ? "true" : "false",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    /// <summary>One line of the change log and of a confirmation summary.</summary>
    public static string Line(GameSettingsDifference difference) => $"{difference.Key}: from {Text(difference.Old)} to {Text(difference.New)}.";
}
