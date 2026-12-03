using System.Text.Json;
using Application.Manager.Api.Gameplay;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// What a rule mechanic write would do: the lines that say so, and the call into <see cref="RuleMechanicsAdmin"/> that does it on the revision the lines were
/// worked out on; or why it cannot be done. The call is made only on the second call of the tool, and the service has the last word there.
/// </summary>
public sealed record RuleMechanicPlan(IReadOnlyList<string> Lines, Func<string, GameSettingsActor, RuleMechanicResult>? Apply, string? Error)
{
    public RuleMechanicPlan(IReadOnlyList<string> lines, Func<string, GameSettingsActor, RuleMechanicResult> apply) : this(lines, apply, null)
    {
    }

    public static RuleMechanicPlan Refused(string error) => new([], null, error);

    /// <summary>Nothing would change.</summary>
    public static RuleMechanicPlan Nothing { get; } = new([], null, null);
}

/// <summary>
/// The two calls of every rule mechanic write of the MCP server (docs/MCP.md, docs/RULE_MECHANICS.md), the generic tools and the generated
/// <c>change_rule_&lt;id&gt;</c> alike: the first works the change out and answers with a plain-words summary and a confirm token bound to it (the same
/// <see cref="McpConfirmTokens"/>: 2 minutes, once, only for that change by that key); the second makes exactly that change through
/// <see cref="RuleMechanicsAdmin"/>, on the revision the summary was made on, so a change made meanwhile refuses it. Any admin key may do everything, Live
/// included (decision 7). The service writes every applied change to the change log with the key's label; a refused second call is written here.
/// </summary>
public sealed class McpRuleMechanicWrites(RuleMechanicsAdmin rules, McpConfirmTokens tokens, McpChangeLog history, ILogger<McpRuleMechanicWrites>? logger = null)
{
    private sealed record Pending(string Revision, IReadOnlyList<string> Lines, Func<string, GameSettingsActor, RuleMechanicResult> Apply);

    /// <param name="caller">Who calls; a write needs the admin level.</param>
    /// <param name="tool">The tool's name: part of what the token is bound to, and the name the change log gives the change.</param>
    /// <param name="arguments">The tool's arguments but the token, written the same way every time, as the token is bound to them.</param>
    /// <param name="confirm">The token of the first call, or null for the first call.</param>
    /// <param name="plan">Works the change out; it reads the service, it never changes anything.</param>
    public CallToolResult Run(McpAccess? caller, string tool, object arguments, string? confirm, Func<RuleMechanicsAdmin, RuleMechanicPlan> plan)
    {
        if (caller is not { IsAdmin: true }) return McpResults.Error(McpResults.NeedsAdmin);
        var fingerprint = McpConfirmTokens.Fingerprint(caller.Identity, tool, JsonSerializer.Serialize(arguments, McpResults.Json));
        return string.IsNullOrWhiteSpace(confirm) ? Propose(tool, fingerprint, plan) : Apply(caller, tool, fingerprint, confirm);
    }

    private CallToolResult Propose(string tool, string fingerprint, Func<RuleMechanicsAdmin, RuleMechanicPlan> plan)
    {
        var revision = rules.Revision;
        var planned = plan(rules);
        if (planned.Error is not null)
            return McpResults.Error(planned.Error.EndsWith("Nothing was changed.", StringComparison.Ordinal) ? planned.Error : planned.Error + " Nothing was changed.");
        if (planned.Apply is null || planned.Lines.Count == 0)
            return McpResults.Ok(new { status = "unchanged", summary = new[] { "Nothing would change: it is already so." } });
        var token = tokens.Issue(fingerprint, new Pending(revision, planned.Lines, planned.Apply));
        return McpResults.Ok(new
        {
            status = "needs_confirmation",
            summary = planned.Lines,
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
        if (redeemed.Payload is not Pending pending) return McpResults.Error($"That confirm token is not for this kind of change. Nothing was changed. Call {tool} again without confirm.");
        var actor = new GameSettingsActor(GameSettingsChannels.Mcp, caller.KeyId);
        var result = pending.Apply(pending.Revision, actor);
        if (result.Outcome != RuleMechanicOutcome.Done)
        {
            var refusal = Refusal(result, tool);
            history.RecordSettings(actor.Channel, actor.Label, tool, pending.Lines, applied: false, refusal, pending.Revision, null);
            logger?.LogInformation("MCP rule mechanic change by the key {KeyId} with {Tool} refused: {Outcome}", caller.KeyId, tool, result.Outcome);
            return McpResults.Error(refusal);
        }
        return McpResults.Ok(new
        {
            status = "applied",
            summary = result.Changes.Count > 0 ? result.Changes : pending.Lines,
            rule = result.Rule,
            revision = result.Revision ?? rules.Revision,
            note = "The game servers pick the new rules up with the revision, within a few seconds.",
        });
    }

    /// <summary>What the service answered, in plain words.</summary>
    internal static string Refusal(RuleMechanicResult result, string tool) => result.Outcome switch
    {
        RuleMechanicOutcome.Invalid => $"The rule was refused: {string.Join(" ", result.Reasons)} Nothing was changed.",
        RuleMechanicOutcome.Stale => $"{string.Join(" ", result.Reasons)} Nothing was changed.",
        RuleMechanicOutcome.RevisionChanged => $"The gameplay config changed since this change was proposed, so nothing was applied. Call {tool} again without confirm to see the change against the config as it is now.",
        _ => "The rule is gone. Nothing was changed.",
    };
}
