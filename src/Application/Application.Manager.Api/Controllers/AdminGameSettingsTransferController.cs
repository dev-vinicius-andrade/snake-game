using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Rooms;
using Domain.Game.Settings;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// Presets, export, import and the change log of the game settings (docs/GAME_SETTINGS.md, docs/research/CONFIG_ENGINE.md 2.4). Same auth as
/// <c>/admin/gameplay</c>. A change goes through the settings service as a PATCH does (all or nothing, on <c>expectedRevision</c>, 409 when it moved on, logged);
/// settings marked owner only are never shown to anyone but the owner, nor changed by anyone else's import or preset.
/// </summary>
[Route("admin/gameplay")]
[ApiController]
[AdminAuth]
public class AdminGameSettingsTransferController(GameSettingsTransfer transfer, GameSettingsHistory history) : Controller
{
    public sealed record SavePresetBody(string? Name, bool? Replace);

    public sealed record ApplyPresetBody(JsonElement? ExpectedRevision);

    /// <summary><c>{ stored, note, presets: [{ name, createdBy, createdAt, settings }] }</c>; <c>stored</c> false (with the reason) when presets are not kept yet.</summary>
    [HttpGet("presets")]
    public IActionResult Presets()
    {
        var unavailable = transfer.PresetsUnavailable;
        return Ok(new { stored = unavailable is null, note = unavailable, presets = transfer.Presets(IsOwner).Select(PresetBody) });
    }

    /// <summary><c>{ name, createdBy, createdAt, values }</c>, the values the caller may see; 404 when there is no preset of that name.</summary>
    [HttpGet("presets/{name}")]
    public IActionResult Preset(string name)
        => transfer.Preset(name, IsOwner) is { } preset
            ? Ok(new { name = preset.Name, createdBy = preset.CreatedBy, createdAt = preset.CreatedAt, values = preset.Values })
            : NotFound(new { error = "unknownPreset" });

