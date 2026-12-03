using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// Moves the settings groups of a <see cref="GameplayConfig"/> and its rule mechanics (<see cref="GameplaySections.Stored"/>) to <c>gameplay_sections</c> and
/// back, one row per section as JSON. A section with no row, or a row that is not its JSON, reads as the defaults (no rule mechanics). A database without the
/// table (the migration <c>GameplaySections</c> not applied yet) reads as the defaults and saves the rest of the config as before; only a save whose sections
/// are not the defaults is refused there, with the reason.
/// </summary>
internal static class GameplaySectionMapper
{
    /// <summary>Whether the table is there. A query that fails outside a transaction leaves the connection usable.</summary>
    public static bool TableExists(SnakeDbContext context)
    {
        try
        {
            _ = context.GameplaySections.AsNoTracking().OrderBy(row => row.Name).Take(0).ToList();
            return true;
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            return false;
        }
    }

    /// <summary><paramref name="config"/> with every section as its row says, the defaults for a section with none (or with no table).</summary>
    public static GameplayConfig Read(SnakeDbContext context, GameplayConfig config)
    {
        if (!TableExists(context)) return config;
        var rows = context.GameplaySections.AsNoTracking().ToList().ToDictionary(row => row.Name, row => row.Json, StringComparer.Ordinal);
        return GameplaySections.Stored.Aggregate(config, (read, section) =>
            rows.TryGetValue(section.Name, out var json) && section.Deserialize(json) is { } value ? section.With(read, value) : read);
    }

    /// <summary>Whether every section of <paramref name="config"/> has its default values, so a database without the table loses nothing.</summary>
    public static bool AllDefaults(GameplayConfig config)
    {
        var defaults = new GameplayConfig();
        return GameplaySections.Stored.All(section => section.Serialize(config) == section.Serialize(defaults));
    }

    /// <summary>Replaces every row with the sections of <paramref name="config"/>, in a transaction the caller holds.</summary>
    public static void Replace(SnakeDbContext context, GameplayConfig config, DateTimeOffset now)
    {
        context.GameplaySections.ExecuteDelete();
        context.GameplaySections.AddRange(GameplaySections.Stored.Select(section => new GameplaySectionRow { Name = section.Name, Json = section.Serialize(config), UpdatedAt = now }));
    }
}
