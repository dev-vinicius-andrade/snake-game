using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// The gameplay config in the database tables (perks, prizes, world events, the boss, room lifetimes, and the settings groups in <c>gameplay_sections</c>: see
/// docs/DATABASE.md). The config in force is kept in memory and looked at again when <see cref="RefreshEvery"/> has passed, by its revision only, so a change
/// made on another manager (or by hand in the tables, with a new revision) reaches this one soon. A save checks the config as the file store does, then replaces
/// every row in one transaction. An empty database is filled from the seed (the old gameplay file, when there is one) or the defaults.
/// <para>
/// Reading <see cref="Current"/> takes no lock and, once a config was read, never waits for another caller: the config kept is answered at once, and the one
/// caller that finds the time up looks at the database itself (the others go on with what is kept meanwhile). When the database does not answer, what is kept
/// stays in use and each next look waits twice as long, up to <see cref="MostBetweenTries"/>. A change is worked out and checked before the lock of the writers
/// is taken; only the save on the expected revision (compared in the database, in the save's transaction) happens under it.
/// </para>
/// </summary>
public sealed class EfGameplayConfigStore(IDbContextFactory<SnakeDbContext> factory, TimeProvider time, Func<GameplayConfig>? seed = null, ILogger? logger = null)
    : IGameplayConfigStore
{
    /// <summary>How long what was read stays in use before the revision in the database is looked at again.</summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(5);

    /// <summary>The longest wait between two looks at a database that does not answer.</summary>
    public static readonly TimeSpan MostBetweenTries = TimeSpan.FromMinutes(1);

    /// <summary>The most times <see cref="RefreshEvery"/> is doubled: far past <see cref="MostBetweenTries"/>, and no overflow.</summary>
    private const int MostDoublings = 16;

    private readonly object _writeLock = new();
    private readonly object _firstReadLock = new();
    private volatile GameplayDocument? _current;
    private volatile Exception? _firstReadFailure;

    /// <summary>When the database is looked at next, in UTC ticks.</summary>
    private long _lookAt;

    /// <summary>The looks in a row that the database did not answer.</summary>
    private int _failures;

    /// <summary>1 while a caller of <see cref="Current"/> looks at the database.</summary>
    private int _looking;

    public GameplayDocument Current
    {
        get
        {
            var current = _current;
            if (current is null) return FirstRead();
            if (time.GetUtcNow().UtcTicks < Volatile.Read(ref _lookAt) || Interlocked.CompareExchange(ref _looking, 1, 0) != 0) return current;
            try
            {
                return Look() ?? current;
            }
            finally
            {
                Volatile.Write(ref _looking, 0);
            }
        }
    }

    public GameplayDocument Update(GameplayConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var complete = GameplayConfigStore.Prepare(config);
        lock (_writeLock)
        {
            var document = new GameplayDocument(NewRevision(), complete);
            Save(document, expectedRevision: null);
            Publish(document);
            return document;
        }
    }

    /// <summary>
    /// Reads the revision in the database before comparing (another manager may have saved), and saves only if the row of the revision still holds the expected
    /// one when the transaction changes it: a writer that lost the race changes nothing. The change is worked out and the changed config checked before the lock
    /// is taken, so neither readers nor other writers wait for them; when the revision moved on meanwhile, what was worked out is dropped and null is answered.
    /// </summary>
    public GameplayDocument? UpdateIf(string expectedRevision, Func<GameplayConfig, GameplayConfig?> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var current = ReadNow();
        if (current.Revision != expectedRevision) return null;
        var changed = change(current.Config);
        if (changed is null) return current;
        var document = new GameplayDocument(NewRevision(), GameplayConfigStore.Prepare(changed));
        lock (_writeLock)
        {
            if (Save(document, expectedRevision))
            {
                Publish(document);
                return document;
            }
        }
        ReadNow();
        return null;
    }

    /// <summary>
    /// The first read, which the callers wait for since there is nothing to answer before it. After one that failed, the next try waits
    /// <see cref="RefreshEvery"/>: meanwhile a caller is refused at once.
    /// </summary>
    private GameplayDocument FirstRead()
    {
        lock (_firstReadLock)
        {
            if (_current is { } current) return current;
            if (_firstReadFailure is { } failure && time.GetUtcNow().UtcTicks < Volatile.Read(ref _lookAt))
                throw new InvalidOperationException("The gameplay config could not be read from the database yet; trying again soon.", failure);
            try
            {
                var read = ReadNow();
                _firstReadFailure = null;
                return read;
            }
            catch (Exception exception)
            {
                _firstReadFailure = exception;
                Volatile.Write(ref _lookAt, (time.GetUtcNow() + RefreshEvery).UtcTicks);
                throw;
            }
        }
    }

    /// <summary>One look at the database: the config in force when it answered; null, what is kept staying in use, when it did not.</summary>
    private GameplayDocument? Look()
    {
        try
        {
            var read = ReadNow();
            if (Interlocked.Exchange(ref _failures, 0) > 0) logger?.LogInformation("The gameplay config can be read from the database again");
            return read;
        }
        catch (Exception exception)
        {
            var failures = Interlocked.Increment(ref _failures);
            var wait = TimeSpan.FromTicks(Math.Min(MostBetweenTries.Ticks, RefreshEvery.Ticks << Math.Min(failures, MostDoublings)));
            Volatile.Write(ref _lookAt, (time.GetUtcNow() + wait).UtcTicks);
            if (failures == 1)
                logger?.LogWarning(exception, "The gameplay config could not be read from the database; the one read before stays in use, next try in {Wait}", wait);
            return null;
        }
    }

    /// <summary>
    /// The config in force in the database now, which becomes the one kept, unless a save of this store replaced the kept one while it was read: then the saved
    /// one, which is the newer, stays and is answered. Waits for the database; takes no lock.
    /// </summary>
    private GameplayDocument ReadNow()
    {
        var known = _current;
        var read = Fresh(known);
        var kept = read;
        if (!ReferenceEquals(read, known))
        {
            var was = Interlocked.CompareExchange(ref _current, read, known);
            if (!ReferenceEquals(was, known)) kept = was!;
        }
        Volatile.Write(ref _lookAt, (time.GetUtcNow() + RefreshEvery).UtcTicks);
        return kept;
    }

    /// <summary>A config this store saved becomes the one kept.</summary>
    private void Publish(GameplayDocument document)
    {
        _current = document;
        Volatile.Write(ref _lookAt, (time.GetUtcNow() + RefreshEvery).UtcTicks);
    }

    /// <summary>What the database holds: <paramref name="known"/> itself while its revision is still the one in force.</summary>
    private GameplayDocument Fresh(GameplayDocument? known)
    {
        using var context = factory.CreateDbContext();
        var revision = GameplayConfigMapper.ReadRevision(context);
        if (revision is null) return SeedAndRead();
        if (known is not null && known.Revision == revision) return known;
        return WithOwnTables(context, GameplayConfigMapper.Read(context)) ?? SeedAndRead();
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
