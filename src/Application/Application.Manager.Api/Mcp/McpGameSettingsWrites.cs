using System.Text.Json;
using Application.Manager.Api.Gameplay;
using ModelContextProtocol.Protocol;
using GameSettingChange = Domain.Game.Settings.SettingChange;
using SettingError = Domain.Game.Settings.SettingError;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// The two calls of the game settings writes of the MCP server (docs/GAME_SETTINGS.md), as <see cref="McpGameplayWrites"/> does them for the other writes:
/// the first checks the changes through <see cref="IGameSettingsService"/> and answers with one line per value that would change and a confirm token bound to
/// them and to the revision; the second saves exactly those through the same service, against that revision, so a change made meanwhile refuses it. Owner-only
/// settings are unknown to every key but one that speaks for the owner (<see cref="McpToolGate.IsOwner"/>: a write key the owner made, docs/ROLES.md). The
/// service writes every saved change to the change log, with the key's label.
/// </summary>
public sealed class McpGameSettingsWrites(IGameSettingsService settings, McpConfirmTokens tokens, McpChangeLog history)
{
    /// <summary>What the confirm saves: on the revision the summary was made on, so it saves exactly what the summary said or nothing.</summary>
    private sealed record Pending(string Revision, IReadOnlyList<string> Lines, Func<string, GameSettingsActor, GameSettingsOutcome> Save);

    /// <summary>
    /// Changes the given keys. <paramref name="tool"/> is the tool that asks (a generated one, <c>change_rules_shots</c>; left out,
    /// <c>change_game_settings</c>): the confirm token is bound to it and the change log names it. The owner-only settings are known only to the owner's key.
    /// </summary>
    public CallToolResult Change(McpAccess? caller, object arguments, IReadOnlyList<GameSettingChange> changes, string? confirm, string? tool = null)
    {
        var name = string.IsNullOrWhiteSpace(tool) ? GameSettingsService.ChangeTool : tool;
        var isOwner = McpToolGate.IsOwner(caller);
        return Run(caller, name, arguments, confirm, () => (changes, []),
            (revision, actor) => settings.Change(changes, revision, actor, isOwner, name));
    }

    /// <summary>Puts the settings <paramref name="reset"/> names back to their defaults.</summary>
    public CallToolResult Reset(McpAccess? caller, object arguments, GameSettingsReset reset, string? confirm)
    {
        var isOwner = McpToolGate.IsOwner(caller);
        return Run(caller, GameSettingsService.ResetTool, arguments, confirm, () => settings.ResetChanges(reset, isOwner),
            (revision, actor) => settings.Reset(reset, revision, actor, isOwner));
    }

    /// <summary>
    /// Changes worked out by <paramref name="plan"/> (a preset applied, a file imported: <see cref="GameSettingsTransfer"/>), logged as <paramref name="tool"/>. The
    /// confirm saves exactly the changes the summary was made of, so a preset changed between the two calls changes nothing it did not show. The keys the plan
    /// skipped are listed with the summary.
    /// </summary>
    public CallToolResult Planned(McpAccess? caller, string tool, object arguments, string? confirm, Func<GameSettingsPlan> plan)
    {
        GameSettingsPlan? made = null;
        var isOwner = McpToolGate.IsOwner(caller);
        return Run(caller, tool, arguments, confirm,
            () =>
            {
                made = plan();
                return (made.Changes, made.Errors);
            },
            (revision, actor) => made!.RuleMechanics is { } rules
                ? settings.ReplaceAll(made.Changes, rules, revision, actor, isOwner, tool, made.Title)
                : settings.Change(made.Changes, revision, actor, isOwner, tool),
            () => made?.Skipped ?? [],
            () => made);
    }

    private CallToolResult Run(McpAccess? caller, string tool, object arguments, string? confirm,
        Func<(IReadOnlyList<GameSettingChange> Changes, IReadOnlyList<SettingError> Errors)> plan, Func<string, GameSettingsActor, GameSettingsOutcome> save,
        Func<IReadOnlyList<SettingError>>? skipped = null, Func<GameSettingsPlan?>? whole = null)
    {
        if (caller is not { IsAdmin: true }) return McpResults.Error(McpResults.NeedsAdmin);
        var fingerprint = McpConfirmTokens.Fingerprint(caller.Identity, tool, JsonSerializer.Serialize(arguments, McpResults.Json));
        return string.IsNullOrWhiteSpace(confirm)
            ? Propose(tool, fingerprint, McpToolGate.IsOwner(caller), plan, save, skipped, whole)
            : Apply(caller, tool, fingerprint, confirm);
    }

