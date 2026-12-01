using System.Data.Common;
using Application.Manager.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Mcp;

/// <summary>Whether keys made on the admin page can be kept: yes, no database, no table yet (the migration), or the database could not be read.</summary>
public enum McpKeyStoreState
{
    Available,
    NoDatabase,
    NoTable,
    Unreadable,
}

/// <summary>What a read of the stored keys gave: the rows, or why there are none.</summary>
public sealed record McpKeyRead(McpKeyStoreState State, IReadOnlyList<McpKeyRow> Rows)
{
    public bool Available => State == McpKeyStoreState.Available;
}

/// <summary>
/// The MCP keys made on the admin page, in <c>mcp_keys</c> (docs/MCP.md). Never throws: without a database, or without the table (the migration <c>McpKeys</c> not
/// applied yet), or when the database cannot be read, it says so and the manager carries on with the keys of the deploy settings only.
/// </summary>
public sealed class McpKeyStore(IDbContextFactory<SnakeDbContext>? factory, ILogger<McpKeyStore>? logger = null)
{
    public const string NoDatabaseNote = "No database is configured, so MCP keys cannot be made on this page: only the keys of the deploy settings work.";
    public const string NoTableNote = "The table of MCP keys is not there yet (the McpKeys migration is not applied), so keys cannot be made on this page yet: only the keys of the deploy settings work.";
    public const string UnreadableNote = "The database could not be read, so the keys made on this page are not working right now: only the keys of the deploy settings work.";

    private McpKeyStoreState _lastState = McpKeyStoreState.Available;

    public bool HasDatabase => factory is not null;

    public static string? NoteOf(McpKeyStoreState state) => state switch
    {
        McpKeyStoreState.NoDatabase => NoDatabaseNote,
        McpKeyStoreState.NoTable => NoTableNote,
        McpKeyStoreState.Unreadable => UnreadableNote,
        _ => null,
    };

    /// <summary>The keys that are not revoked (expired ones included: the caller knows the time).</summary>
    public McpKeyRead NotRevoked() => Read(keys => keys.Where(row => row.RevokedAt == null).ToList());

    /// <summary>Every key, for the list of the admin page: all that are not revoked, and the newest <paramref name="revoked"/> revoked ones.</summary>
    public McpKeyRead ForList(int revoked) => Read(keys =>
    {
        var open = keys.Where(row => row.RevokedAt == null).ToList();
        // Ordered in memory: SQLite (the tests) cannot order by a DateTimeOffset.
        var closed = keys.Where(row => row.RevokedAt != null).ToList().OrderByDescending(row => row.RevokedAt).Take(revoked);
        return open.Concat(closed).OrderByDescending(row => row.CreatedAt).ToList();
    });

    public McpKeyRead One(Guid id) => Read(keys => keys.Where(row => row.Id == id).ToList());

    /// <summary>Adds a key. False when it could not be written.</summary>
    public bool Add(McpKeyRow row)
    {
        if (factory is null) return false;
        try
        {
            using var context = factory.CreateDbContext();
            context.McpKeys.Add(row);
            context.SaveChanges();
            return true;
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or DbException)
        {
            logger?.LogWarning("An MCP key could not be stored ({Reason})", exception.GetType().Name);
            return false;
        }
    }

    /// <summary>Revokes the key at <paramref name="at"/> if it is not already. True when this call revoked it.</summary>
    public bool Revoke(Guid id, DateTimeOffset at)
    {
        if (factory is null) return false;
        try
        {
            using var context = factory.CreateDbContext();
            return context.McpKeys.Where(row => row.Id == id && row.RevokedAt == null).ExecuteUpdate(set => set.SetProperty(row => row.RevokedAt, at)) == 1;
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or DbException)
        {
            logger?.LogWarning("An MCP key could not be revoked ({Reason})", exception.GetType().Name);
            return false;
        }
    }

    /// <summary>Notes when the key was last let in. Quiet on failure: it is only for the list.</summary>
    public void Touch(Guid id, DateTimeOffset at)
    {
        if (factory is null) return;
        try
        {
            using var context = factory.CreateDbContext();
            context.McpKeys.Where(row => row.Id == id).ExecuteUpdate(set => set.SetProperty(row => row.LastUsedAt, at));
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or DbException)
        {
            logger?.LogDebug("When an MCP key was last used could not be written ({Reason})", exception.GetType().Name);
        }
    }

    private McpKeyRead Read(Func<IQueryable<McpKeyRow>, List<McpKeyRow>> query)
    {
        if (factory is null) return new McpKeyRead(McpKeyStoreState.NoDatabase, []);
        try
        {
            using var context = factory.CreateDbContext();
            var rows = query(context.McpKeys.AsNoTracking());
            Noted(McpKeyStoreState.Available, null);
            return new McpKeyRead(McpKeyStoreState.Available, rows);
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or DbException)
        {
            var state = IsMissingTable(exception) ? McpKeyStoreState.NoTable : McpKeyStoreState.Unreadable;
            Noted(state, exception.GetType().Name);
            return new McpKeyRead(state, []);
        }
    }

    /// <summary>Logs a change of state once, not on every read.</summary>
    private void Noted(McpKeyStoreState state, string? reason)
    {
        var before = _lastState;
        _lastState = state;
        if (before == state) return;
        if (state == McpKeyStoreState.Available) logger?.LogInformation("The MCP keys made on the admin page can be read again");
        else logger?.LogWarning("The MCP keys made on the admin page cannot be read ({State}, {Reason}); only the keys of the deploy settings work", state, reason);
    }

    /// <summary>Postgres says <c>42P01</c> (undefined table), SQLite "no such table".</summary>
    private static bool IsMissingTable(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException { SqlState: "42P01" }) return true;
            if (current is DbException && current.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
