using System.Text.Json;
using Application.Manager.Api.Gameplay;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// The two calls of saving and deleting a preset of the game settings through the MCP server (docs/GAME_SETTINGS.md): the first says what would be done and
/// gives a confirm token bound to it (and, for a save, to the revision of the settings, as the save takes the values in force); the second does it through
/// <see cref="GameSettingsTransfer"/>, which writes it to the change log. A key that does not speak for the owner (<see cref="McpToolGate.IsOwner"/>) saves
/// presets holding only what it sees, and replacing one keeps the owner-only values it had; the owner's key saves them all. Applying a preset and importing are
/// changes of the settings: <see cref="McpGameSettingsWrites.Planned"/>.
/// </summary>
public sealed class McpGamePresetWrites(GameSettingsTransfer transfer, IGameSettingsService settings, McpConfirmTokens tokens, McpChangeLog history)
{
    private sealed record Pending(string? Revision, IReadOnlyList<string> Lines, Func<GameSettingsActor, string?> Do);

    /// <summary>Saves the values in force as the preset <paramref name="name"/>; replaces one of that name only when <paramref name="replace"/>.</summary>
    public CallToolResult Save(McpAccess? caller, string? name, bool replace, string? confirm)
    {
        var isOwner = McpToolGate.IsOwner(caller);
        return Run(caller, GameSettingsTransfer.SavePresetTool, new { name = (name ?? "").Trim(), replace }, confirm, () =>
        {
            var (checkedName, error) = GameplayPresetRules.Check(name);
            if (checkedName is null) return (error, null, []);
            if (transfer.PresetsUnavailable is { } unavailable) return (unavailable, null, []);
            var existing = transfer.Preset(checkedName, isOwner);
            if (existing is not null && !replace)
                return ($"There is a preset '{existing.Name}' already. Call again with replace true to replace it, or give another name.", null, []);
            if (existing is not null && !isOwner && transfer.IsOwnersOnly(checkedName)) return (GameSettingsTransfer.OwnerOnlyError(existing.Name, delete: false), null, []);
            var line = existing is null
                ? $"Save the game settings in force as the preset '{checkedName}'."
                : $"Replace the preset '{existing.Name}' with the game settings in force.";
            return (null, settings.Current(isOwner).Revision, [line]);
        }, actor =>
        {
            var saved = transfer.SavePreset(name, replace, actor, isOwner);
            return saved.Status == PresetSaveStatus.Saved ? null : saved.Error;
        });
    }

    /// <summary>Deletes the preset <paramref name="name"/>.</summary>
    public CallToolResult Delete(McpAccess? caller, string? name, string? confirm)
    {
        var isOwner = McpToolGate.IsOwner(caller);
        return Run(caller, GameSettingsTransfer.DeletePresetTool, new { name = (name ?? "").Trim() }, confirm, () =>
            transfer.Preset(name, isOwner) is { } preset
                ? !isOwner && transfer.IsOwnersOnly(preset.Name)
                    ? (GameSettingsTransfer.OwnerOnlyError(preset.Name, delete: true), null, [])
                    : (null, null, [$"Delete the preset '{preset.Name}' (saved by {preset.CreatedBy} on {preset.CreatedAt:yyyy-MM-dd HH:mm} UTC)."])
                : ($"There is no preset '{Shorten(name ?? "")}'. game_presets lists them.", null, []),
            actor => transfer.DeletePreset(name, actor, isOwner) switch
            {
                PresetDeleteResult.Deleted => null,
                PresetDeleteResult.OwnerOnly => GameSettingsTransfer.OwnerOnlyError(name ?? "", delete: true),
                _ => "That preset is not there any more.",
            });
    }

    private CallToolResult Run(McpAccess? caller, string tool, object arguments, string? confirm,
        Func<(string? Error, string? Revision, IReadOnlyList<string> Lines)> plan, Func<GameSettingsActor, string?> act)
    {
        if (caller is not { IsAdmin: true }) return McpResults.Error(McpResults.NeedsAdmin);
        var fingerprint = McpConfirmTokens.Fingerprint(caller.Identity, tool, JsonSerializer.Serialize(arguments, McpResults.Json));
        if (string.IsNullOrWhiteSpace(confirm))
        {
            var (error, revision, lines) = plan();
            if (error is not null) return McpResults.Error(error + " Nothing was changed.");
            var token = tokens.Issue(fingerprint, new Pending(revision, lines, act));
            return McpResults.Ok(new
            {
                status = "needs_confirmation",
                summary = lines,
                confirmToken = token,
                expiresInSeconds = (int)McpConfirmTokens.Lifetime.TotalSeconds,
                next = $"Nothing was changed yet. Show this summary to the person, word for word. Only if they agree, call {tool} again with exactly the same arguments and confirm set to confirmToken. If they do not agree, do nothing.",
            });
        }
        var redeemed = tokens.Redeem(confirm, fingerprint);
        switch (redeemed.Outcome)
        {
            case ConfirmOutcome.Unknown:
                return McpResults.Error($"That confirm token is not known or was already used. Nothing was changed. Call {tool} again without confirm to get a new summary.");
            case ConfirmOutcome.Expired:
                return McpResults.Error($"That confirm token expired (they last {(int)McpConfirmTokens.Lifetime.TotalMinutes} minutes). Nothing was changed. Call {tool} again without confirm to get a new summary.");
            case ConfirmOutcome.OtherChange:
                return McpResults.Error($"That confirm token was given for another change, so it was refused and is now spent. Nothing was changed. A token only applies the exact change it was given for: call {tool} again without confirm.");
        }
        if (redeemed.Payload is not Pending pending) return McpResults.Error($"That confirm token is not for this kind of change. Nothing was changed. Call {tool} again without confirm.");
        var actor = new GameSettingsActor(GameSettingsChannels.Mcp, caller.KeyId);
        if (pending.Revision is not null && settings.Current(McpToolGate.IsOwner(caller)).Revision != pending.Revision)
        {
            var changed = $"The game settings changed since this was proposed, so nothing was saved. Call {tool} again without confirm to save the settings as they are now.";
            history.RecordSettings(actor.Channel, actor.Label, tool, pending.Lines, applied: false, changed, pending.Revision, null);
            return McpResults.Error(changed);
        }
        if (pending.Do(actor) is { } refusal)
        {
            history.RecordSettings(actor.Channel, actor.Label, tool, pending.Lines, applied: false, refusal, pending.Revision, null);
            return McpResults.Error(refusal + " Nothing was changed.");
        }
        return McpResults.Ok(new { status = "applied", summary = pending.Lines });
    }

    private static string Shorten(string text) => text.Length <= 64 ? text : text[..64] + "…";
}
