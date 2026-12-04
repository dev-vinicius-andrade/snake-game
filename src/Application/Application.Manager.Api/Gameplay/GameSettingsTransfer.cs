using System.Text.Json;
using Domain.Game.Settings;
using McpChangeLog = Application.Manager.Api.Mcp.McpChangeLog;

namespace Application.Manager.Api.Gameplay;

/// <summary>The game settings as a file: a format name and version, the revision they were read at, when, and every value the reader may see by key.</summary>
public sealed record GameSettingsExport(string Format, int Version, string Revision, DateTimeOffset ExportedAt, IReadOnlyDictionary<string, object> Values);

/// <summary>A preset as a list shows it: <see cref="Settings"/> counts only the values the reader may see.</summary>
public sealed record GameplayPresetSummary(string Name, string CreatedBy, DateTimeOffset CreatedAt, int Settings);

/// <summary>
/// What a preset or a file would change: <see cref="Changes"/> the values to save (keys as the schema spells them); <see cref="Skipped"/> the keys that are not
/// a setting the caller may change, reported and left out; <see cref="Errors"/> why nothing can be saved at all (nothing is saved while there are any).
/// </summary>
public sealed record GameSettingsPlan(IReadOnlyList<SettingChange> Changes, IReadOnlyList<SettingError> Skipped, IReadOnlyList<SettingError> Errors)
{
    /// <summary>
    /// The rule mechanics that replace the ones in force in the same change (a game style, <see cref="IGameSettingsService.ReplaceAll"/>); null, the usual,
    /// leaves them as they are.
    /// </summary>
    public IReadOnlyList<Domain.Game.Rules.RuleMechanicDefinition>? RuleMechanics { get; init; }

    /// <summary>The first line of the change log's entry (<c>Game style 'classic' applied.</c>); none when null.</summary>
    public string? Title { get; init; }

    /// <summary>What a summary says before the changes, in plain words (a style: that settings it leaves out go back to their defaults).</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    public static GameSettingsPlan Refused(string key, string message) => new([], [], [new SettingError(key, message)]);
}

/// <summary>How saving a preset ended; <see cref="Preset"/> is set when it was saved.</summary>
public sealed record GameplayPresetSaved(PresetSaveStatus Status, string? Error, GameplayPresetSummary? Preset);

/// <summary>
/// Presets, export and import of the game settings (docs/GAME_SETTINGS.md), for the admin page and the MCP server alike. A change they make goes through
/// <see cref="IGameSettingsService.Change"/>: all or nothing, validated as any change, against a revision, written to the change log under its own tool name.
/// Settings marked owner only are never in what a non-owner reads (a preset's values, an export), and a non-owner's import or preset apply leaves them as
/// they are; a preset a non-owner saves holds only what it sees, and a preset that holds owner-only values is replaced or deleted by the owner only.
/// </summary>
public sealed class GameSettingsTransfer(IGameSettingsService settings, IGameplayPresetStore presets, TimeProvider? time = null, McpChangeLog? history = null)
{
    public const string Format = "snake-game-settings";
    public const int Version = 1;

    public const string SavePresetTool = "save_game_preset";
    public const string ApplyPresetTool = "apply_game_preset";
    public const string DeletePresetTool = "delete_game_preset";
    public const string ImportTool = "import_game_settings";

    private TimeProvider Time => time ?? TimeProvider.System;

    /// <summary>Null when presets are kept; else why not.</summary>
    public string? PresetsUnavailable => presets.Unavailable;

    public IReadOnlyList<GameplayPresetSummary> Presets(bool isOwner)
    {
        var visible = VisibleKeys(isOwner);
        return presets.List().Select(preset => Summary(preset, visible)).ToList();
    }

    /// <summary>The preset of that name with only the values the caller may see; null when there is none.</summary>
    public GameplayPreset? Preset(string? name, bool isOwner)
    {
        if (string.IsNullOrWhiteSpace(name) || presets.Get(name) is not { } preset) return null;
        var visible = VisibleKeys(isOwner);
        return preset with { Values = preset.Values.Where(pair => visible.ContainsKey(pair.Key)).ToDictionary(pair => visible[pair.Key], pair => pair.Value) };
    }

