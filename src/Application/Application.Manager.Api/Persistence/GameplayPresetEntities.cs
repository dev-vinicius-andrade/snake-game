using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// One preset of the game settings (docs/GAME_SETTINGS.md) in <c>gameplay_presets</c>: its name, the values by key as one JSON object, who saved it (the change
/// log's words: <c>owner</c>, <c>admin</c> or an MCP key's label, never an account) and when.
/// </summary>
public sealed class GameplayPresetRow
{
    public string Name { get; set; } = "";

    /// <summary>The values by key (jsonb on Postgres).</summary>
    public string Json { get; set; } = "{}";

    public string CreatedBy { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>The table <c>gameplay_presets</c>.</summary>
internal static class GameplayPresetModel
{
    public static void Configure(ModelBuilder model)
        => model.Entity<GameplayPresetRow>(preset =>
        {
            preset.ToTable("gameplay_presets");
            preset.HasKey(row => row.Name);
            preset.Property(row => row.Name).HasMaxLength(GameplayPresetRules.MaxName);
            preset.Property(row => row.Json).HasColumnType("jsonb").IsRequired();
            preset.Property(row => row.CreatedBy).HasMaxLength(32).IsRequired();
        });
}

/// <summary>
/// The presets in <c>gameplay_presets</c>. A database without the table (the migration <c>GameplayPresets</c> not applied yet) lists none and saves none, saying
/// why in <see cref="Unavailable"/>; the rest of the manager is not affected. Names are compared without regard to case, in memory (there are at most
/// <see cref="GameplayPresetRules.MaxPresets"/>).
/// </summary>
public sealed class EfGameplayPresetStore(IDbContextFactory<SnakeDbContext> factory, ILogger<EfGameplayPresetStore>? logger = null) : IGameplayPresetStore
{
    public const string NoTable = "Presets are not kept yet: the database needs the migration GameplayPresets first.";

    public string? Unavailable
    {
        get
        {
            using var context = factory.CreateDbContext();
            return TableExists(context) ? null : NoTable;
        }
    }

    public IReadOnlyList<GameplayPreset> List()
    {
        using var context = factory.CreateDbContext();
        if (!TableExists(context)) return [];
        return context.GameplayPresets.AsNoTracking().ToList().Select(FromRow).OfType<GameplayPreset>()
            .OrderBy(preset => preset.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public GameplayPreset? Get(string name) => List().FirstOrDefault(preset => string.Equals(preset.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public PresetSaveStatus Save(GameplayPreset preset, bool replace)
    {
        ArgumentNullException.ThrowIfNull(preset);
        using var context = factory.CreateDbContext();
        if (!TableExists(context)) return PresetSaveStatus.NotKept;
        using var transaction = context.Database.BeginTransaction();
        var names = context.GameplayPresets.Select(row => row.Name).ToList();
        var same = names.Where(name => string.Equals(name, preset.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (same.Count > 0 && !replace) return PresetSaveStatus.Exists;
        if (same.Count == 0 && names.Count >= GameplayPresetRules.MaxPresets) return PresetSaveStatus.Full;
        context.GameplayPresets.Where(row => same.Contains(row.Name)).ExecuteDelete();
        context.GameplayPresets.Add(new GameplayPresetRow
        {
            Name = preset.Name,
            Json = JsonSerializer.Serialize(preset.Values),
            CreatedBy = preset.CreatedBy.Length <= 32 ? preset.CreatedBy : preset.CreatedBy[..32],
            CreatedAt = preset.CreatedAt,
        });
        try
        {
            context.SaveChanges();
            transaction.Commit();
            return PresetSaveStatus.Saved;
        }
        catch (DbUpdateException)
        {
            // Another manager saved one of that name meanwhile.
            return PresetSaveStatus.Exists;
        }
    }

    public bool Delete(string name)
    {
        using var context = factory.CreateDbContext();
        if (!TableExists(context)) return false;
        var names = context.GameplayPresets.Select(row => row.Name).ToList()
            .Where(stored => string.Equals(stored, name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return names.Count > 0 && context.GameplayPresets.Where(row => names.Contains(row.Name)).ExecuteDelete() > 0;
    }

    private GameplayPreset? FromRow(GameplayPresetRow row)
    {
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(row.Json) ?? [];
            return new GameplayPreset(row.Name, values, row.CreatedBy, row.CreatedAt);
        }
        catch (JsonException)
        {
            logger?.LogWarning("The preset {Name} is not readable JSON and is left out", row.Name);
            return null;
        }
    }

    /// <summary>Whether the table is there. A query that fails outside a transaction leaves the connection usable.</summary>
    private static bool TableExists(SnakeDbContext context)
    {
        try
        {
            _ = context.GameplayPresets.AsNoTracking().OrderBy(row => row.Name).Take(0).ToList();
            return true;
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            return false;
        }
    }
}
