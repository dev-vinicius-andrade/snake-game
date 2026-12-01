using Application.Manager.Api.Mcp;
using Microsoft.Extensions.Configuration;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The MCP keys (docs/MCP.md): two levels, their own keys, long enough, read like the site's admin keys.</summary>
public sealed class McpKeyRingTests
{
    private const string Read = "read-key-for-tests-0123456789abcdefghij";
    private const string Admin = "admin-key-for-tests-0123456789abcdefghij";

    private static (McpKeyRing Ring, IReadOnlyList<string> Notes) Load(Dictionary<string, string?> settings)
        => McpKeyRing.Load(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());

    [Fact]
    public void EachKeyGivesItsLevel_AndAnyOtherKeyNothing()
    {
        var (ring, notes) = Load(new() { [McpKeyRing.ReadKeysKey + ":0"] = Read, [McpKeyRing.AdminKeysKey + ":0"] = Admin });

        Assert.Empty(notes);
        Assert.Equal(new McpAccess(McpLevel.Read, "read-1"), ring.Match(Read));
        Assert.Equal(new McpAccess(McpLevel.Admin, "admin-1"), ring.Match(Admin));
        Assert.Null(ring.Match(Admin + "x"));
        Assert.Null(ring.Match(Admin[..^1]));
        Assert.Null(ring.Match(""));
        Assert.Null(ring.Match(null));
    }

    [Fact]
    public void NothingConfigured_IsEmpty()
        => Assert.True(Load(new()).Ring.IsEmpty);

    [Fact]
    public void AKeyGivenAsOneValue_IsReadToo()
        => Assert.Equal(McpLevel.Admin, Load(new() { [McpKeyRing.AdminKeysKey] = Admin }).Ring.Match(Admin)?.Level);

    [Fact]
    public void AKeyInBothLists_KeepsTheAdminLevelOnly_AndSaysSo()
    {
        var (ring, notes) = Load(new() { [McpKeyRing.ReadKeysKey + ":0"] = Admin, [McpKeyRing.AdminKeysKey + ":0"] = Admin });

        Assert.Equal(McpLevel.Admin, ring.Match(Admin)?.Level);
        Assert.Contains(notes, note => note.Contains("read-1"));
    }

    [Fact]
    public void TheSiteAdminKey_AndShortKeys_AreNotAccepted_AndTheNotesNeverHoldAKey()
    {
        var (ring, notes) = Load(new()
        {
            ["AuthConfiguration:AdminApiKeys:0"] = Admin,
            [McpKeyRing.AdminKeysKey + ":0"] = Admin,
            [McpKeyRing.ReadKeysKey + ":0"] = "too-short",
        });

        Assert.True(ring.IsEmpty);
        Assert.Equal(2, notes.Count);
        Assert.All(notes, note => Assert.DoesNotContain(Admin, note));
        Assert.All(notes, note => Assert.DoesNotContain("too-short", note));
    }
}