    /// <summary>
    /// Whether only the owner may replace or delete the preset named <paramref name="name"/>: it holds a value only the owner sees (the owner saved it).
    /// False when there is no such preset.
    /// </summary>
    public bool IsOwnersOnly(string? name) => !string.IsNullOrWhiteSpace(name) && presets.Get(name) is { } preset && HoldsOwnerOnly(preset);

    /// <summary>What a caller who is not the owner is told when it tries to replace or delete a preset that holds owner-only values.</summary>
    public static string OwnerOnlyError(string name, bool delete)
        => $"Only the owner may {(delete ? "delete" : "replace")} the preset '{Shorten(name)}': it holds settings only the owner sees.";

    /// <summary>
    /// Saves the values in force that the caller sees as a preset named <paramref name="name"/>; one of that name is replaced only when
    /// <paramref name="replace"/>, and one that holds owner-only values only by the owner (<see cref="PresetSaveStatus.OwnerOnly"/> for anyone else).
    /// </summary>
    public GameplayPresetSaved SavePreset(string? name, bool replace, GameSettingsActor actor, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var (checkedName, error) = GameplayPresetRules.Check(name);
        if (checkedName is null) return new GameplayPresetSaved(PresetSaveStatus.Invalid, error, null);
        var replaced = presets.Get(checkedName);
        if (!isOwner && replace && replaced is not null && HoldsOwnerOnly(replaced))
            return new GameplayPresetSaved(PresetSaveStatus.OwnerOnly, OwnerOnlyError(replaced.Name, delete: false), null);
        var state = settings.Current(isOwner);
        var values = state.Values.ToDictionary(pair => pair.Key, pair => JsonSerializer.SerializeToElement(pair.Value), StringComparer.Ordinal);
        var preset = new GameplayPreset(checkedName, values, actor.Label, Time.GetUtcNow());
        var status = presets.Save(preset, replace);
        if (status != PresetSaveStatus.Saved) return new GameplayPresetSaved(status, SaveError(status, checkedName), null);
        var summary = Summary(preset, VisibleKeys(isOwner));
        // No count of values: an owner's preset holds some a non-owner reading the log may not know of.
        history?.RecordSettings(actor.Channel, actor.Label, SavePresetTool,
            [$"Preset '{checkedName}' {(replaced is null ? "saved" : "replaced")}."], applied: true, null, state.Revision, null);
        return new GameplayPresetSaved(PresetSaveStatus.Saved, null, summary);
    }

    /// <summary>Deletes the preset; one that holds owner-only values only when the caller is the owner.</summary>
    public PresetDeleteResult DeletePreset(string? name, GameSettingsActor actor, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (string.IsNullOrWhiteSpace(name) || presets.Get(name) is not { } preset) return PresetDeleteResult.NotFound;
        if (!isOwner && HoldsOwnerOnly(preset)) return PresetDeleteResult.OwnerOnly;
        if (!presets.Delete(preset.Name)) return PresetDeleteResult.NotFound;
        history?.RecordSettings(actor.Channel, actor.Label, DeletePresetTool, [$"Preset '{preset.Name}' deleted."], applied: true, null, null, null);
        return PresetDeleteResult.Deleted;
    }

    private bool HoldsOwnerOnly(GameplayPreset preset)
    {
        var hidden = HiddenKeys();
        return preset.Values.Keys.Any(hidden.Contains);
    }

    /// <summary>What applying the preset would change: its values the caller may change; the others reported as skipped.</summary>
    public GameSettingsPlan PresetChanges(string? name, bool isOwner)
    {
        if (string.IsNullOrWhiteSpace(name) || presets.Get(name) is not { } preset)
            return GameSettingsPlan.Refused("name", $"There is no preset '{Shorten(name ?? "")}'.");
        // An owner's values in it are not the caller's to see: left out without a word, not reported as skipped.
        HashSet<string> hidden = isOwner ? [] : HiddenKeys();
        return Plan(preset.Values.Where(pair => !hidden.Contains(pair.Key)).Select(pair => (pair.Key, (object?)pair.Value)), isOwner);
    }

    /// <summary>Applies the preset as one change on <paramref name="expectedRevision"/>; the outcome is null when the plan has errors (nothing saved).</summary>
    public (GameSettingsPlan Plan, GameSettingsOutcome? Outcome) ApplyPreset(string? name, string? expectedRevision, GameSettingsActor actor, bool isOwner)
    {
        var plan = PresetChanges(name, isOwner);
        return (plan, plan.Errors.Count > 0 ? null : settings.Change(plan.Changes, expectedRevision, actor, isOwner, ApplyPresetTool));
    }

