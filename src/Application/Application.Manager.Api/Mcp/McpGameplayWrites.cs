using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Mcp;

/// <summary>What a write would make of the gameplay config, and the lines that say so; or why it cannot be made.</summary>
public sealed record GameplayPlan(GameplayConfig? Config, IReadOnlyList<string> Lines, string? Error)
{
    public static GameplayPlan Refused(string error) => new(null, [], error);

    public static GameplayPlan Of(GameplayConfig config, IEnumerable<string> lines) => new(config, lines.ToList(), null);
}

/// <summary>
/// The two calls of every gameplay write of the MCP server (docs/MCP.md). The first works out the change, runs it through the manager's own validation
/// (<see cref="GameplayConfigStore.Prepare"/>, the same <c>EnsureValid</c> the admin page's save goes through) and answers with a plain-words summary and a
/// confirm token bound to that change; nothing is saved. The second, with the token, saves exactly the config that was described, through
/// <see cref="IGameplayConfigStore.UpdateIf"/> on the revision it was worked out on (compared where the save happens), so it is refused when the config
/// changed in between; the settings groups and rule mechanics stay as stored. Every applied write is logged with the
/// key level and label, what changed and the revisions; never a key or a token.
/// </summary>
public sealed class McpGameplayWrites(IGameplayConfigStore store, McpConfirmTokens tokens, McpChangeLog history, ILogger<McpGameplayWrites> logger)
{
    private readonly object _applyLock = new();

    private sealed record Pending(string Revision, GameplayConfig Config, IReadOnlyList<string> Lines);

    /// <param name="caller">Who calls; a write needs the admin level.</param>
    /// <param name="tool">The tool's name, part of what the token is bound to.</param>
    /// <param name="arguments">The tool's arguments but the token, as the token is bound to them.</param>
    /// <param name="confirm">The token of the first call, or null for the first call.</param>
    /// <param name="plan">Works the change out of the config in force.</param>
    public CallToolResult Run(McpAccess? caller, string tool, object arguments, string? confirm, Func<GameplayConfig, GameplayPlan> plan)
    {
        if (caller is not { IsAdmin: true }) return McpResults.Error(McpResults.NeedsAdmin);
        var fingerprint = McpConfirmTokens.Fingerprint(caller.Identity, tool, JsonSerializer.Serialize(arguments, McpResults.Json));
        return string.IsNullOrWhiteSpace(confirm) ? Propose(tool, fingerprint, plan) : Apply(caller, tool, fingerprint, confirm);
    }

    private CallToolResult Propose(string tool, string fingerprint, Func<GameplayConfig, GameplayPlan> plan)
    {
        var current = store.Current;
        GameplayPlan planned;
        try
        {
            planned = plan(current.Config);
        }
        catch (ArgumentException exception)
        {
            return McpResults.Error(Refusal(exception));
        }
        if (planned.Error is not null || planned.Config is null) return McpResults.Error(planned.Error + " Nothing was changed.");
        if (planned.Lines.Count == 0) return McpResults.Ok(new { status = "unchanged", summary = new[] { "Nothing would change: every setting already has that value." } });
        try
        {
            GameplayConfigStore.Prepare(planned.Config);
        }
        catch (ArgumentException exception)
        {
            return McpResults.Error(Refusal(exception));
        }
        var token = tokens.Issue(fingerprint, new Pending(current.Revision, planned.Config, planned.Lines));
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
        var pending = (Pending)redeemed.Payload!;
        GameplayDocument? saved;
        lock (_applyLock)
        {
            try
            {
                // Saved only while the config is still at the revision the change was worked out on, compared where the save happens, so nothing saved in
                // between (through any channel) is put back. The settings groups and the rule mechanics are never changed here: they are kept as stored.
                saved = store.UpdateIf(pending.Revision, stored => GameplaySections.Keep(pending.Config, stored, GameplaySections.Stored));
            }
            catch (ArgumentException exception)
            {
                var refusal = Refusal(exception);
                history.Record(caller, tool, pending.Lines, applied: false, refusal, pending.Revision, null);
                return McpResults.Error(refusal);
            }
            if (saved is null)
            {
                var changed = $"The gameplay config changed since this change was proposed, so nothing was applied. Call {tool} again without confirm to see the change against the config as it is now.";
                history.Record(caller, tool, pending.Lines, applied: false, changed, pending.Revision, null);
                return McpResults.Error(changed);
            }
        }
        history.Record(caller, tool, pending.Lines, applied: true, null, pending.Revision, saved.Revision);
        logger.LogInformation("MCP gameplay change by the {Level} key {KeyId} with {Tool}: {Summary}; revision {OldRevision} to {NewRevision}",
            caller.Level, caller.KeyId, tool, string.Join("; ", pending.Lines), pending.Revision, saved.Revision);
        return McpResults.Ok(new { status = "applied", summary = pending.Lines, revision = saved.Revision, note = "The game servers pick the new config up within a few seconds." });
    }

    /// <summary>The validation's own words, without the parameter name and value .NET adds to them.</summary>
    internal static string Refusal(ArgumentException exception)
    {
        var message = exception.Message;
        var cut = message.IndexOf(" (Parameter '", StringComparison.Ordinal);
        if (cut >= 0) message = message[..cut];
        var line = message.IndexOfAny(['\r', '\n']);
        if (line >= 0) message = message[..line];
        message = message.Trim();
        if (!message.EndsWith('.')) message += ".";
        return $"The change was refused: {message} Nothing was changed.";
    }
}
