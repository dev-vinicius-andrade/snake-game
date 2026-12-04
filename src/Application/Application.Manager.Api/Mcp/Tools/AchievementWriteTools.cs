using System.ComponentModel;
using Application.Manager.Api.Accounts;
using Library.Commons.Game.Domain.Entities;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>One thing an achievement asks for, as the tool takes it.</summary>
public sealed record AchievementConditionInput(
    [property: Description("The stat, by the key the achievements tool shows (kills, foods, longestLife, lightningHits, bestScore...).")] string Stat,
    [property: Description("The achievement asks for the stat to be at least this, from 1.")] long Threshold);

/// <summary>
/// Makes and changes achievements (docs/ACHIEVEMENTS.md), conditions included, through <see cref="AchievementAdmin"/> and <see cref="AchievementRules"/>, the path and
/// the rules of the admin page. It takes two calls; see <see cref="McpAchievementWrites"/>. The achievements the game ships are rows an administrator may change here too;
/// one that somebody unlocked cannot be removed from here (nothing here removes).
/// </summary>
[McpServerToolType]
[McpWriteTools]
public sealed class AchievementWriteTools(McpAchievementWrites writes, IHttpContextAccessor http)
{
    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = "save_achievement", Destructive = false, Idempotent = true, ReadOnly = false, OpenWorld = false)]
    [Description("Makes an achievement, or changes the one with this id. It asks for one or more conditions, up to 4, and ALL of them must hold: a stat at least a number "
                 + "(read the achievements tool for what exists). The scope is 'lifetime' (the conditions are checked against the totals of the account over all its lives) or "
                 + "'oneLife' (every condition must be met in the SAME single life, checked when the life ends; games and deaths cannot be used there). A unique achievement cannot "
                 + "be combined nor be of one life. A unique achievement on a maximum (bestScore, longestLife...) may be a title: it belongs to whoever holds the record and passes on when "
                 + "the record is beaten. For a change, give only what changes: a field left out keeps its value; giving conditions replaces all of them. To make one, give "
                 + "at least the id, an icon and the conditions, and its names. It follows the rules of the admin page, and says in plain words what is wrong. " + McpDescriptions.TwoCalls + " The names and descriptions are typed text: " + McpDescriptions.Data)]
    public CallToolResult SaveAchievement(
        [Description("The id: lower case letters, digits and dashes, 2 to 40 long (storm-warrior). Fixed once made.")] string id,
        [Description("Everything it asks for, all of it, in order: [{\"stat\":\"kills\",\"threshold\":5},{\"stat\":\"longestLife\",\"threshold\":600}]. Replaces the conditions it has.")]
        IReadOnlyList<AchievementConditionInput>? conditions = null,
        [Description("lifetime (totals of the account, the default for a new one) or oneLife (all the conditions in the same single life).")] string? scope = null,
        [Description("A game icon (game-icons:trophy) or a Material Design icon (mdi-trophy). Needed for a new one.")] string? icon = null,
        [Description("common, uncommon, rare, epic, legendary or unique, by how hard it is (docs/ACHIEVEMENTS.md says how to choose). Left out: it keeps its tier, a new one is common.")] string? tier = null,
        [Description("false switches it off (nobody can unlock it, it is not listed; what was unlocked stays). true switches it on.")] bool? enabled = null,
        [Description("true makes a unique achievement on a maximum a title, held by whoever has the record; false makes it an ordinary one. Left out: it stays as it is "
                     + "(a new one is not a title). Refused for any other achievement, as on the admin page.")]
        bool? title = null,
        [Description("The English name, up to 40 letters.")] string? nameEn = null,
        [Description("The English line that says how to get it, up to 200 letters.")] string? descriptionEn = null,
        [Description("The Portuguese name, up to 40 letters.")] string? namePt = null,
        [Description("The Portuguese line that says how to get it, up to 200 letters.")] string? descriptionPt = null,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var wanted = (id ?? "").Trim();
        var given = conditions?.Select(condition => new AchievementCondition((condition?.Stat ?? "").Trim(), condition?.Threshold ?? 0)).ToList();
        var arguments = new
        {
            id = wanted,
            conditions = given?.Select(condition => new { condition.Stat, condition.Threshold }).ToList(),
            scope = scope?.Trim(),
            icon = icon?.Trim(),
            tier = tier?.Trim().ToLowerInvariant(),
            enabled,
            title,
            nameEn,
            descriptionEn,
            namePt,
            descriptionPt,
        };
        return writes.Run(Caller, "save_achievement", arguments, confirm, catalog =>
        {
            var current = catalog.All().FirstOrDefault(entry => string.Equals(entry.Id, wanted, StringComparison.Ordinal));
            if (current is null && (string.IsNullOrWhiteSpace(icon) || given is not { Count: > 0 }))
                return AchievementPlan.Refused($"There is no achievement '{wanted}' yet: to make it, give at least its icon and its conditions.");
            var texts = Texts(current, nameEn, descriptionEn, namePt, descriptionPt, out var textError);
            if (textError is not null) return AchievementPlan.Refused(textError);
            var edit = new AchievementEdit(wanted, string.IsNullOrWhiteSpace(icon) ? current?.Icon : icon.Trim(),
                given is { Count: > 0 } ? null : current?.Stat, given is { Count: > 0 } ? 0 : current?.Threshold ?? 0, enabled ?? current?.Enabled ?? true, texts,
                string.IsNullOrWhiteSpace(tier) ? current?.Tier : tier,
                title ?? current?.Title ?? false,
                string.IsNullOrWhiteSpace(scope) ? current?.Scope ?? AchievementScopes.Lifetime : scope,
                given is { Count: > 0 } ? given : current is null ? null : current.Conditions);
            var entry = AchievementAdmin.ToEntry(edit);
            if (AchievementRules.Validate(entry) is { } invalid) return AchievementPlan.Refused($"The achievement was refused: {AchievementRules.Explain(invalid)}");
            var lines = current is null ? Describe(entry) : Differences(current, entry);
            return new AchievementPlan(entry, current, lines, null);
        });
    }

    private static Dictionary<string, AchievementText>? Texts(AchievementEntry? current, string? nameEn, string? descriptionEn, string? namePt, string? descriptionPt, out string? error)
    {
        error = null;
        var texts = new Dictionary<string, AchievementText>(current?.Texts ?? new Dictionary<string, AchievementText>());
        foreach (var (locale, name, description) in new[] { ("en", nameEn, descriptionEn), ("pt", namePt, descriptionPt) })
        {
            if (name is null && description is null) continue;
            var keptName = name ?? (texts.TryGetValue(locale, out var existing) ? existing.Name : null);
            if (string.IsNullOrWhiteSpace(keptName))
            {
                error = $"A description in {locale} needs the name in {locale} too.";
                return null;
            }
            texts[locale] = new AchievementText(keptName.Trim(), (description ?? (texts.TryGetValue(locale, out var old) ? old.Description : "")).Trim());
        }
        return texts.Count == 0 && current?.Texts is null ? null : texts;
    }

    private static List<string> Describe(AchievementEntry entry)
    {
        var lines = new List<string>
        {
            $"Make the achievement '{entry.Id}'{NameOf(entry, "en")}: it asks for {AchievementAdmin.Describe(entry)}.",
            $"Tier {entry.EffectiveTier}, icon {entry.Icon}, {(entry.Enabled ? "on" : "off")}.",
        };
        if (entry.Title) lines.Add("It is a title that passes on to whoever beats the record.");
        if (entry.Texts is { Count: > 0 }) lines.Add("Texts: " + string.Join("; ", entry.Texts.OrderBy(text => text.Key).Select(text => $"{text.Key}: '{text.Value.Name}' - {text.Value.Description}")) + ".");
        else lines.Add("It has no texts yet: the site shows its id until they are given.");
        if (entry.Conditions.Count > 1 || entry.Scope == AchievementScopes.OneLife)
            lines.Add("A player who already did this in the past does not get it for it: it is checked from the next report of a life on.");
        return lines;
    }

    private static List<string> Differences(AchievementEntry old, AchievementEntry now)
    {
        var lines = new List<string>();
        if (!old.Conditions.SequenceEqual(now.Conditions) || old.Scope != now.Scope)
            lines.Add($"Achievement '{old.Id}': asks for {AchievementAdmin.Describe(old)}, from now on it asks for {AchievementAdmin.Describe(now)}.");
        if (old.EffectiveTier != now.EffectiveTier) lines.Add($"Achievement '{old.Id}': tier from {old.EffectiveTier} to {now.EffectiveTier}.");
        if (old.Icon != now.Icon) lines.Add($"Achievement '{old.Id}': icon from {old.Icon} to {now.Icon}.");
        if (old.Enabled != now.Enabled) lines.Add($"Achievement '{old.Id}': from {(old.Enabled ? "on" : "off")} to {(now.Enabled ? "on" : "off")}.");
        if (old.Title != now.Title) lines.Add($"Achievement '{old.Id}': title from {(old.Title ? "yes" : "no")} to {(now.Title ? "yes" : "no")}.");
        foreach (var locale in AchievementRules.Locales)
        {
            var before = old.Texts?.GetValueOrDefault(locale);
            var after = now.Texts?.GetValueOrDefault(locale);
            if (before?.Name != after?.Name) lines.Add($"Achievement '{old.Id}': {locale} name from '{before?.Name}' to '{after?.Name}'.");
            if (before?.Description != after?.Description) lines.Add($"Achievement '{old.Id}': {locale} description from '{before?.Description}' to '{after?.Description}'.");
        }
        if (lines.Count > 0 && (old.Conditions.Count != now.Conditions.Count || !old.Conditions.SequenceEqual(now.Conditions) || old.Scope != now.Scope))
            lines.Add("Nobody loses what they unlocked, and nobody gets it by this change alone: a player gets it at the next report of a life that meets it.");
        return lines;
    }

    private static string NameOf(AchievementEntry entry, string locale)
        => entry.Texts?.GetValueOrDefault(locale) is { } text ? $" ('{text.Name}')" : "";
}