    /// <summary>Every value the caller may see, with the format and version an import expects.</summary>
    public GameSettingsExport Export(bool isOwner)
    {
        var state = settings.Current(isOwner);
        return new GameSettingsExport(Format, Version, state.Revision, Time.GetUtcNow(), state.Values);
    }

    /// <summary>
    /// What importing <paramref name="document"/> (an export: <c>{ format?, version, values: { key: value } }</c>) would change. A key that is not a setting the
    /// caller may change is skipped and reported; a value that is wrong is refused when saving, as any change.
    /// </summary>
    public GameSettingsPlan ImportChanges(JsonElement document, bool isOwner)
    {
        if (document.ValueKind != JsonValueKind.Object) return GameSettingsPlan.Refused("", "Send the settings as they were exported: { version, values: { key: value } }.");
        if (document.TryGetProperty("format", out var format) && (format.ValueKind != JsonValueKind.String || format.GetString() != Format))
            return GameSettingsPlan.Refused("format", $"This is not an export of the game settings (format is not {Format}).");
        if (!document.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number))
            return GameSettingsPlan.Refused("version", $"Say the version of the export ({Version}).");
        if (number != Version) return GameSettingsPlan.Refused("version", $"Version {number} cannot be read here; this manager reads version {Version}.");
        if (!document.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Object)
            return GameSettingsPlan.Refused("values", "The export has no values: { key: value }.");
        return Plan(values.EnumerateObject().Select(property => (property.Name, (object?)property.Value.Clone())), isOwner);
    }

    /// <summary>Imports <paramref name="document"/> as one change on <paramref name="expectedRevision"/>; the outcome is null when the plan has errors.</summary>
    public (GameSettingsPlan Plan, GameSettingsOutcome? Outcome) Import(JsonElement document, string? expectedRevision, GameSettingsActor actor, bool isOwner)
    {
        var plan = ImportChanges(document, isOwner);
        return (plan, plan.Errors.Count > 0 ? null : settings.Change(plan.Changes, expectedRevision, actor, isOwner, ImportTool));
    }

    private GameSettingsPlan Plan(IEnumerable<(string Key, object? Value)> values, bool isOwner)
    {
        var visible = VisibleKeys(isOwner);
        var changes = new List<SettingChange>();
        var skipped = new List<SettingError>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            if (!visible.TryGetValue(key ?? "", out var canonical)) skipped.Add(new SettingError(key ?? "", GameSettingsService.UnknownSetting));
            else if (seen.Add(canonical)) changes.Add(new SettingChange(canonical, value));
        }
        return changes.Count == 0
            ? new GameSettingsPlan([], skipped, [new SettingError("", "Nothing to change: none of the keys is a setting.")])
            : new GameSettingsPlan(changes, skipped, []);
    }

    /// <summary>The keys the caller may see, any case, to the schema's spelling.</summary>
    private Dictionary<string, string> VisibleKeys(bool isOwner)
        => settings.Schema(isOwner).Settings.ToDictionary(setting => setting.Key, setting => setting.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>The settings only the owner sees, any case.</summary>
    private HashSet<string> HiddenKeys()
    {
        var seen = VisibleKeys(isOwner: false);
        return VisibleKeys(isOwner: true).Keys.Where(key => !seen.ContainsKey(key)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static GameplayPresetSummary Summary(GameplayPreset preset, IReadOnlyDictionary<string, string> visible)
        => new(preset.Name, preset.CreatedBy, preset.CreatedAt, preset.Values.Keys.Count(visible.ContainsKey));

    private string SaveError(PresetSaveStatus status, string name) => status switch
    {
        PresetSaveStatus.Exists => $"There is a preset '{name}' already. Say to replace it, or give another name.",
        PresetSaveStatus.Full => $"There are {GameplayPresetRules.MaxPresets} presets already. Delete one first.",
        _ => presets.Unavailable ?? "Presets are not kept here.",
    };

    private static string Shorten(string text) => text.Length <= 64 ? text : text[..64] + "…";
}
