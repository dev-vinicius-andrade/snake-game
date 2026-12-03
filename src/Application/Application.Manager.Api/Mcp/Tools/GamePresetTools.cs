using System.ComponentModel;
using System.Text.Json;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Gameplay;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>The words the preset, export and import tools share.</summary>
internal static class GamePresetWords
{
    public const string Presets =
        "A preset is a named snapshot of the game settings (the numbers and formulas of the rules, by key: game_settings lists them); applying one changes the "
        + "settings to its values, all or none, checked as any change. ";

    public const string Name = "The preset's name: 1 to 64 letters, digits, spaces, - _ and . (any case finds it).";
}

/// <summary>
/// Reads the presets, the settings as a file to import later, and the change log of the settings (docs/GAME_SETTINGS.md). Read only. Owner-only settings are
/// shown only to a key that speaks for the owner (<see cref="McpToolGate.IsOwner"/>).
/// </summary>
[McpServerToolType]
public sealed class GamePresetReadTools(GameSettingsTransfer transfer, GameSettingsHistory history, IHttpContextAccessor http)
{
    private bool IsOwner => McpToolGate.IsOwner(McpCaller.Of(http.HttpContext?.RequestServices));

    [McpServerTool(Name = "game_presets", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(GamePresetWords.Presets + "Without a name: every preset with who saved it (owner, admin or an MCP key's label), when, and how many settings it holds; "
                 + "'stored' is false (with a note) when presets are not kept yet. With a name: that preset's values by key.")]
    public CallToolResult GamePresets([Description("A preset's name, for its values; left out, the list.")] string? name = null)
    {
        if (!string.IsNullOrWhiteSpace(name))
            return transfer.Preset(name, IsOwner) is { } preset
                ? McpResults.Ok(new { name = preset.Name, createdBy = preset.CreatedBy, createdAt = preset.CreatedAt, values = preset.Values })
                : McpResults.Error($"There is no preset '{(name.Length <= 64 ? name : name[..64] + "…")}'. Call game_presets without a name for the list.");
        var unavailable = transfer.PresetsUnavailable;
        return McpResults.Ok(new { stored = unavailable is null, note = unavailable, presets = transfer.Presets(IsOwner).Select(AdminGameSettingsTransferController.PresetBody) });
    }

    [McpServerTool(Name = "export_game_settings", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Every game setting in force as one JSON object { format, version, revision, exportedAt, values: { key: value } }, the shape "
                 + "import_game_settings takes back. Changes nothing.")]
    public CallToolResult ExportGameSettings()
    {
        var export = transfer.Export(IsOwner);
        return McpResults.Ok(new { format = export.Format, version = export.Version, revision = export.Revision, exportedAt = export.ExportedAt, values = export.Values });
    }

    [McpServerTool(Name = "game_setting_changes", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The changes of the game settings from every channel, newest first: when (UTC), the channel (admin for the admin page, mcp), who (owner, admin or "
                 + "an MCP key's label, never an account), the tool (change, reset, a preset applied, an import), applied or refused (and why), the revisions, and "
                 + "each key with its old and new value. Paged. 'stored' is false when no log is kept.")]
    public CallToolResult GameSettingChanges(
        [Description("How many of the newest changes to skip. Default 0.")] int skip = 0,
        [Description("How many changes to give, 1 to 100. Default 25.")] int take = McpChangeLog.DefaultPage)
        => McpResults.Ok(AdminGameSettingsTransferController.ChangesBody(history.Page(skip, take, IsOwner)));
}

/// <summary>Saves, applies and deletes presets and imports the settings (docs/GAME_SETTINGS.md), through the same service as the admin page. Two calls each.</summary>
[McpServerToolType]
[McpWriteTools]
public sealed class GamePresetWriteTools(McpGamePresetWrites presets, McpGameSettingsWrites writes, GameSettingsTransfer transfer, IHttpContextAccessor http)
{
    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    private bool IsOwner => McpToolGate.IsOwner(Caller);

    [McpServerTool(Name = "save_game_preset", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description(GamePresetWords.Presets + "Saves the game settings in force as a preset. A preset of the same name is replaced only with replace true, and one that holds settings only the owner sees only by the owner. "
                 + McpDescriptions.TwoCalls)]
    public CallToolResult SaveGamePreset(
        [Description(GamePresetWords.Name)] string name,
        [Description("true to replace a preset of the same name.")] bool replace = false,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
        => presets.Save(Caller, name, replace, confirm);

    [McpServerTool(Name = "apply_game_preset", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description(GamePresetWords.Presets + "Changes the game settings to a preset's values as one change: the summary lists each value old to new, and the keys "
                 + "of the preset that are no setting any more are left out and listed as skipped. Settings the preset does not hold stay as they are. "
                 + McpDescriptions.TwoCalls)]
    public CallToolResult ApplyGamePreset(
        [Description(GamePresetWords.Name)] string name,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
        => writes.Planned(Caller, GameSettingsTransfer.ApplyPresetTool, new { name = (name ?? "").Trim() }, confirm, () => transfer.PresetChanges(name, IsOwner));

    [McpServerTool(Name = "delete_game_preset", Destructive = true, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description(GamePresetWords.Presets + "Deletes a preset; one that holds settings only the owner sees only the owner deletes. The settings in force do not change. " + McpDescriptions.TwoCalls)]
    public CallToolResult DeleteGamePreset(
        [Description(GamePresetWords.Name)] string name,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
        => presets.Delete(Caller, name, confirm);

    [McpServerTool(Name = "import_game_settings", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes the game settings to the values of an export (export_game_settings) as one change, all or none, checked as any change. Keys of the "
                 + "export that are not a setting are left out and listed as skipped; settings it does not hold stay as they are. " + McpDescriptions.TwoCalls)]
    public CallToolResult ImportGameSettings(
        [Description("The export as export_game_settings gives it: {\"format\":\"snake-game-settings\",\"version\":1,\"values\":{\"snakeRules.shotCostMass\":2}}.")] JsonElement settings,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var document = settings.Clone();
        // Written again token by token, so the token is bound to the export whatever its spacing.
        return writes.Planned(Caller, GameSettingsTransfer.ImportTool, new { settings = JsonSerializer.Serialize(document) }, confirm, () => transfer.ImportChanges(document, IsOwner));
    }
}