    /// <summary>
    /// Saves the values in force as a preset: 200 <c>{ preset }</c>; 400 <c>{ errors }</c> for a bad name or too many presets; 409 <c>{ error: "presetExists" }</c>
    /// when one of that name is there and <c>replace</c> is not true; 403 <c>{ error: "ownerOnly", message }</c> when the one to replace holds owner-only values
    /// and the caller is not the owner; 503 <c>{ error: "presetsNotKept", message }</c> without the table.
    /// </summary>
    [HttpPost("presets")]
    public IActionResult SavePreset([FromBody] SavePresetBody? body)
    {
        var saved = transfer.SavePreset(body?.Name, body?.Replace ?? false, Actor, IsOwner);
        return saved.Status switch
        {
            PresetSaveStatus.Saved => Ok(new { preset = PresetBody(saved.Preset!) }),
            PresetSaveStatus.Exists => Conflict(new { error = "presetExists", message = saved.Error }),
            PresetSaveStatus.OwnerOnly => StatusCode(StatusCodes.Status403Forbidden, new { error = "ownerOnly", message = saved.Error }),
            PresetSaveStatus.NotKept => StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "presetsNotKept", message = saved.Error }),
            _ => BadRequest(new { errors = new[] { AdminGameSettingsController.ErrorBody(new SettingError("name", saved.Error ?? "")) } }),
        };
    }

    /// <summary>204; 404 when there is no preset of that name; 403 <c>{ error: "ownerOnly", message }</c> when it holds owner-only values and the caller is not the owner.</summary>
    [HttpDelete("presets/{name}")]
    public IActionResult DeletePreset(string name) => transfer.DeletePreset(name, Actor, IsOwner) switch
    {
        PresetDeleteResult.Deleted => NoContent(),
        PresetDeleteResult.OwnerOnly => StatusCode(StatusCodes.Status403Forbidden, new { error = "ownerOnly", message = GameSettingsTransfer.OwnerOnlyError(name, delete: true) }),
        _ => NotFound(new { error = "unknownPreset" }),
    };

    /// <summary>
    /// Applies a preset as one change on <c>expectedRevision</c>: 200 as PATCH, with <c>skipped</c> (its keys that are not a setting the caller may change); 404
    /// for an unknown preset; 400 <c>{ errors, skipped }</c>; 409 <c>{ error: "revisionChanged", revision }</c>.
    /// </summary>
    [HttpPost("presets/{name}/apply")]
    public IActionResult ApplyPreset(string name, [FromBody] ApplyPresetBody? body)
    {
        if (transfer.Preset(name, IsOwner) is null) return NotFound(new { error = "unknownPreset" });
        var (plan, outcome) = transfer.ApplyPreset(name, AdminGameSettingsController.RevisionOf(body?.ExpectedRevision), Actor, IsOwner);
        return Answer(plan, outcome);
    }

    /// <summary><c>{ format, version, revision, exportedAt, values }</c>: every value the caller may see.</summary>
    [HttpGet("export")]
    public IActionResult Export()
    {
        var export = transfer.Export(IsOwner);
        return Ok(new { format = export.Format, version = export.Version, revision = export.Revision, exportedAt = export.ExportedAt, values = export.Values });
    }

    /// <summary>
    /// Imports an export (<c>{ expectedRevision, version, values, format? }</c>, the export with the revision to change) as one change: as apply, keys that are
    /// not a setting the caller may change reported in <c>skipped</c>, settings the file leaves out kept as they are.
    /// </summary>
    [HttpPost("import")]
    public IActionResult Import([FromBody] JsonElement? body)
    {
        if (body is not { ValueKind: JsonValueKind.Object } document)
            return BadRequest(new { errors = new[] { AdminGameSettingsController.ErrorBody(new SettingError("", "Send { expectedRevision, version, values }.")) }, skipped = Array.Empty<object>() });
        var revision = document.TryGetProperty("expectedRevision", out var expected) ? AdminGameSettingsController.RevisionOf(expected) : null;
        var (plan, outcome) = transfer.Import(document, revision, Actor, IsOwner);
        return Answer(plan, outcome);
    }

    /// <summary>
    /// The changes of the game settings, newest first: <c>{ stored, total, skip, take, note, items: [{ id, at, channel, who, tool, outcome, reason, revisionBefore,
    /// revisionAfter, changes: [{ key, old, new }] }] }</c>. <c>who</c> is <c>owner</c>, <c>admin</c> or an MCP key's label, never an account.
    /// </summary>
    [HttpGet("changes")]
    public IActionResult Changes([FromQuery] int skip = 0, [FromQuery] int take = McpChangeLog.DefaultPage) => Ok(ChangesBody(history.Page(skip, take, IsOwner)));

    internal static object ChangesBody(GameSettingsLogPage page) => new
    {
        stored = page.Stored, total = page.Total, skip = page.Skip, take = page.Take, note = page.Note,
        items = page.Items.Select(entry => new
        {
            id = entry.Id, at = entry.At, channel = entry.Channel, who = entry.Who, tool = entry.Tool, outcome = entry.Outcome, reason = entry.Reason,
            revisionBefore = entry.RevisionBefore, revisionAfter = entry.RevisionAfter,
            changes = entry.Changes.Select(change => new { key = change.Key, old = change.Old, @new = change.New }),
        }),
    };

    internal static object PresetBody(GameplayPresetSummary preset)
        => new { name = preset.Name, createdBy = preset.CreatedBy, createdAt = preset.CreatedAt, settings = preset.Settings };

    private bool IsOwner => AdminAuth.IsOwner(HttpContext);

    private GameSettingsActor Actor => new(GameSettingsChannels.Admin, IsOwner ? "owner" : "admin");

    private IActionResult Answer(GameSettingsPlan plan, GameSettingsOutcome? outcome)
    {
        var skipped = plan.Skipped.Select(AdminGameSettingsController.ErrorBody).ToList();
        if (outcome is null) return BadRequest(new { errors = plan.Errors.Select(AdminGameSettingsController.ErrorBody), skipped });
        return outcome.Status switch
        {
            GameSettingsStatus.Saved => Ok(new { revision = outcome.State!.Revision, values = outcome.State.Values, defaults = outcome.State.Defaults, skipped }),
            GameSettingsStatus.RevisionChanged => Conflict(new { error = "revisionChanged", revision = outcome.Revision }),
            _ => BadRequest(new { errors = outcome.Errors.Select(AdminGameSettingsController.ErrorBody), skipped }),
        };
    }
}
