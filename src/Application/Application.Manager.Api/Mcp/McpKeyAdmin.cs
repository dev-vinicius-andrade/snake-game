using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Rooms;
using Library.Commons.Api.Entities.Configurations;
using Microsoft.Extensions.Options;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// One line of the list of keys on the MCP tab: never a key or a hash. <see cref="Id"/> is null for a key of the deploy settings (not revocable here).
/// <see cref="SpeaksForOwner"/> marks a key that acts as the owner (an admin-level key the owner made).
/// </summary>
public sealed record McpKeyListing(string? Id, string Label, string Level, string Source, string? Prefix, DateTimeOffset? CreatedAt, string? CreatedBy,
    DateTimeOffset? LastUsedAt, DateTimeOffset? ExpiresAt, DateTimeOffset? RevokedAt, string State, bool SpeaksForOwner = false);

/// <summary>What the list of keys answers: the keys, whether keys can be made here and why not, and the limits.</summary>
public sealed record McpKeyList(bool Available, string? Note, IReadOnlyList<McpKeyListing> Keys);

public enum McpKeyOutcome
{
    Done,
    InvalidLabel,
    InvalidLevel,
    InvalidExpiry,
    LabelTaken,
    TooManyKeys,
    NotFound,
    AlreadyRevoked,
    Unavailable,
    Clash,
}

/// <summary>What making or revoking a key came to. <see cref="Key"/> is the new key, given once, only on <see cref="McpKeyOutcome.Done"/> of a create.</summary>
public sealed record McpKeyResult(McpKeyOutcome Outcome, string? Reason = null, string? Key = null, McpKeyListing? Listing = null);

