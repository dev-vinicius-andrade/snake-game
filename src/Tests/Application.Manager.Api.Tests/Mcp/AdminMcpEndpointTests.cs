using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary><c>GET /admin/mcp</c>, what the MCP tab of the admin page reads (docs/MCP.md): the admin auth of the other admin endpoints, and an answer that never holds a key.</summary>
public sealed class AdminMcpEndpointTests
{
    private static async Task<HttpResponseMessage> GetAsync(McpTestHost host, string path = "/admin/mcp", string? adminKey = McpTestHost.SiteAdminKey, string? bearer = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return await host.Http.SendAsync(request);
    }

    private static async Task<(JsonElement Body, string Text)> ReadAsync(McpTestHost host, string path = "/admin/mcp")
    {
        var response = await GetAsync(host, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        return (JsonDocument.Parse(text).RootElement, text);
    }

    // Who may see it: the same as the other admin endpoints

    [Fact]
    public async Task NoKeyAndNotSignedIn_Is401_AWrongKey_Is401_AndTheMcpKeysAreNotTheSitesAdminKey()
    {
        await using var host = await McpTestHost.StartAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(host, adminKey: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(host, adminKey: "wrong-key")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(host, adminKey: McpTestHost.AdminKey)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(host, adminKey: McpTestHost.ReadKey)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(host)).StatusCode);
    }

    [Fact]
    public async Task ASignedInAdmin_SeesIt_ASignedInPlayerWithoutTheRole_Gets403()
    {
        await using var host = await McpTestHost.StartAsync();
        var accounts = host.Services.GetRequiredService<AccountService>();
        var admin = accounts.Register("Vini", 9291, null, "203.0.113.1").Value!;
        var player = accounts.Register("Dani", 4711, null, "203.0.113.2").Value!;
        Assert.True(host.Services.GetRequiredService<IRoleStore>().Grant(admin.Account.Id, Roles.Admin));

        Assert.Equal(HttpStatusCode.OK, (await GetAsync(host, adminKey: null, bearer: admin.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(host, adminKey: null, bearer: player.Token)).StatusCode);
    }

    // The answer

    [Fact]
    public async Task TheStatus_SaysOn_AndHowManyKeysOfEachLevel_AndNothingElseAboutThem()
    {
        await using var host = await McpTestHost.StartAsync();

        var (body, _) = await ReadAsync(host);

        var status = body.GetProperty("status");
        Assert.True(status.GetProperty("on").GetBoolean());
        Assert.Equal(["read", "admin"], status.GetProperty("keys").EnumerateObject().Select(property => property.Name));
        Assert.Equal(1, status.GetProperty("keys").GetProperty("read").GetInt32());
        Assert.Equal(1, status.GetProperty("keys").GetProperty("admin").GetInt32());
        Assert.Empty(status.GetProperty("notes").EnumerateArray());
        Assert.Equal("/api/mcp", body.GetProperty("address").GetString());
    }

    [Fact]
    public async Task TheNotesAboutRefusedKeys_AreThere_WithoutTheKeys()
    {
        const string tooShort = "abcd1234xyz";
        await using var host = await McpTestHost.StartAsync(new Dictionary<string, string?>
        {
            [McpKeyRing.ReadKeysKey + ":0"] = tooShort,
            [McpKeyRing.AdminKeysKey + ":0"] = McpTestHost.AdminKey,
            ["AuthConfiguration:AdminApiKeys:0"] = McpTestHost.SiteAdminKey,
        });

        var (body, text) = await ReadAsync(host);

        var notes = body.GetProperty("status").GetProperty("notes").EnumerateArray().Select(note => note.GetString()).ToList();
        Assert.Contains(notes, note => note!.Contains("read-1 is shorter than 32 characters"));
        Assert.Equal(0, body.GetProperty("status").GetProperty("keys").GetProperty("read").GetInt32());
        Assert.Equal(1, body.GetProperty("status").GetProperty("keys").GetProperty("admin").GetInt32());
        Assert.DoesNotContain(tooShort, text);
    }

    [Fact]
    public async Task WhileTheServerIsOff_TheToolsAreStillListed_SoTheOwnerSeesWhatSwitchingItOnOffers()
    {
        await using var on = await McpTestHost.StartAsync();
        await using var off = await McpTestHost.StartAsync(new Dictionary<string, string?> { ["AuthConfiguration:AdminApiKeys:0"] = McpTestHost.SiteAdminKey });

        var (offBody, _) = await ReadAsync(off);
        var (onBody, _) = await ReadAsync(on);

        Assert.False(offBody.GetProperty("status").GetProperty("on").GetBoolean());
        Assert.Equal(0, offBody.GetProperty("status").GetProperty("keys").GetProperty("read").GetInt32());
        Assert.Equal(0, offBody.GetProperty("status").GetProperty("keys").GetProperty("admin").GetInt32());
        Assert.Equal(onBody.GetProperty("tools").GetRawText(), offBody.GetProperty("tools").GetRawText());
        Assert.Contains(offBody.GetProperty("tools").EnumerateArray(), tool => tool.GetProperty("name").GetString() == "change_zone");
        Assert.NotEmpty(offBody.GetProperty("guarantees").EnumerateArray());
    }

    [Fact]
    public async Task TheTools_AreExactlyWhatAnAdminKeyClientIsOffered_SameNamesSameCountSameWordsSameInputs()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);
        var offered = await admin.ListToolsAsync();
        var offeredToReader = await reader.ListToolsAsync();

