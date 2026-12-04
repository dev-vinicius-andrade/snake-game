using System.Text.Json;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Application.Manager.Api.Gameplay;

/// <summary>A style as a list shows it to one reader: id, names, descriptions, whether it can be applied and why not (owner-only keys never named to anyone else).</summary>
public sealed record GameStyleSummary(string Id, GameStyleText Name, GameStyleText Description, bool Valid, IReadOnlyList<SettingError> Errors, string? Sha);

/// <summary>The styles as one reader sees them, when they were read, whether that read is stale (GitHub did not answer since), a note, and where they come from.</summary>
public sealed record GameStylesList(IReadOnlyList<GameStyleSummary> Styles, DateTimeOffset? FetchedAt, bool Stale, string? Note, string Source);

/// <summary>
/// What applying a style would change against the config in force (at <see cref="Revision"/>): how many settings and which (old to new), the rule mechanics
/// added, removed and changed (by id), and why it would be refused. <see cref="OwnerOnlyKept"/>: the reader is not the owner, so the owner-only settings stay.
/// </summary>
public sealed record GameStyleDiff(string Revision, int SettingsChanged, IReadOnlyList<GameSettingsDifference> Settings, IReadOnlyList<string> RulesAdded,
    IReadOnlyList<string> RulesRemoved, IReadOnlyList<string> RulesChanged, IReadOnlyList<SettingError> Errors, bool OwnerOnlyKept);

/// <summary>One style as one reader sees it: the summary, its settings (owner-only ones for the owner alone) and rules when it is valid, and the diff.</summary>
public sealed record GameStyleView(GameStyleSummary Summary, IReadOnlyDictionary<string, JsonElement>? Settings, IReadOnlyList<RuleMechanicDefinition>? RuleMechanics,
    GameStyleDiff? Diff, bool Stale, DateTimeOffset? FetchedAt);

public enum GameStyleApplyStatus
{
    /// <summary>The plan was made: see <see cref="GameStyleApplied.Outcome"/> (null when the plan has errors, nothing saved).</summary>
    Planned,

    /// <summary>No style of that id.</summary>
    NotFound,

    /// <summary>The style's file changed since the sha the caller showed (<see cref="GameStyleApplied.Sha"/> is the one now). Nothing saved.</summary>
    StyleChanged,
}

/// <summary>How applying a style ended.</summary>
public sealed record GameStyleApplied(GameStyleApplyStatus Status, GameSettingsPlan? Plan = null, GameSettingsOutcome? Outcome = null, string? Sha = null);

/// <summary>
/// The game styles (docs/GAME_STYLES.md): named configurations of the whole game kept as files in the repository and read live from GitHub
/// (<see cref="IGameStylesSource"/>), listed, compared with the config in force, applied, and the config in force written as one. A style describes the whole
/// game: applied, every setting it gives takes its value, every other one goes back to its default, and its rule mechanics replace the ones in force (none
/// when it has none), as one change through <see cref="IGameSettingsService.ReplaceAll"/> (all or nothing, checked as any save, on a revision, logged as
/// <see cref="ApplyTool"/>). Settings only the owner sees are never shown to anyone else nor changed by them: a non-owner's apply leaves them as they are,
/// as a preset does; the owner's apply sets them too (to the style's value or the default).
/// </summary>
public sealed class GameStyles(IGameStylesSource source, IGameSettingsService settings, IGameplayConfigStore store)
{
    public const string ApplyTool = "apply_game_style";

    public const string DefaultsNote = "Every setting the style does not give goes back to its default, and its rule mechanics replace the ones in force.";

    public const string OwnerOnlyNote = "Settings only the owner sees are left as they are.";

    /// <summary>What anyone but the owner reads instead of an error about a setting only the owner sees.</summary>
    public const string HiddenError = "A setting only the owner sees is not right in this style.";

    /// <summary>The source the styles come from, for the docs and the answers.</summary>
    public IGameStylesSource Source => source;

    public async Task<GameStylesList> ListAsync(bool isOwner, CancellationToken cancellationToken) => ListOf(await source.GetAsync(cancellationToken), isOwner);

    /// <summary>Reads the folder again now (the cache dropped).</summary>
    public async Task<GameStylesList> RefreshAsync(bool isOwner, CancellationToken cancellationToken) => ListOf(await source.RefreshAsync(cancellationToken), isOwner);

