using System.Text.Json;
using Library.Commons.Game.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// The conditions of an achievement beyond its one stat and threshold, in <c>achievement_conditions</c> (docs/ACHIEVEMENTS.md, Combined achievements). The table comes
/// with the migration <c>AchievementConditions</c>; until it is applied the callers do not touch it, and the achievements are read, saved and unlocked as before, so
/// a manager that has this code runs on a database that does not have it yet. Only a combined achievement cannot exist before that (it is refused on save, and the
/// combined defaults are not put in the table).
/// </summary>
public static class AchievementConditions
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What an unreadable list of conditions is read as: one that nobody reaches, so a damaged row never makes an achievement easier.</summary>
    private static readonly AchievementCondition Unreachable = new("", long.MaxValue);

    private sealed record Stored(string Stat, long Threshold);

    /// <summary>Whether the table is there. A query that fails outside a transaction leaves the connection usable.</summary>
    public static bool TableExists(SnakeDbContext context)
    {
        try
        {
            _ = context.AchievementConditions.AsNoTracking().OrderBy(row => row.AchievementId).Take(0).ToList();
            return true;
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            return false;
        }
    }

    /// <summary>The scope and the other conditions of every achievement that has them, by id. The table must be there (<see cref="TableExists"/>).</summary>
    public static Dictionary<string, (string Scope, IReadOnlyList<AchievementCondition> Also)> Read(SnakeDbContext context)
        => context.AchievementConditions.AsNoTracking().ToList()
            .ToDictionary(row => row.AchievementId, row => (AchievementScopes.IsKnown(row.Scope) ? row.Scope : AchievementScopes.OneLife, Parse(row.Also)), StringComparer.Ordinal);

    /// <summary>Makes the row of the achievement say what it asks for, or takes the row away when it is one stat over all lives. The table must be there.</summary>
    public static void Write(SnakeDbContext context, string id, string scope, IReadOnlyList<AchievementCondition>? also)
    {
        var existing = context.AchievementConditions.SingleOrDefault(row => row.AchievementId == id);
        if (also is not { Count: > 0 } && scope == AchievementScopes.Lifetime)
        {
            if (existing is not null) context.AchievementConditions.Remove(existing);
            return;
        }
        if (existing is null) context.AchievementConditions.Add(existing = new AchievementConditionRow { AchievementId = id });
        existing.Scope = scope;
        existing.Also = JsonSerializer.Serialize((also ?? []).Select(condition => new Stored(condition.Stat, condition.Threshold)), Json);
    }

    private static IReadOnlyList<AchievementCondition> Parse(string json)
    {
        try
        {
            return (JsonSerializer.Deserialize<List<Stored>>(json, Json) ?? []).Select(stored => new AchievementCondition(stored.Stat, stored.Threshold)).ToList();
        }
        catch (JsonException)
        {
            return [Unreachable];
        }
    }
}
