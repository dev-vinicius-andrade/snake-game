using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// The gameplay config in the database tables (perks, prizes, world events, the boss, room lifetimes, and the settings groups in <c>gameplay_sections</c>: see
/// docs/DATABASE.md). The config in force is kept in memory and looked at again when <see cref="RefreshEvery"/> has passed, by its revision only, so a change
/// made on another manager (or by hand in the tables, with a new revision) reaches this one soon. A save checks the config as the file store does, then replaces
/// every row in one transaction. An empty database is filled from the seed (the old gameplay file, when there is one) or the defaults.
/// </summary>
public sealed class EfGameplayConfigStore(IDbContextFactory<SnakeDbContext> factory, TimeProvider time, Func<GameplayConfig>? seed = null, ILogger? logger = null)
    : IGameplayConfigStore
{
    /// <summary>How long what was read stays in use before the revision in the database is looked at again.</summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(5);

    private readonly object _lock = new();
    private GameplayDocument? _current;
    private DateTimeOffset _checkedAt;

    public GameplayDocument Current
    {
        get
        {
            lock (_lock)
            {
                if (_current is null || time.GetUtcNow() - _checkedAt >= RefreshEvery)
                    Refresh();
                return _current!;
            }
        }
    }

    public GameplayDocument Update(GameplayConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var complete = GameplayConfigStore.Prepare(config);
        lock (_lock)
        {
            var document = new GameplayDocument(NewRevision(), complete);
            Save(document, expectedRevision: null);
            _current = document;
            _checkedAt = time.GetUtcNow();
            return document;
        }
    }

    /// <summary>
    /// Reads the revision in the database before comparing (another manager may have saved), and saves only if the row of the revision still holds the expected
    /// one when the transaction changes it: a writer that lost the race changes nothing.
    /// </summary>
    public GameplayDocument? UpdateIf(string expectedRevision, Func<GameplayConfig, GameplayConfig?> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            Refresh();
            var current = _current!;
            if (current.Revision != expectedRevision) return null;
            var changed = change(current.Config);
            if (changed is null) return current;
            var document = new GameplayDocument(NewRevision(), GameplayConfigStore.Prepare(changed));
            if (!Save(document, expectedRevision))
            {
                Refresh();
                return null;
            }
            _current = document;
            _checkedAt = time.GetUtcNow();
            return document;
        }
    }

    private void Refresh()
    {
        using var context = factory.CreateDbContext();
        var revision = GameplayConfigMapper.ReadRevision(context);
        _checkedAt = time.GetUtcNow();
        if (revision is null)
            _current = SeedAndRead();
        else if (_current is null || _current.Revision != revision)
            _current = WithOwnTables(context, GameplayConfigMapper.Read(context)) ?? SeedAndRead();
    }

    /// <summary>
    /// The custom events and the settings groups are in tables of their own, which a database the migrations <c>CustomEvents</c> and <c>GameplaySections</c>
    /// have not reached lacks: then none, and the defaults.
    /// </summary>
    private static GameplayDocument? WithOwnTables(SnakeDbContext context, GameplayDocument? document)
        => document is null
            ? null
            : document with { Config = GameplaySectionMapper.Read(context, document.Config with { CustomEvents = CustomEventMapper.Read(context) }) };

    private GameplayDocument SeedAndRead()
    {
        var config = GameplayConfigStore.Prepare((seed ?? (() => GameplayConfig.Defaults))());
        var document = new GameplayDocument(NewRevision(), config);
        try
        {
            Save(document, expectedRevision: null);
            logger?.LogInformation("The gameplay config tables were empty and were filled in (revision {Revision})", document.Revision);
            return document;
        }
        catch (DbUpdateException)
        {
            // Another manager filled them first: use what it saved.
            using var context = factory.CreateDbContext();
            return WithOwnTables(context, GameplayConfigMapper.Read(context)) ?? throw new InvalidOperationException("The gameplay config could not be saved or read.");
        }
    }

    /// <summary>Replaces every row with <paramref name="document"/>. With an expected revision, false (and nothing saved) when the stored one is another.</summary>
    private bool Save(GameplayDocument document, string? expectedRevision)
    {
        using var context = factory.CreateDbContext();
        var customEvents = CustomEventMapper.TableExists(context);
        if (!customEvents && document.Config.CustomEvents is { Count: > 0 })
            throw new ArgumentException("Custom events cannot be saved yet: the database needs the migration CustomEvents first.");
        var sections = GameplaySectionMapper.TableExists(context);
        if (!sections && !GameplaySectionMapper.AllDefaults(document.Config))
            throw new ArgumentException("Game settings and rule mechanics cannot be saved yet: the database needs the migration GameplaySections first.");
        using var transaction = context.Database.BeginTransaction();
        // Taking the revision's row first locks it: a writer that read the same revision waits here, then finds it changed.
        if (expectedRevision is not null
            && context.GameplaySettings.Where(row => row.Revision == expectedRevision).ExecuteUpdate(row => row.SetProperty(settings => settings.Revision, document.Revision)) == 0)
        {
            transaction.Rollback();
            return false;
        }
        GameplayConfigMapper.Clear(context);
        GameplayConfigMapper.Add(context, document.Config, document.Revision, time.GetUtcNow());
        if (customEvents) CustomEventMapper.Replace(context, document.Config.CustomEvents ?? [], time.GetUtcNow());
        if (sections) GameplaySectionMapper.Replace(context, document.Config, time.GetUtcNow());
        context.SaveChanges();
        transaction.Commit();
        return true;
    }

    private static string NewRevision() => Guid.NewGuid().ToString("N");
}
