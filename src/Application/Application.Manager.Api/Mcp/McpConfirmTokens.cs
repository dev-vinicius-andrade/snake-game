using System.Security.Cryptography;
using System.Text;

namespace Application.Manager.Api.Mcp;

public enum ConfirmOutcome
{
    /// <summary>The token was issued for this very change, by this key, less than <see cref="McpConfirmTokens.Lifetime"/> ago, and is now spent.</summary>
    Accepted,

    /// <summary>No such token: never issued, already used, or forgotten.</summary>
    Unknown,

    /// <summary>The token was issued, but too long ago.</summary>
    Expired,

    /// <summary>The token was issued for another change (other arguments, another tool or another key).</summary>
    OtherChange,
}

public sealed record ConfirmRedemption(ConfirmOutcome Outcome, object? Payload);

/// <summary>
/// The second half of a two-call write of the MCP server (docs/MCP.md), like a confirm dialog: the first call gets a token bound to the exact change it
/// described (a <see cref="Fingerprint"/> of the key, the tool and its arguments); the second call hands it back to apply that change. A token lives
/// <see cref="Lifetime"/>, works once (any try spends it, a wrong one too), and is good for no other change. Tokens are kept by their hash only, and
/// fingerprints are compared in constant time. Memory only: a restart of the manager forgets them all, which only means asking again.
/// </summary>
public sealed class McpConfirmTokens(TimeProvider time)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    /// <summary>The most tokens kept at once; past it the oldest is forgotten.</summary>
    public const int MaxLive = 256;

    private const int TokenBytes = 32;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    private sealed record Entry(byte[] Fingerprint, DateTimeOffset IssuedAt, object Payload);

    /// <summary>Tokens kept now (tests and diagnostics).</summary>
    public int Live
    {
        get { lock (_lock) return _entries.Count; }
    }

    /// <summary>A fixed-length fingerprint (SHA-256, hex) of the parts of a change, in order. The parts never come out of it.</summary>
    public static string Fingerprint(params string[] parts)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', parts.Select(part => part.Length + ":" + part)))));

    /// <summary>True when the two fingerprints are the same, compared in constant time.</summary>
    public static bool SameFingerprint(string left, string right)
        => CryptographicOperations.FixedTimeEquals(Bytes(left), Bytes(right));

    /// <summary>A new token for the change of <paramref name="fingerprint"/>, carrying <paramref name="payload"/> to the second call.</summary>
    public string Issue(string fingerprint, object payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(TokenBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var now = time.GetUtcNow();
        lock (_lock)
        {
            Sweep(now);
            while (_entries.Count >= MaxLive)
                _entries.Remove(_entries.MinBy(entry => entry.Value.IssuedAt).Key);
            _entries[KeyOf(token)] = new Entry(Bytes(fingerprint), now, payload);
        }
        return token;
    }

    /// <summary>Spends the token, whatever comes of it, and says whether it was issued for the change of <paramref name="fingerprint"/>.</summary>
    public ConfirmRedemption Redeem(string? token, string fingerprint)
    {
        if (string.IsNullOrWhiteSpace(token)) return new ConfirmRedemption(ConfirmOutcome.Unknown, null);
        Entry? entry;
        lock (_lock)
        {
            var key = KeyOf(token.Trim());
            if (!_entries.Remove(key, out entry)) return new ConfirmRedemption(ConfirmOutcome.Unknown, null);
        }
        if (time.GetUtcNow() - entry.IssuedAt > Lifetime) return new ConfirmRedemption(ConfirmOutcome.Expired, null);
        return CryptographicOperations.FixedTimeEquals(entry.Fingerprint, Bytes(fingerprint))
            ? new ConfirmRedemption(ConfirmOutcome.Accepted, entry.Payload)
            : new ConfirmRedemption(ConfirmOutcome.OtherChange, null);
    }

    private void Sweep(DateTimeOffset now)
    {
        foreach (var key in _entries.Where(entry => now - entry.Value.IssuedAt > Lifetime).Select(entry => entry.Key).ToList())
            _entries.Remove(key);
    }

    /// <summary>The token is kept by its hash, so the table never holds a token that could be used.</summary>
    private static string KeyOf(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static byte[] Bytes(string fingerprint)
    {
        try
        {
            return Convert.FromHexString(fingerprint);
        }
        catch (FormatException)
        {
            return SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint));
        }
    }
}
