using System.Text.Json;
using Application.Manager.Api.Gameplay;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// What a custom event write would do: the lines that say so, and the call into <see cref="CustomEventsAdmin"/> that does it; or why it cannot be done.
/// The call is made only on the second call of the tool, and the service has the last word there.
/// </summary>
public sealed record CustomEventPlan(IReadOnlyList<string> Lines, Func<CustomEventsAdmin, CancellationToken, Task<CustomEventResult>>? Apply, string? Error)
{
    public CustomEventPlan(IReadOnlyList<string> lines, Func<CustomEventsAdmin, CancellationToken, Task<CustomEventResult>> apply) : this(lines, apply, null)
    {
    }

    public static CustomEventPlan Refused(string error) => new([], null, error);

    /// <summary>Nothing would change.</summary>
    public static CustomEventPlan Nothing { get; } = new([], null, null);
}

/// <summary>
/// The two calls of every custom event write of the MCP server (docs/MCP.md, docs/CUSTOM_EVENTS.md), as <see cref="McpGameplayWrites"/> is for the rest of
/// the gameplay config: the first call works the change out and answers with a plain-words summary and a confirm token bound to it (the same
/// <see cref="McpConfirmTokens"/>: 2 minutes, once, only for that change by that key); the second makes it, through <see cref="CustomEventsAdmin"/> and nowhere
/// else, provided the config did not change in between. The MCP key is never the owner (<see cref="Actor"/>): the service refuses to put an event Live or to
/// change a Live one for it, and that refusal is told in plain words (<see cref="OwnerOnlyMessage"/>).
/// </summary>
public sealed class McpCustomEventWrites(IGameplayConfigStore store, McpConfirmTokens tokens, CustomEventsAdmin events, McpChangeLog history, ILogger<McpCustomEventWrites> logger)
{
    /// <summary>An MCP key is an administrator, not the owner (the holder of the site's admin key): it may make events, keep them Off or Trial, try them and take one off Live.</summary>
    public static CustomEventActor Actor { get; } = new(IsOwner: false);

    public const string OwnerOnlyMessage =
        "Only the owner can put an event live for every room: do it on the admin page with the site's admin key. Nothing was changed.";

    private sealed record Pending(string Revision, IReadOnlyList<string> Lines, Func<CustomEventsAdmin, CancellationToken, Task<CustomEventResult>> Apply);

    /// <param name="caller">Who calls; a write needs the admin level.</param>
    /// <param name="tool">The tool's name, part of what the token is bound to.</param>
    /// <param name="arguments">The tool's arguments but the token, written the same way every time, as the token is bound to them.</param>
    /// <param name="confirm">The token of the first call, or null for the first call.</param>
    /// <param name="plan">Works the change out; it reads the service, it never changes anything.</param>
    public async Task<CallToolResult> RunAsync(McpAccess? caller, string tool, object arguments, string? confirm, Func<CustomEventsAdmin, CustomEventPlan> plan,
        CancellationToken cancellationToken = default)
    {
        if (caller is not { IsAdmin: true }) return McpResults.Error(McpResults.NeedsAdmin);
        var fingerprint = McpConfirmTokens.Fingerprint(caller.Identity, tool, JsonSerializer.Serialize(arguments, McpResults.Json));
        return string.IsNullOrWhiteSpace(confirm) ? Propose(tool, fingerprint, plan) : await ApplyAsync(caller, tool, fingerprint, confirm, cancellationToken);
    }

    private CallToolResult Propose(string tool, string fingerprint, Func<CustomEventsAdmin, CustomEventPlan> plan)
    {
        var current = store.Current;
        var planned = plan(events);
        if (planned.Error is not null)
            return McpResults.Error(planned.Error.EndsWith("Nothing was changed.", StringComparison.Ordinal) ? planned.Error : planned.Error + " Nothing was changed.");
        if (planned.Apply is null || planned.Lines.Count == 0)
            return McpResults.Ok(new { status = "unchanged", summary = new[] { "Nothing would change: it is already so." } });
        var token = tokens.Issue(fingerprint, new Pending(current.Revision, planned.Lines, planned.Apply));
        return McpResults.Ok(new
        {
            status = "needs_confirmation",
            summary = planned.Lines,
            confirmToken = token,
            expiresInSeconds = (int)McpConfirmTokens.Lifetime.TotalSeconds,
            next = $"Nothing was changed yet. Show this summary to the person, word for word. Only if they agree, call {tool} again with exactly the same arguments and confirm set to confirmToken. If they do not agree, do nothing.",
        });
    }

    private async Task<CallToolResult> ApplyAsync(McpAccess caller, string tool, string fingerprint, string confirm, CancellationToken cancellationToken)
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
        if (redeemed.Payload is not Pending pending) return McpResults.Error($"That confirm token is not for this kind of change. Nothing was changed. Call {tool} again without confirm.");
        if (store.Current.Revision != pending.Revision)
        {
            var changed = $"The gameplay config changed since this change was proposed, so nothing was applied. Call {tool} again without confirm to see the change against the config as it is now.";
            history.Record(caller, tool, pending.Lines, applied: false, changed, pending.Revision, null);
            return McpResults.Error(changed);
        }
        var result = await pending.Apply(events, cancellationToken);
        if (result.Outcome != CustomEventOutcome.Done)
        {
            var refusal = Refusal(result);
            history.Record(caller, tool, pending.Lines, applied: false, refusal, pending.Revision, null);
            return McpResults.Error(refusal);
        }
        history.Record(caller, tool, pending.Lines, applied: true, null, pending.Revision, store.Current.Revision);
        logger.LogInformation("MCP custom event change by the {Level} key {KeyId} with {Tool}: {Summary}; revision {OldRevision} to {NewRevision}",
            caller.Level, caller.KeyId, tool, string.Join("; ", pending.Lines), pending.Revision, store.Current.Revision);
        return McpResults.Ok(new { status = "applied", summary = pending.Lines, revision = store.Current.Revision, note = "The game servers pick the new config up within a few seconds." });
    }

    /// <summary>What the service answered, in plain words.</summary>
    internal static string Refusal(CustomEventResult result) => result.Outcome switch
    {
        CustomEventOutcome.OwnerOnly => OwnerOnlyMessage,
        CustomEventOutcome.Invalid => $"The event was refused: {string.Join(" ", result.Reasons)} Nothing was changed.",
        CustomEventOutcome.NotNow => "The event cannot start in that room just now: it may be Off, or Trial and not switched on in that room (a room switches it as event:<id>), "
                                     + "or Live and switched off there, or nobody is in the room, or it is going already, or two custom events are running. Nothing was started.",
        CustomEventOutcome.ServerUnreachable => "The room's game server could not be reached. Nothing was started.",
        _ => "The event or the room is gone. Nothing was changed.",
    };
}
