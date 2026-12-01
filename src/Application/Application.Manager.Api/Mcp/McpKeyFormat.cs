using Application.Manager.Api.Accounts;

namespace Application.Manager.Api.Mcp;

/// <summary>A key just made: the key itself (to show once and forget), its hash (to keep) and its prefix (to recognise it in the list).</summary>
public sealed record McpNewKey(string Key, string Hash, string Prefix);

/// <summary>
/// The shape of an MCP key made on the admin page (docs/MCP.md): <c>snk_read_</c> or <c>snk_admin_</c> followed by 32 random bytes from the cryptographic
/// random source as base64url without padding (43 characters, 256 bits), the same as a device token (<see cref="DeviceTokens"/>), so it pastes as one word.
/// The marker helps people and secret scanners know what it is; it carries no secret. Kept as <see cref="DeviceTokens.Hash"/> of the whole key (SHA-256,
/// lowercase hex): a slow password hash is for secrets people choose, which can be guessed; 256 random bits cannot, so a fast hash loses nothing.
/// The prefix is the marker and the first <see cref="PrefixRandomChars"/> random characters: 36 of the 256 bits, which leaves 220 unknown.
/// </summary>
public static class McpKeyFormat
{
    public const string Marker = "snk_";
    public const int PrefixRandomChars = 6;

    public static string MarkerOf(McpLevel level) => level == McpLevel.Admin ? Marker + "admin_" : Marker + "read_";

    /// <summary>A new key of the level, from 256 random bits.</summary>
    public static McpNewKey Create(McpLevel level)
    {
        var marker = MarkerOf(level);
        var key = marker + DeviceTokens.Create().Token;
        return new McpNewKey(key, HashOf(key), key[..(marker.Length + PrefixRandomChars)]);
    }

    /// <summary>What is kept for a key: SHA-256 of its text, lowercase hex.</summary>
    public static string HashOf(string key) => DeviceTokens.Hash(key);
}
