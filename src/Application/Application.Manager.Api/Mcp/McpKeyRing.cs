using System.Security.Cryptography;
using System.Text;

namespace Application.Manager.Api.Mcp;

/// <summary>What an MCP key lets its holder do: read only, or read and change (docs/MCP.md).</summary>
public enum McpLevel
{
    Read,
    Admin,
}

/// <summary>
/// Who is calling: the level of the key and a label for the logs (<c>read-1</c>, <c>admin-2</c>: which key of its list; for a key made on the admin page, the
/// label the owner gave it). Never the key.
/// </summary>
public sealed record McpAccess(McpLevel Level, string KeyId)
{
    public bool IsAdmin => Level == McpLevel.Admin;

    /// <summary>
    /// What tells this key from every other, for binding confirm tokens to it: the label for a key of the settings, the row's id for a key made on the page (whose
    /// label may be reused once it is revoked). Never the key.
    /// </summary>
    public string Identity { get; init; } = KeyId;

    /// <summary>
    /// Whether the key speaks for the owner (docs/research/CONFIG_ENGINE.md, decision 1): only then, and only with the admin level, does it see and change the
    /// owner-only game settings and their tools (<see cref="McpToolGate.IsOwner"/>). Set only for a key with write rights the owner made on the admin page
    /// (<see cref="McpKeyAdmin.Create"/>); a key of the deploy settings never is.
    /// </summary>
    public bool IsOwner { get; init; }
}

/// <summary>
/// The keys of the MCP server, from <c>AuthConfiguration:McpReadKeys</c> and <c>AuthConfiguration:McpAdminKeys</c> (next to the site's admin keys, read the
/// same way). They are separate from the site's admin keys (<c>AuthConfiguration:AdminApiKeys</c>), so one can be revoked without the other: an MCP key
/// equal to a site admin key is not accepted. A key shorter than <see cref="MinKeyLength"/> is not accepted either. Only hashes are kept, and a key is
/// matched in constant time against every configured key.
/// </summary>
public sealed class McpKeyRing
{
    public const string ReadKeysKey = "AuthConfiguration:McpReadKeys";
    public const string AdminKeysKey = "AuthConfiguration:McpAdminKeys";
    private const string SiteAdminKeysKey = "AuthConfiguration:AdminApiKeys";

    /// <summary>The shortest key accepted: this endpoint is on the public internet.</summary>
    public const int MinKeyLength = 32;

    private readonly IReadOnlyList<(byte[] Hash, McpAccess Access)> _keys;

    private McpKeyRing(IReadOnlyList<(byte[] Hash, McpAccess Access)> keys) => _keys = keys;

    /// <summary>True when no key is configured: the MCP server is off and <c>/mcp</c> does not exist.</summary>
    public bool IsEmpty => _keys.Count == 0;

    /// <summary>How many keys of a level are accepted (a number only: never anything about a key).</summary>
    public int CountOf(McpLevel level) => _keys.Count(key => key.Access.Level == level);

    /// <summary>The labels and levels of the accepted keys, in order (<c>admin-1</c>, <c>read-1</c>...): never a key or a hash.</summary>
    public IReadOnlyList<McpAccess> Accesses => _keys.Select(key => key.Access).ToList();

    /// <summary>The hashes and access of every accepted key, for <see cref="McpKeys"/> to compare against with the stored keys.</summary>
    internal IReadOnlyList<(byte[] Hash, McpAccess Access)> Entries => _keys;

    /// <summary>True when the hash is the one of an accepted key. Compared in constant time against every one.</summary>
    public bool HasHash(byte[] hash)
    {
        var found = false;
        foreach (var (keyHash, _) in _keys) found |= CryptographicOperations.FixedTimeEquals(keyHash, hash);
        return found;
    }

    /// <summary>The access the key gives, or null for a key that is not one. Every configured key is compared, in constant time.</summary>
    public McpAccess? Match(string? provided)
    {
        if (string.IsNullOrEmpty(provided)) return null;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        McpAccess? found = null;
        foreach (var (keyHash, access) in _keys)
        {
            var same = CryptographicOperations.FixedTimeEquals(keyHash, hash);
            if (same && found is null) found = access;
        }
        return found;
    }

    /// <summary>The keys of the configuration, and notes on the ones that were left out (never the key itself).</summary>
    public static (McpKeyRing Ring, IReadOnlyList<string> Notes) Load(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var notes = new List<string>();
        var siteAdmin = ListOf(configuration, SiteAdminKeysKey).Where(key => !string.IsNullOrEmpty(key)).Select(Hash).ToList();
        var keys = new List<(byte[] Hash, McpAccess Access)>();
        void Add(string key, McpAccess access)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            if (key.Length < MinKeyLength)
            {
                notes.Add($"MCP key {access.KeyId} is shorter than {MinKeyLength} characters and is not accepted.");
                return;
            }
            var hash = Hash(key);
            if (siteAdmin.Any(admin => CryptographicOperations.FixedTimeEquals(admin, hash)))
            {
                notes.Add($"MCP key {access.KeyId} is also a site admin key and is not accepted: the MCP keys must be their own.");
                return;
            }
            if (keys.Any(existing => CryptographicOperations.FixedTimeEquals(existing.Hash, hash)))
            {
                notes.Add($"MCP key {access.KeyId} is already configured with another level and is not accepted again.");
                return;
            }
            keys.Add((hash, access));
        }
        var admins = ListOf(configuration, AdminKeysKey);
        for (var i = 0; i < admins.Count; i++) Add(admins[i], new McpAccess(McpLevel.Admin, $"admin-{i + 1}"));
        var readers = ListOf(configuration, ReadKeysKey);
        for (var i = 0; i < readers.Count; i++) Add(readers[i], new McpAccess(McpLevel.Read, $"read-{i + 1}"));
        return (new McpKeyRing(keys), notes);
    }

    /// <summary>A list setting, whether given as a list (<c>Key__0</c>, <c>Key__1</c>) or as one value.</summary>
    private static IReadOnlyList<string> ListOf(IConfiguration configuration, string key)
    {
        var section = configuration.GetSection(key);
        if (!string.IsNullOrEmpty(section.Value)) return [section.Value];
        return section.GetChildren().OrderBy(child => int.TryParse(child.Key, out var index) ? index : int.MaxValue).Select(child => child.Value ?? "").ToList();
    }

    private static byte[] Hash(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
