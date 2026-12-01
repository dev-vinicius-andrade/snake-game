using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Library.Commons.Game.Domain.Entities;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Mcp;

/// <summary>What an achievement write would make: the entry, the lines that say so, and the entry it replaces (null for a new one); or why it cannot be made.</summary>
public sealed record AchievementPlan(AchievementEntry? Entry, AchievementEntry? Before, IReadOnlyList<string> Lines, string? Error)
{
    public static AchievementPlan Refused(string error) => new(null, null, [], error);

    /// <summary>Nothing would change.</summary>
    public static AchievementPlan Nothing { get; } = new(null, null, [], null);
}

/// <summary>
/// The two calls of the achievement write of the MCP server (docs/MCP.md, docs/ACHIEVEMENTS.md), as <see cref="McpGameplayWrites"/> is for the gameplay config: the
/// first works the change out, checks it with <see cref="AchievementRules"/> (the rules of the admin page) and answers with a plain-words summary and a confirm token
/// bound to that change; the second saves exactly that entry through <see cref="AchievementAdmin.Save"/>, the path of the admin page, provided the achievement did not
/// change in between. Both calls end in <see cref="McpChangeLog"/> like every other write. The achievements are not part of the gameplay config, so the "revision" kept
/// in the history is a short fingerprint of the achievement before and after.
/// </summary>
public sealed class McpAchievementWrites(IAchievementCatalog catalog, McpConfirmTokens tokens, McpChangeLog history, ILogger<McpAchievementWrites> logger)
{
    private readonly object _applyLock = new();

    private sealed record Pending(string? Before, AchievementEntry Entry, IReadOnlyList<string> Lines);

    /// <param name="caller">Who calls; a write needs the admin level.</param>
    /// <param name="tool">The tool's name, part of what the token is bound to.</param>
    /// <param name="arguments">The tool's arguments but the token, as the token is bound to them.</param>
    /// <param name="confirm">The token of the first call, or null for the first call.</param>
    /// <param name="plan">Works the change out; it reads the catalog, it never changes anything.</param>
    public CallToolResult Run(McpAccess? caller, string tool, object arguments, string? confirm, Func<IAchievementCatalog, AchievementPlan> plan)
    {
        if (caller is not { IsAdmin: true }) return McpResults.Error(McpResults.NeedsAdmin);
        var fingerprint = McpConfirmTokens.Fingerprint(caller.Identity, tool, JsonSerializer.Serialize(arguments, McpResults.Json));
        return string.IsNullOrWhiteSpace(confirm) ? Propose(tool, fingerprint, plan) : Apply(caller, tool, fingerprint, confirm);
    }

    private CallToolResult Propose(string tool, string fingerprint, Func<IAchievementCatalog, AchievementPlan> plan)
    {
        if (!catalog.IsWritable) return McpResults.Error(AchievementRules.Explain(AchievementErrors.ReadOnly) + " Nothing was changed.");
        var planned = plan(catalog);
        if (planned.Error is not null) return McpResults.Error(planned.Error + " Nothing was changed.");
        if (planned.Entry is null || planned.Lines.Count == 0)
            return McpResults.Ok(new { status = "unchanged", summary = new[] { "Nothing would change: the achievement is already so." } });
        var token = tokens.Issue(fingerprint, new Pending(planned.Before is null ? null : Canonical(planned.Before), planned.Entry, planned.Lines));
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
        lock (_applyLock)
        {
            var current = catalog.All().FirstOrDefault(entry => string.Equals(entry.Id, pending.Entry.Id, StringComparison.Ordinal));
            var now = current is null ? null : Canonical(current);
            var before = Short(pending.Before);
            if (now != pending.Before)
            {
                var changed = $"The achievement '{pending.Entry.Id}' changed since this change was proposed, so nothing was applied. Call {tool} again without confirm to see the change against the achievement as it is now.";
                history.Record(caller, tool, pending.Lines, applied: false, changed, before, Short(now));
                return McpResults.Error(changed);
            }
            var saved = AchievementAdmin.Save(catalog, pending.Entry);
            if (!saved.Succeeded)
            {
                var refusal = $"The achievement was refused: {AchievementRules.Explain(saved.Error!)} Nothing was changed.";
                history.Record(caller, tool, pending.Lines, applied: false, refusal, before, before);
                return McpResults.Error(refusal);
            }
            var after = Short(Canonical(catalog.All().FirstOrDefault(entry => entry.Id == pending.Entry.Id) ?? pending.Entry));
            history.Record(caller, tool, pending.Lines, applied: true, null, before, after);
            logger.LogInformation("MCP achievement change by the {Level} key {KeyId} with {Tool}: {Summary}", caller.Level, caller.KeyId, tool, string.Join("; ", pending.Lines));
            return McpResults.Ok(new { status = "applied", summary = pending.Lines, note = "The site and the game servers see the change within a few seconds." });
        }
    }

    /// <summary>Everything that makes an achievement what it is, written the same way every time, to tell whether it changed.</summary>
    internal static string Canonical(AchievementEntry entry)
        => JsonSerializer.Serialize(new
        {
            entry.Id,
            entry.Icon,
            Conditions = entry.Conditions.Select(condition => new { condition.Stat, condition.Threshold }),
            entry.Scope,
            Tier = entry.EffectiveTier,
            Title = entry.Title && entry.IsUnique,
            entry.Enabled,
            Texts = (entry.Texts ?? new Dictionary<string, AchievementText>()).OrderBy(text => text.Key, StringComparer.Ordinal).Select(text => new { text.Key, text.Value.Name, text.Value.Description }),
        }, McpResults.Json);

    private static string? Short(string? canonical)
        => canonical is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))[..12].ToLowerInvariant();
}
