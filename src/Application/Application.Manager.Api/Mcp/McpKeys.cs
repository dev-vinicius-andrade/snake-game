using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Application.Manager.Api.Persistence;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// Every MCP key that works now (docs/MCP.md): the keys of the deploy settings (<see cref="McpKeyRing"/>, fixed at start) and the keys made on the admin page
/// (<see cref="McpKeyStore"/>, read from the database). The stored ones are kept in memory for at most <see cref="MaxAge"/>, so a key made or revoked on another
/// manager instance works or stops within that; the instance that made the change reads them again at once (<see cref="Invalidate"/>). Expiry is checked on
/// every request against the clock, never cached. When the stored keys cannot be read (no database, no table, the database down) none of them works and the keys
/// of the settings work as before; such a read is tried again after <see cref="RetryAfterFailure"/>.
/// </summary>
public sealed class McpKeys(McpKeyRing ring, McpKeyStore store, TimeProvider time)
{
    /// <summary>The longest a key revoked on another instance keeps working here.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(5);

    /// <summary>How long a failed read of the stored keys stands before it is tried again (none of them works meanwhile).</summary>
    public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(30);

    /// <summary>When a key was last let in is written at most this often per key.</summary>
    public static readonly TimeSpan TouchEvery = TimeSpan.FromMinutes(1);

    private readonly object _gate = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _touched = new();
    private volatile Snapshot? _snapshot;

    private sealed record StoredKey(Guid Id, byte[] Hash, McpAccess Access, DateTimeOffset? ExpiresAt, DateTimeOffset? LastUsedAt);

    private sealed record Snapshot(DateTimeOffset LoadedAt, McpKeyStoreState State, IReadOnlyList<StoredKey> Keys);

    /// <summary>The keys of the deploy settings.</summary>
    public McpKeyRing Settings => ring;

    /// <summary>Whether keys can be made on the page now, and why not.</summary>
    public McpKeyStoreState StoreState => Current().State;

    /// <summary>True when at least one key works: the endpoint answers; else it is 404, as if it did not exist.</summary>
    public bool IsOn => !ring.IsEmpty || ActiveStored().Any();

    /// <summary>How many keys of a level work now, from the settings and made on the page.</summary>
    public (int FromSettings, int Stored) CountOf(McpLevel level) => (ring.CountOf(level), ActiveStored().Count(key => key.Access.Level == level));

    /// <summary>Forgets the stored keys read, so the next request reads them again: called by the instance that made or revoked one.</summary>
    public void Invalidate() => _snapshot = null;

    /// <summary>
    /// The access the key gives, or null. The hash of the key is compared in constant time against every key of the settings and every stored key that has
    /// not expired, whatever matched before.
    /// </summary>
    public McpAccess? Match(string? provided)
    {
        if (string.IsNullOrEmpty(provided)) return null;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        McpAccess? found = null;
        foreach (var (keyHash, access) in ring.Entries)
        {
            var same = CryptographicOperations.FixedTimeEquals(keyHash, hash);
            if (same && found is null) found = access;
        }
        StoredKey? stored = null;
        foreach (var key in ActiveStored())
        {
            var same = CryptographicOperations.FixedTimeEquals(key.Hash, hash);
            if (same && found is null)
            {
                found = key.Access;
                stored = key;
            }
        }
        if (stored is not null) Touch(stored);
        return found;
    }

    /// <summary>
    /// Whether the key <paramref name="access"/> came from still works, for what outlives one request (a <c>subscriptions/listen</c> stream): a key of the settings
    /// always (they are fixed at start), a key made on the page while it is neither revoked (as this instance knows it, within <see cref="MaxAge"/>) nor expired.
    /// </summary>
    public bool StillWorks(McpAccess access)
    {
        ArgumentNullException.ThrowIfNull(access);
        if (!access.Identity.StartsWith(StoredIdentity, StringComparison.Ordinal)) return ring.Accesses.Any(known => known.Identity == access.Identity);
        return ActiveStored().Any(key => key.Access.Identity == access.Identity);
    }

    private const string StoredIdentity = "stored:";

    private IEnumerable<StoredKey> ActiveStored()
    {
        var now = time.GetUtcNow();
        return Current().Keys.Where(key => key.ExpiresAt is not { } expires || expires > now);
    }

    private Snapshot Current()
    {
        var snapshot = _snapshot;
        if (Fresh(snapshot)) return snapshot!;
        lock (_gate)
        {
            snapshot = _snapshot;
            if (Fresh(snapshot)) return snapshot!;
            snapshot = Load();
            _snapshot = snapshot;
            return snapshot;
        }
    }

    private bool Fresh(Snapshot? snapshot)
    {
        if (snapshot is null) return false;
        var age = time.GetUtcNow() - snapshot.LoadedAt;
        var limit = snapshot.State is McpKeyStoreState.Available or McpKeyStoreState.NoDatabase ? MaxAge : RetryAfterFailure;
        return age >= TimeSpan.Zero && age < limit;
    }

    private Snapshot Load()
    {
        var now = time.GetUtcNow();
        var read = store.NotRevoked();
        var keys = new List<StoredKey>();
        foreach (var row in read.Rows)
        {
            if (row.RevokedAt is not null || McpKeyLevels.Parse(row.Level) is not { } level) continue;
            byte[] hash;
            try
            {
                hash = Convert.FromHexString(row.Hash);
            }
            catch (FormatException)
            {
                continue;
            }
            if (hash.Length != SHA256.HashSizeInBytes) continue;
            // Only an admin-level key the owner made speaks for the owner: the mark on a read key means nothing.
            var access = new McpAccess(level, row.Label) { Identity = StoredIdentity + row.Id.ToString("N"), IsOwner = row.SpeaksForOwner && level == McpLevel.Admin };
            keys.Add(new StoredKey(row.Id, hash, access, row.ExpiresAt, row.LastUsedAt));
        }
        return new Snapshot(now, read.State, keys);
    }

    /// <summary>Writes when the key was let in, at most once per <see cref="TouchEvery"/> for each key on this instance.</summary>
    private void Touch(StoredKey key)
    {
        var now = time.GetUtcNow();
        var last = _touched.TryGetValue(key.Id, out var noted) ? noted : key.LastUsedAt ?? DateTimeOffset.MinValue;
        if (now - last < TouchEvery) return;
        _touched[key.Id] = now;
        store.Touch(key.Id, now);
    }
}

/// <summary>The levels as they are written: <c>read</c> and <c>admin</c>.</summary>
public static class McpKeyLevels
{
    public const string Read = "read";
    public const string Admin = "admin";

    public static string Of(McpLevel level) => level == McpLevel.Admin ? Admin : Read;

    public static McpLevel? Parse(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        Read => McpLevel.Read,
        Admin => McpLevel.Admin,
        _ => null,
    };
}