    /// <summary>The style of that id with what it would change; null when there is none.</summary>
    public async Task<GameStyleView?> GetAsync(string? id, bool isOwner, CancellationToken cancellationToken)
    {
        var snapshot = await source.GetAsync(cancellationToken);
        return snapshot.Find(id) is { } entry ? View(snapshot, entry, isOwner) : null;
    }

    /// <summary>The style of that id as a plan, or why there is none (for the MCP tool, which plans at its first call).</summary>
    public async Task<(GameStyleEntry? Entry, GameSettingsPlan Plan)> PlanAsync(string? id, bool isOwner, CancellationToken cancellationToken)
    {
        var snapshot = await source.GetAsync(cancellationToken);
        return snapshot.Find(id) is { } entry
            ? (entry, PlanOf(entry, isOwner))
            : (null, GameSettingsPlan.Refused("id", $"There is no style '{Shorten(id ?? "")}'.{(snapshot.Stale ? " " + snapshot.Note : "")}"));
    }

    /// <summary>
    /// Applies the style of that id as one change on <paramref name="expectedRevision"/>. With <paramref name="sha"/> (what the caller was shown), a style whose
    /// file changed since is refused (<see cref="GameStyleApplyStatus.StyleChanged"/>).
    /// </summary>
    public async Task<GameStyleApplied> ApplyAsync(string? id, string? expectedRevision, string? sha, GameSettingsActor actor, bool isOwner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var snapshot = await source.GetAsync(cancellationToken);
        if (snapshot.Find(id) is not { } entry) return new GameStyleApplied(GameStyleApplyStatus.NotFound);
        if (!string.IsNullOrWhiteSpace(sha) && !string.Equals(sha, entry.Sha, StringComparison.Ordinal))
            return new GameStyleApplied(GameStyleApplyStatus.StyleChanged, Sha: entry.Sha);
        var plan = PlanOf(entry, isOwner);
        return new GameStyleApplied(GameStyleApplyStatus.Planned, plan, plan.Errors.Count > 0 ? null : Apply(plan, expectedRevision, actor, isOwner), entry.Sha);
    }

    /// <summary>Saves a plan made by <see cref="PlanOf"/> as one change on <paramref name="expectedRevision"/>.</summary>
    public GameSettingsOutcome Apply(GameSettingsPlan plan, string? expectedRevision, GameSettingsActor actor, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return settings.ReplaceAll(plan.Changes, plan.RuleMechanics ?? [], expectedRevision, actor, isOwner, ApplyTool, plan.Title);
    }