        var (body, _) = await ReadAsync(host);

        var tools = body.GetProperty("tools").EnumerateArray().ToList();
        Assert.Equal(offered.Count, tools.Count);
        Assert.Equal(offered.Select(tool => tool.Name).Order(StringComparer.Ordinal), tools.Select(tool => tool.GetProperty("name").GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(offeredToReader.Select(tool => tool.Name).Order(StringComparer.Ordinal),
            tools.Where(tool => tool.GetProperty("kind").GetString() == "read").Select(tool => tool.GetProperty("name").GetString()!).Order(StringComparer.Ordinal));
        foreach (var tool in tools)
        {
            var served = offered.Single(candidate => candidate.Name == tool.GetProperty("name").GetString());
            Assert.Equal(served.Description, tool.GetProperty("description").GetString());
            var properties = served.ProtocolTool.InputSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToList();
            Assert.Equal(properties, tool.GetProperty("inputs").EnumerateArray().Select(input => input.GetProperty("name").GetString()!));
            var required = served.ProtocolTool.InputSchema.TryGetProperty("required", out var list) ? list.EnumerateArray().Select(item => item.GetString()!).ToHashSet() : [];
            Assert.All(tool.GetProperty("inputs").EnumerateArray(), input => Assert.Equal(required.Contains(input.GetProperty("name").GetString()!), input.GetProperty("required").GetBoolean()));
        }
    }

    [Fact]
    public async Task EachTool_SaysItsKind_TheKeyLevelItNeeds_AndWhetherItTakesTwoCalls()
    {
        await using var host = await McpTestHost.StartAsync();

        var (body, _) = await ReadAsync(host);

        var tools = body.GetProperty("tools").EnumerateArray().ToDictionary(tool => tool.GetProperty("name").GetString()!);
        Assert.All(tools.Values.Where(tool => tool.GetProperty("kind").GetString() == "read"), tool =>
        {
            Assert.Equal("read", tool.GetProperty("level").GetString());
            Assert.False(tool.GetProperty("twoCalls").GetBoolean());
        });
        string[] oneCall = ["check_custom_event", "refresh_game_styles"];
        Assert.All(McpToolGate.WriteToolNames.Where(name => !oneCall.Contains(name)), name =>
        {
            Assert.Equal(("write", "admin", true), (tools[name].GetProperty("kind").GetString(), tools[name].GetProperty("level").GetString(), tools[name].GetProperty("twoCalls").GetBoolean()));
        });
        Assert.All(oneCall, name => Assert.Equal(("write", "admin", false), (tools[name].GetProperty("kind").GetString(), tools[name].GetProperty("level").GetString(),
            tools[name].GetProperty("twoCalls").GetBoolean())));
        Assert.Contains("mcp_changes", tools.Keys);
        var changes = tools["change_zone"].GetProperty("inputs").EnumerateArray().ToDictionary(input => input.GetProperty("name").GetString()!);
        Assert.True(changes["changes"].GetProperty("required").GetBoolean());
        Assert.Equal("object", changes["changes"].GetProperty("type").GetString());
        Assert.False(changes["confirm"].GetProperty("required").GetBoolean());
        Assert.Equal("string", changes["confirm"].GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(changes["confirm"].GetProperty("description").GetString()));
    }

    [Fact]
    public async Task TheGuarantees_AreTheOnesOfTheServer_AndSayWhatTheAdminKeyCannotDo()
    {
        await using var host = await McpTestHost.StartAsync();

        var (body, _) = await ReadAsync(host);

        var lines = body.GetProperty("guarantees").EnumerateArray().Select(line => line.GetString()).ToList();
        Assert.Equal(McpDescriptions.Guarantees, lines);
        Assert.Contains(lines, line => line!.Contains("cannot put a custom event Live"));
        Assert.Contains(lines, line => line!.Contains("two calls") && line.Contains("2 minutes"));
    }

    [Fact]
    public async Task NoKeyMaterialIsInTheAnswer_NotAKey_NotItsHash_NotAPrefix()
    {
        await using var host = await McpTestHost.StartAsync();

        var (_, text) = await ReadAsync(host);

        foreach (var key in new[] { McpTestHost.ReadKey, McpTestHost.AdminKey, McpTestHost.SiteAdminKey })
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
            Assert.DoesNotContain(key, text);
            Assert.DoesNotContain(key[..12], text);
            Assert.DoesNotContain(Convert.ToHexString(hash), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Convert.ToBase64String(hash), text);
        }
    }

