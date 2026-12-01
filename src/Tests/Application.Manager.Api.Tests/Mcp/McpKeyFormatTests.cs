using System.Security.Cryptography;
using System.Text;
using Application.Manager.Api.Mcp;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The keys made on the admin page (docs/MCP.md): a recognisable marker, 256 random bits, kept as a hash, a prefix that gives little away.</summary>
public sealed class McpKeyFormatTests
{
    [Theory]
    [InlineData(McpLevel.Read, "snk_read_")]
    [InlineData(McpLevel.Admin, "snk_admin_")]
    public void AKey_HasTheMarkerOfItsLevel_And256RandomBitsAsBase64Url(McpLevel level, string marker)
    {
        var made = McpKeyFormat.Create(level);

        Assert.StartsWith(marker, made.Key);
        var random = made.Key[marker.Length..];
        Assert.Equal(43, random.Length);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", random);
        var bytes = Convert.FromBase64String(random.Replace('-', '+').Replace('_', '/') + "=");
        Assert.Equal(32, bytes.Length);
        Assert.True(made.Key.Length >= McpKeyRing.MinKeyLength);
    }

    [Fact]
    public void TwoKeys_AreNeverTheSame()
    {
        var keys = Enumerable.Range(0, 200).Select(_ => McpKeyFormat.Create(McpLevel.Admin).Key).ToList();

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void WhatIsKept_IsTheSha256OfTheKey_AsLowercaseHex_NeverTheKey()
    {
        var made = McpKeyFormat.Create(McpLevel.Read);

        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(made.Key))).ToLowerInvariant(), made.Hash);
        Assert.Equal(made.Hash, McpKeyFormat.HashOf(made.Key));
        Assert.DoesNotContain(made.Key, made.Hash);
    }

    [Fact]
    public void ThePrefix_IsTheMarkerAndSixRandomCharacters_SoMostOfTheKeyStaysUnknown()
    {
        var made = McpKeyFormat.Create(McpLevel.Admin);

        Assert.Equal("snk_admin_".Length + McpKeyFormat.PrefixRandomChars, made.Prefix.Length);
        Assert.StartsWith(made.Prefix, made.Key);
        // 6 base64url characters are 36 bits of the 256: 220 stay unknown.
        Assert.True((43 - McpKeyFormat.PrefixRandomChars) * 6 >= 220);
    }
}