    /// <param name="whole">The plan the changes came from, when it also replaces the rule mechanics or says notes first (a game style).</param>
    private CallToolResult Propose(string tool, string fingerprint, bool isOwner, Func<(IReadOnlyList<GameSettingChange> Changes, IReadOnlyList<SettingError> Errors)> plan,
        Func<string, GameSettingsActor, GameSettingsOutcome> save, Func<IReadOnlyList<SettingError>>? skippedOf, Func<GameSettingsPlan?>? whole)
    {
        var (changes, errors) = plan();
        var skipped = (skippedOf?.Invoke() ?? []).Select(error => $"{error.Key}: {error.Message} Left out.").ToList();
        if (errors.Count > 0) return Refused(errors);
        var made = whole?.Invoke();
        var rules = made?.RuleMechanics;
        if (changes.Count == 0 && rules is null) return McpResults.Error("No changes were given. Nothing was changed.");
        var preview = settings.Preview(changes, isOwner, rules);
        if (preview.Errors.Count > 0) return Refused(preview.Errors);
        var lines = preview.Differences.Select(GameSettingsService.Line).Concat(preview.RuleLines).ToList();
        if (lines.Count == 0) return McpResults.Ok(new { status = "unchanged", summary = new[] { "Nothing would change: every setting already has that value." }, skipped });
        lines.InsertRange(0, made?.Notes ?? []);
        var token = tokens.Issue(fingerprint, new Pending(preview.Revision, lines, save));
        return McpResults.Ok(new
        {
            status = "needs_confirmation",
            summary = lines,
            skipped,
            confirmToken = token,
            expiresInSeconds = (int)McpConfirmTokens.Lifetime.TotalSeconds,
            next = $"Nothing was changed yet. Show this summary to the person, word for word. Only if they agree, call {tool} again with exactly the same arguments and confirm set to confirmToken. If they do not agree, do nothing.",
        });
    }

    private CallToolResult Apply(McpAccess caller, string tool, string fingerprint, string confirm)
    {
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
        var pending = (Pending)redeemed.Payload!;
        var actor = new GameSettingsActor(GameSettingsChannels.Mcp, caller.KeyId);
        var outcome = pending.Save(pending.Revision, actor);
        switch (outcome.Status)
        {
            case GameSettingsStatus.RevisionChanged:
                var changed = $"The game settings changed since this change was proposed, so nothing was applied. Call {tool} again without confirm to see the change against the settings as they are now.";
                history.RecordSettings(actor.Channel, actor.Label, tool, pending.Lines, applied: false, changed, pending.Revision, null);
                return McpResults.Error(changed);
            case GameSettingsStatus.Invalid:
                var refused = Refused(outcome.Errors);
                history.RecordSettings(actor.Channel, actor.Label, tool, pending.Lines, applied: false, ErrorsText(outcome.Errors), pending.Revision, null);
                return refused;
        }
        return McpResults.Ok(new
        {
            status = "applied",
            summary = outcome.Differences.Count + outcome.RuleLines.Count > 0
                ? outcome.Differences.Select(GameSettingsService.Line).Concat(outcome.RuleLines).ToList()
                : pending.Lines,
            revision = outcome.Revision,
            note = "The game servers pick the new settings up within about a second.",
        });
    }

    private static CallToolResult Refused(IReadOnlyList<SettingError> errors)
        => McpResults.Error($"The change was refused: {ErrorsText(errors)} Nothing was changed. Read game_settings_schema for the keys, their kinds and ranges.");

    private static string ErrorsText(IReadOnlyList<SettingError> errors)
        => string.Join(" ", errors.Select(error => string.IsNullOrEmpty(error.Key) ? error.Message : $"{error.Key}: {error.Message}"));
}