/// <summary>
/// Makes, lists and revokes the MCP keys of the admin page (docs/MCP.md). Only the owner may make and revoke (the controller checks it); nothing of the MCP server
/// reaches this. A new key is returned once and never kept: only its hash and its prefix are. Every key made or revoked is written to the MCP history
/// (<see cref="McpChangeLog"/>) with its label, level and prefix, never the key or its hash. An admin-level key the owner makes speaks for the owner
/// (docs/research/CONFIG_ENGINE.md, decision 1); a read key, or a key made by anyone else, never does.
/// </summary>
public sealed partial class McpKeyAdmin(McpKeyStore store, McpKeys keys, McpChangeLog history, IOptions<AuthConfiguration> auth, TimeProvider time,
    ILogger<McpKeyAdmin>? logger = null, Func<McpLevel, McpNewKey>? generate = null)
{
    public const int MaxActive = 20;
    public const int MaxLabel = McpKeyModel.MaxLabel;
    public const int RevokedListed = 20;
    public const string Owner = "owner";
    public const string Admin = "admin";
    public const string CreateTool = McpChangeLog.AdminPagePrefix + "new_key";
    public const string RevokeTool = McpChangeLog.AdminPagePrefix + "revoke_key";

    /// <summary>The expiries the page offers, by name, and how long each lasts (null: never).</summary>
    public static IReadOnlyList<(string Name, TimeSpan? Lasts)> Expiries { get; } =
    [
        ("never", null),
        ("30d", TimeSpan.FromDays(30)),
        ("90d", TimeSpan.FromDays(90)),
        ("1y", TimeSpan.FromDays(365)),
    ];

    private readonly Func<McpLevel, McpNewKey> _generate = generate ?? McpKeyFormat.Create;
    private readonly object _write = new();

    public McpKeyList List()
    {
        var now = time.GetUtcNow();
        var fromSettings = keys.Settings.Accesses.Select(access => new McpKeyListing(null, access.KeyId, McpKeyLevels.Of(access.Level), "settings", null, null, null, null, null, null, "active"));
        var read = store.ForList(RevokedListed);
        var stored = read.Rows.Select(row => Listing(row, now));
        return new McpKeyList(read.Available, McpKeyStore.NoteOf(read.State), fromSettings.Concat(stored).ToList());
    }

    /// <summary>
    /// Makes a key. <paramref name="byOwner"/> says the owner makes it (<see cref="AdminAuth.IsOwner"/>): only then is an admin-level key marked as speaking
    /// for the owner. Anyone else's key, and every read key, is not.
    /// </summary>
    public McpKeyResult Create(string? label, string? level, string? expiry, bool byOwner = false)
    {
        var name = CleanLabel(label);
        if (name is null) return new McpKeyResult(McpKeyOutcome.InvalidLabel, $"A label is needed: 1 to {MaxLabel} letters, digits, spaces or - _ . : ' ( ) # @ / +.");
        if (LooksLikeSettingsLabel(name)) return new McpKeyResult(McpKeyOutcome.InvalidLabel, "That label looks like a key of the deploy settings (read-1, admin-1) or the owner: pick another.");
        if (McpKeyLevels.Parse(level) is not { } parsedLevel) return new McpKeyResult(McpKeyOutcome.InvalidLevel, "The level is read or admin.");
        var expiryOption = Expiries.FirstOrDefault(option => string.Equals(option.Name, expiry?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (expiryOption.Name is null) return new McpKeyResult(McpKeyOutcome.InvalidExpiry, "The expiry is never, 30d, 90d or 1y.");
        lock (_write)
        {
            var now = time.GetUtcNow();
            var current = store.NotRevoked();
            if (!current.Available) return new McpKeyResult(McpKeyOutcome.Unavailable, McpKeyStore.NoteOf(current.State));
            var active = current.Rows.Where(row => IsActive(row, now)).ToList();
            if (active.Count >= MaxActive) return new McpKeyResult(McpKeyOutcome.TooManyKeys, $"There are already {MaxActive} keys working: revoke one first.");
            if (active.Any(row => string.Equals(row.Label, name, StringComparison.OrdinalIgnoreCase)))
                return new McpKeyResult(McpKeyOutcome.LabelTaken, "A working key already has that label: pick another, or revoke that one first.");
            var made = _generate(parsedLevel);
            if (Clashes(made.Key)) return new McpKeyResult(McpKeyOutcome.Clash, "The new key happened to equal a key of the deploy settings or the site admin key, so it was not kept. Try again.");
            var maker = byOwner ? Owner : Admin;
            var row = new McpKeyRow
            {
                Id = Guid.NewGuid(), Label = name, Level = McpKeyLevels.Of(parsedLevel), Hash = made.Hash, Prefix = made.Prefix, CreatedAt = now, CreatedBy = maker,
                ExpiresAt = expiryOption.Lasts is { } span ? now + span : null, SpeaksForOwner = byOwner && parsedLevel == McpLevel.Admin,
            };
            if (!store.Add(row)) return new McpKeyResult(McpKeyOutcome.Unavailable, "The key could not be stored. Nothing was made.");
            keys.Invalidate();
            var line = $"New {row.Level} key '{row.Label}' ({row.Prefix}…), {(row.ExpiresAt is { } at ? "expires " + at.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) : "never expires")}.";
            history.RecordAdminPage(maker, CreateTool, [line]);
            logger?.LogInformation("MCP key made on the admin page by the {Who}: {Summary}", maker, line);
            return new McpKeyResult(McpKeyOutcome.Done, Key: made.Key, Listing: Listing(row, now));
        }
    }

    public McpKeyResult Revoke(Guid id)
    {
        lock (_write)
        {
            var found = store.One(id);
            if (!found.Available) return new McpKeyResult(McpKeyOutcome.Unavailable, McpKeyStore.NoteOf(found.State));
            if (found.Rows.FirstOrDefault() is not { } row) return new McpKeyResult(McpKeyOutcome.NotFound, "There is no key made on this page with that id.");
            if (row.RevokedAt is not null) return new McpKeyResult(McpKeyOutcome.AlreadyRevoked, "That key is already revoked.");
            var now = time.GetUtcNow();
            if (!store.Revoke(id, now)) return new McpKeyResult(McpKeyOutcome.Unavailable, "The key could not be revoked. Nothing was changed.");
            keys.Invalidate();
            var line = $"Revoked the {row.Level} key '{row.Label}' ({row.Prefix}…).";
            history.RecordAdminPage(Owner, RevokeTool, [line]);
            logger?.LogInformation("MCP key revoked on the admin page by the {Who}: {Summary}", Owner, line);
            row.RevokedAt = now;
            return new McpKeyResult(McpKeyOutcome.Done, Listing: Listing(row, now));
        }
    }

    /// <summary>The label as kept: trimmed, runs of spaces made one, 1 to <see cref="MaxLabel"/> characters of the allowed ones. Null when it is not one.</summary>
    public static string? CleanLabel(string? label)
    {
        if (label is null || label.Any(char.IsControl)) return null;
        var cleaned = Spaces().Replace(label.Normalize(NormalizationForm.FormC).Trim(), " ");
        if (cleaned.Length is < 1 or > MaxLabel) return null;
        return Allowed().IsMatch(cleaned) ? cleaned : null;
    }

    private static bool LooksLikeSettingsLabel(string label)
        => SettingsLabel().IsMatch(label) || string.Equals(label, Owner, StringComparison.OrdinalIgnoreCase);

    private static bool IsActive(McpKeyRow row, DateTimeOffset now) => row.RevokedAt is null && (row.ExpiresAt is not { } expires || expires > now);

    private static string StateOf(McpKeyRow row, DateTimeOffset now)
        => row.RevokedAt is not null ? "revoked" : row.ExpiresAt is { } expires && expires <= now ? "expired" : "active";

    private static McpKeyListing Listing(McpKeyRow row, DateTimeOffset now)
        => new(row.Id.ToString("D"), row.Label, row.Level, "page", row.Prefix, row.CreatedAt, row.CreatedBy, row.LastUsedAt, row.ExpiresAt, row.RevokedAt, StateOf(row, now),
            row.SpeaksForOwner && McpKeyLevels.Parse(row.Level) == McpLevel.Admin);

    /// <summary>True when the key is one of the deploy settings or a site admin key (it cannot be, being random; the check is cheap).</summary>
    private bool Clashes(string key)
        => keys.Settings.HasHash(SHA256.HashData(Encoding.UTF8.GetBytes(key))) || AdminKeyValidator.IsValid(auth.Value.AdminApiKeys, key);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^[\p{L}\p{N} _.:'()#@/+-]+$")]
    private static partial Regex Allowed();

    [GeneratedRegex(@"^(read|admin)-\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex SettingsLabel();
}