    /// <summary>
    /// What applying <paramref name="entry"/> changes: every setting the caller sees, at the style's value or its default; the style's rule mechanics (an
    /// empty list when it has none). Errors (the file's, never naming an owner-only setting to anyone else) when the style does not hold up.
    /// </summary>
    public GameSettingsPlan PlanOf(GameStyleEntry entry, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.Valid || entry.Style is not { } style)
        {
            var errors = Hide(entry.Errors, isOwner);
            return new GameSettingsPlan([], [], errors.Count > 0 ? errors : [new SettingError("", "The style does not hold up.")]);
        }
        var changes = settings.Schema(isOwner).Settings
            .Select(setting => new SettingChange(setting.Key, style.Settings.TryGetValue(setting.Key, out var value) ? value : setting.Default))
            .ToList();
        return new GameSettingsPlan(changes, [], [])
        {
            RuleMechanics = style.RuleMechanics,
            Title = $"Game style '{style.Id}' applied.",
            Notes = isOwner ? [DefaultsNote] : [DefaultsNote, OwnerOnlyNote],
        };
    }

    /// <summary>What <paramref name="plan"/> would change in the config in force; saves nothing.</summary>
    public GameStyleDiff DiffOf(GameSettingsPlan plan, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var current = store.Current;
        if (plan.Errors.Count > 0) return new GameStyleDiff(current.Revision, 0, [], [], [], [], plan.Errors, !isOwner);
        var preview = settings.Preview(plan.Changes, isOwner, plan.RuleMechanics ?? []);
        var rules = RuleMechanicReplacement.Of(current.Config.RuleMechanics ?? [], plan.RuleMechanics ?? []);
        return new GameStyleDiff(preview.Revision, preview.Differences.Count, preview.Differences, rules.Added, rules.Removed, rules.Changed, Hide(preview.Errors, isOwner), !isOwner);
    }

    /// <summary>
    /// The config in force as a style file (<see cref="GameStyleFiles.Write"/>) of id <paramref name="id"/>: every setting the caller sees (owner-only ones
    /// for the owner alone) and the rule mechanics, to commit to the styles folder. A name left out is the id (the Portuguese one the English one).
    /// </summary>
    public (string? Text, IReadOnlyList<SettingError> Errors) Export(bool isOwner, string? id, string? nameEn, string? namePt, string? descriptionEn, string? descriptionPt)
    {
        var errors = new List<SettingError>();
        id = id?.Trim();
        if (GameStyleFiles.IdError(id) is { } idError) errors.Add(new SettingError("id", idError));
        var en = string.IsNullOrWhiteSpace(nameEn) ? id ?? "" : nameEn.Trim();
        var pt = string.IsNullOrWhiteSpace(namePt) ? en : namePt.Trim();
        var name = new GameStyleText(en, pt);
        var description = new GameStyleText(descriptionEn?.Trim() ?? "", descriptionPt?.Trim() ?? "");
        foreach (var (key, text, most) in new[]
                 {
                     ("nameEn", name.En, GameStyleFiles.MaxNameLength), ("namePt", name.Pt, GameStyleFiles.MaxNameLength),
                     ("descriptionEn", description.En, GameStyleFiles.MaxDescriptionLength), ("descriptionPt", description.Pt, GameStyleFiles.MaxDescriptionLength),
                 })
            if (GameStyleFiles.TextError(text, most) is { } wrong) errors.Add(new SettingError(key, wrong));
        if (errors.Count > 0) return (null, errors);
        var document = store.Current;
        var values = GameSettings.Read(document.Config);
        var visible = settings.Schema(isOwner).Settings.Where(setting => values.ContainsKey(setting.Key)).ToDictionary(setting => setting.Key, setting => values[setting.Key]);
        return (GameStyleFiles.Write(id!, name, description, visible, document.Config.RuleMechanics ?? []), []);
    }

    /// <summary>
    /// <paramref name="errors"/> as the reader may read them: for anyone but the owner, an error about a setting only the owner sees (by its key, or naming
    /// it or its group in its message) reads <see cref="HiddenError"/>.
    /// </summary>
    public IReadOnlyList<SettingError> Hide(IReadOnlyList<SettingError> errors, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (isOwner || errors.Count == 0) return errors;
        var visible = settings.Schema(false).Settings.Select(setting => setting.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hidden = settings.Schema(true).Settings.Select(setting => setting.Key).Where(key => !visible.Contains(key)).ToList();
        if (hidden.Count == 0) return errors;
        var visibleGroups = visible.Select(GroupOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hiddenGroups = hidden.Select(GroupOf).Where(group => !visibleGroups.Contains(group)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool Names(string text) => hidden.Any(key => text.Contains(key, StringComparison.OrdinalIgnoreCase))
                                   || hiddenGroups.Any(group => System.Text.RegularExpressions.Regex.IsMatch(text, $@"(?<![A-Za-z0-9]){System.Text.RegularExpressions.Regex.Escape(group)}\.",
                                       System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        return errors.Select(error => Names(error.Key) || Names(error.Message) ? new SettingError("", HiddenError) : error).Distinct().ToList();
    }

    private GameStylesList ListOf(GameStylesSnapshot snapshot, bool isOwner)
        => new(snapshot.Styles.Select(entry => Summary(entry, isOwner)).ToList(), snapshot.FetchedAt, snapshot.Stale, snapshot.Note, snapshot.Source);

    private GameStyleSummary Summary(GameStyleEntry entry, bool isOwner) => new(entry.Id, entry.Name, entry.Description, entry.Valid, Hide(entry.Errors, isOwner), entry.Sha);

    private GameStyleView View(GameStylesSnapshot snapshot, GameStyleEntry entry, bool isOwner)
    {
        var plan = PlanOf(entry, isOwner);
        var visible = settings.Schema(isOwner).Settings.Select(setting => setting.Key).ToHashSet(StringComparer.Ordinal);
        var style = entry.Style;
        return new GameStyleView(Summary(entry, isOwner),
            style?.Settings.Where(pair => visible.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value),
            style?.RuleMechanics, DiffOf(plan, isOwner), snapshot.Stale, snapshot.FetchedAt);
    }

    private static string GroupOf(string key) => key[..Math.Max(0, key.IndexOf('.'))];

    private static string Shorten(string text) => text.Length <= 64 ? text : text[..64] + "…";
}
