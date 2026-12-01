using Library.Commons.Game.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// Puts the achievements of the code in the <c>achievements</c> table that are not there yet. Nothing already in the table is touched: from then
/// on the table is the source, and an administrator may have changed it (docs/ACHIEVEMENTS.md). The one exception is an achievement the
/// game itself reworked (<see cref="Achievements.Reworks"/>): a row that is still exactly as the game first made it is brought to what the
/// game makes of it now, and those who held it for what it used to be lose it. Safe to run any number of times, on any number of manager
/// instances.
/// </summary>
public static class AchievementCatalog
{
    public static void Sync(
        IDbContextFactory<SnakeDbContext> factory, IReadOnlyList<AchievementDefinition> definitions, IReadOnlyList<AchievementRework>? reworks = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(definitions);
        using var context = factory.CreateDbContext();
        foreach (var rework in reworks ?? []) Apply(context, rework);
        var known = context.Achievements.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        var next = context.Achievements.Any() ? context.Achievements.Max(row => row.SortOrder) + 1 : 0;
        // A combined achievement (or one of a single life) is put in only where the table of its conditions is: without it, its row alone would be one stat over
        // all lives, an easier achievement than the game made. It is put in by a later start, once the migration AchievementConditions is applied.
        var conditionsThere = definitions.Any(definition => NeedsConditions(definition) && !known.Contains(definition.Id)) && AchievementConditions.TableExists(context);
        foreach (var definition in definitions.Where(definition => !known.Contains(definition.Id) && (conditionsThere || !NeedsConditions(definition))))
        {
            context.Achievements.Add(ToRow(definition, next++));
            // In the same save as the row, so no manager ever reads the row as an easier achievement than it is.
            if (NeedsConditions(definition)) AchievementConditions.Write(context, definition.Id, definition.Scope, definition.Also);
        }
        if (context.ChangeTracker.HasChanges())
            Save(context);
    }

    private static bool NeedsConditions(AchievementDefinition definition) => definition.IsCombined || definition.Scope != AchievementScopes.Lifetime;

    private static void Apply(SnakeDbContext context, AchievementRework rework)
    {
        var row = context.Achievements.FirstOrDefault(row => row.Id == rework.Was.Id);
        if (row is null || row.Stat != rework.Was.Stat || row.Threshold != rework.Was.Threshold || row.Title != rework.Was.Title) return;
        (row.Stat, row.Threshold, row.Title, row.Icon) = (rework.Is.Stat, rework.Is.Threshold, rework.Is.Title, rework.Is.Icon);
        context.UnlockedAchievements.RemoveRange(context.UnlockedAchievements.Where(unlock => unlock.AchievementId == rework.Was.Id));
    }

    internal static AchievementRow ToRow(AchievementDefinition definition, int order)
        // No tier is written: the row then has the one the game gives the id, also when the game changes it later.
        => new() { Id = definition.Id, Icon = definition.Icon, Stat = definition.Stat, Threshold = definition.Threshold, SortOrder = order, Title = definition.Title };

    private static void Save(SnakeDbContext context)
    {
        try
        {
            context.SaveChanges();
        }
        catch (DbUpdateException)
        {
            // Another instance added the same rows first: they are there now, which is all this needs.
        }
    }
}
