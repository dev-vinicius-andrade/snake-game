using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>What an administrator asks for when making or changing an achievement: the admin page's request, and the MCP tool's arguments, in one shape.</summary>
/// <param name="Stat">The stat of the first condition. Left out when <paramref name="Conditions"/> are given.</param>
/// <param name="Threshold">The threshold of the first condition.</param>
/// <param name="Conditions">Everything it asks for, when it is more than one thing or the first is to be given this way; then they are all of it, and the first replaces <paramref name="Stat"/> and <paramref name="Threshold"/>.</param>
/// <param name="Scope">lifetime or oneLife; left out, lifetime.</param>
public sealed record AchievementEdit(string Id, string? Icon, string? Stat, long Threshold, bool Enabled, IReadOnlyDictionary<string, AchievementText>? Texts,
    string? Tier, bool Title, string? Scope = null, IReadOnlyList<AchievementCondition>? Conditions = null);

/// <summary>What saving an achievement came to: its entry and the plain-words reason when it was refused.</summary>
public sealed record AchievementSaved(AchievementEntry Entry, AchievementChange? Change, string? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// Making and changing achievements (docs/ACHIEVEMENTS.md): the one path the admin page and the MCP tool both take, so what is accepted, refused and stored cannot
/// differ between them. It builds the entry, runs <see cref="AchievementRules"/> and saves it in the catalog.
/// </summary>
public static class AchievementAdmin
{
    /// <summary>The entry an edit asks for. Nothing is checked: <see cref="AchievementRules.Validate"/> does that.</summary>
    public static AchievementEntry ToEntry(AchievementEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var conditions = edit.Conditions is { Count: > 0 } given ? given : null;
        var first = conditions?[0] ?? new AchievementCondition(edit.Stat ?? "", edit.Threshold);
        return new AchievementEntry(
            edit.Id,
            edit.Icon ?? "",
            first.Stat ?? "",
            first.Threshold,
            edit.Enabled,
            edit.Texts?.ToDictionary(text => text.Key, text => new AchievementText((text.Value?.Name ?? "").Trim(), (text.Value?.Description ?? "").Trim())),
            string.IsNullOrWhiteSpace(edit.Tier) ? null : edit.Tier.Trim(),
            edit.Title,
            string.IsNullOrWhiteSpace(edit.Scope) ? AchievementScopes.Lifetime : edit.Scope.Trim(),
            conditions is { Count: > 1 } ? conditions.Skip(1).Select(condition => condition with { Stat = condition.Stat ?? "" }).ToList() : null);
    }

    /// <summary>Checks the entry with the rules and saves it. Nothing is saved when the rules refuse it.</summary>
    public static AchievementSaved Save(IAchievementCatalog catalog, AchievementEntry entry)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (AchievementRules.Validate(entry) is { } invalid) return new AchievementSaved(entry, null, invalid);
        return catalog.Save(entry) switch
        {
            AchievementChange.ReadOnly => new AchievementSaved(entry, AchievementChange.ReadOnly, AchievementErrors.ReadOnly),
            AchievementChange.NeedsMigration => new AchievementSaved(entry, AchievementChange.NeedsMigration, AchievementErrors.NeedsMigration),
            var change => new AchievementSaved(entry, change, null),
        };
    }

    /// <summary>The conditions of an entry in a line a person reads: <c>5 kills, 600 longestLife and 3 lightningHits, all in one life</c>.</summary>
    public static string Describe(AchievementEntry entry)
    {
        var parts = entry.Conditions.Select(condition => $"{condition.Stat} at least {condition.Threshold:N0}").ToList();
        var asked = parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
        return entry.Scope == AchievementScopes.OneLife ? $"{asked}, all in the same life" : parts.Count > 1 ? $"{asked}, over all lives" : asked;
    }
}
