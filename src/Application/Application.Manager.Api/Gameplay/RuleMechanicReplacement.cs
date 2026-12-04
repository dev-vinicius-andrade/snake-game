using System.Text.Json;
using Domain.Game.Rules;

namespace Application.Manager.Api.Gameplay;

/// <summary>
/// The rule mechanics in force replaced by a whole new list (a game style, docs/GAME_STYLES.md), with the versions the server keeps (docs/RULE_MECHANICS.md):
/// a rule of the list that says the same as the stored one of its id keeps it, version and all; one that says something else replaces it with the next
/// version, as a save does; a rule with a new id starts at version 1; a stored rule the list does not hold is removed. The version a list carries is never
/// read. When nothing is added, removed or changed the list in force stays as it is (its order too), so a style applied twice changes nothing the second time.
/// </summary>
public sealed record RuleMechanicReplacement(List<RuleMechanicDefinition> Next, IReadOnlyList<string> Added, IReadOnlyList<string> Removed, IReadOnlyList<string> Changed)
{
    public bool Changes => Added.Count > 0 || Removed.Count > 0 || Changed.Count > 0;

    /// <summary>One line per rule, for the change log and a summary: <c>Rule mechanic 'giant-slayer' added.</c> (changed, removed).</summary>
    public IReadOnlyList<string> Lines =>
        Added.Select(id => Line(id, "added")).Concat(Changed.Select(id => Line(id, "changed"))).Concat(Removed.Select(id => Line(id, "removed"))).ToList();

    /// <summary>A line of <see cref="Lines"/>: rule ids are <c>[a-z0-9-]</c>, so a line never holds a setting key.</summary>
    public static string Line(string id, string what) => $"Rule mechanic '{id}' {what}.";

    public static RuleMechanicReplacement Of(IReadOnlyList<RuleMechanicDefinition> current, IReadOnlyList<RuleMechanicDefinition> wanted)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(wanted);
        var stored = current.Where(rule => rule is not null).GroupBy(rule => rule.Id ?? "", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var next = new List<RuleMechanicDefinition>();
        var added = new List<string>();
        var changed = new List<string>();
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in wanted)
        {
            if (rule is null) continue;
            var id = rule.Id ?? "";
            kept.Add(id);
            if (!stored.TryGetValue(id, out var existing))
            {
                next.Add(rule with { Version = RuleMechanicDefinition.CurrentVersion });
                added.Add(id);
            }
            else if (Same(existing, rule with { Id = existing.Id, Version = existing.Version }))
                next.Add(existing);
            else
            {
                next.Add(rule with { Id = existing.Id, Version = existing.Version + 1 });
                changed.Add(existing.Id);
            }
        }
        var removed = stored.Values.Where(rule => !kept.Contains(rule.Id ?? "")).Select(rule => rule.Id).ToList();
        var replacement = new RuleMechanicReplacement(next, added, removed, changed);
        return replacement.Changes ? replacement : replacement with { Next = current.ToList() };
    }

    private static bool Same(RuleMechanicDefinition left, RuleMechanicDefinition right)
        => JsonSerializer.Serialize(left, GameplayConfig.Json) == JsonSerializer.Serialize(right, GameplayConfig.Json);
}