    // The history

    [Fact]
    public async Task TheHistory_IsPaged_NewestFirst_WithATotal_AndTakeIsCutAt100()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var log = host.Services.GetRequiredService<McpChangeLog>();
        for (var i = 1; i <= 3; i++) log.Record(new McpAccess(McpLevel.Admin, "admin-1"), "change_zone", [$"change {i}"], true, null, null, null);

        var (first, _) = await ReadAsync(host, "/admin/mcp?skip=0&take=2");
        var (second, _) = await ReadAsync(host, "/admin/mcp?skip=2&take=2");
        var (huge, _) = await ReadAsync(host, "/admin/mcp?take=100000");

        var history = first.GetProperty("history");
        Assert.True(history.GetProperty("stored").GetBoolean());
        Assert.Equal(3, history.GetProperty("total").GetInt32());
        Assert.Equal(["change 3", "change 2"], history.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("summary").GetString()));
        Assert.Equal(["change 1"], second.GetProperty("history").GetProperty("items").EnumerateArray().Select(item => item.GetProperty("summary").GetString()));
        Assert.Equal(100, huge.GetProperty("history").GetProperty("take").GetInt32());
        var item = history.GetProperty("items")[0];
        Assert.Equal(("admin", "admin-1", "change_zone", "applied"),
            (item.GetProperty("keyLevel").GetString(), item.GetProperty("keyLabel").GetString(), item.GetProperty("tool").GetString(), item.GetProperty("outcome").GetString()));
    }

    [Fact]
    public async Task WithoutTheTableOrADatabase_TheHistoryIsEmptyAndSaysWhy_AndTheRestStillAnswers()
    {
        await using var host = await McpTestHost.StartAsync();

        var (body, _) = await ReadAsync(host);

        var history = body.GetProperty("history");
        Assert.False(history.GetProperty("stored").GetBoolean());
        Assert.Equal(0, history.GetProperty("total").GetInt32());
        Assert.Contains("No database", history.GetProperty("note").GetString());
        Assert.NotEmpty(body.GetProperty("tools").EnumerateArray());
    }
}
