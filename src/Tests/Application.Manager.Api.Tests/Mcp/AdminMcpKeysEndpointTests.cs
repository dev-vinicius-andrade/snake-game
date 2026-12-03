using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// <c>/admin/mcp/keys</c> (docs/MCP.md): MCP keys made, listed and revoked on the admin page, taking effect at once. Only the owner (the site admin key) makes and
/// revokes; a signed-in admin sees the list; an MCP key never gets in. The endpoint <c>/mcp</c> is on while any key works and 404 otherwise.
/// </summary>
public sealed partial class AdminMcpKeysEndpointTests
{
    private const string Path = "/admin/mcp/keys";

    private static Dictionary<string, string?> SiteKeyOnly() => new() { ["AuthConfiguration:AdminApiKeys:0"] = McpTestHost.SiteAdminKey };

    private static HttpRequestMessage Request(HttpMethod method, string path, string? adminKey = McpTestHost.SiteAdminKey, string? bearer = null, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body is not null) request.Content = JsonContent.Create(body);
        return request;
    }

    private static HttpRequestMessage Initialize(string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, McpServiceCollectionExtensions.Path)
        {
            Content = new StringContent(
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""",
                Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (key is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return request;
    }

    private static async Task<(string Key, string Id)> CreateAsync(McpTestHost host, string label = "Claude laptop", string level = "admin", string expiry = "never")
    {
        var response = await host.Http.SendAsync(Request(HttpMethod.Post, Path, body: new { label, level, expiry }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        return (body.GetProperty("key").GetString()!, body.GetProperty("entry").GetProperty("id").GetString()!);
    }

    private static async Task<(JsonElement Body, string Text)> ListAsync(McpTestHost host, string? adminKey = McpTestHost.SiteAdminKey, string? bearer = null)
    {
        var response = await host.Http.SendAsync(Request(HttpMethod.Get, Path, adminKey, bearer));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        return (JsonDocument.Parse(text).RootElement, text);
    }

    private static string SignedInAdmin(McpTestHost host)
    {
        var accounts = host.Services.GetRequiredService<AccountService>();
        var admin = accounts.Register("Vini", 9291, null, "203.0.113.1").Value!;
        Assert.True(host.Services.GetRequiredService<IRoleStore>().Grant(admin.Account.Id, Roles.Admin));
        return admin.Token;
    }

    // Making a key: once, by the owner

    [Fact]
    public async Task TheOwner_MakesAKey_ItIsInThatAnswerOnly_AndItWorksAtOnce()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);

        var response = await host.Http.SendAsync(Request(HttpMethod.Post, Path, body: new { label = "Claude laptop", level = "read", expiry = "90d" }));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        var key = body.GetProperty("key").GetString()!;
        Assert.StartsWith("snk_read_", key);
        var entry = body.GetProperty("entry");
        Assert.Equal(("Claude laptop", "read", "page", "active"), (entry.GetProperty("label").GetString(), entry.GetProperty("level").GetString(),
            entry.GetProperty("source").GetString(), entry.GetProperty("state").GetString()));
        Assert.Equal(HttpStatusCode.OK, (await host.Http.SendAsync(Initialize(key))).StatusCode);
        var (_, list) = await ListAsync(host);
        var overview = await (await host.Http.SendAsync(Request(HttpMethod.Get, "/admin/mcp"))).Content.ReadAsStringAsync();
        Assert.DoesNotContain(key, list);
        Assert.DoesNotContain(key[..17], list);
        Assert.DoesNotContain(McpKeyFormat.HashOf(key), list, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(key, overview);
        Assert.DoesNotContain(host.Logs.Lines, line => line.Contains(key));
    }

    [Fact]
    public async Task ASignedInAdmin_SeesTheList_ButCannotMakeOrRevoke()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var (_, id) = await CreateAsync(host);
        var token = SignedInAdmin(host);

        var (list, _) = await ListAsync(host, adminKey: null, bearer: token);
        var make = await host.Http.SendAsync(Request(HttpMethod.Post, Path, adminKey: null, bearer: token, body: new { label = "Mine", level = "admin", expiry = "never" }));
        var revoke = await host.Http.SendAsync(Request(HttpMethod.Delete, $"{Path}/{id}", adminKey: null, bearer: token));

        Assert.False(list.GetProperty("canManage").GetBoolean());
        Assert.Contains(list.GetProperty("keys").EnumerateArray(), key => key.GetProperty("label").GetString() == "Claude laptop");
        foreach (var refused in new[] { make, revoke })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            var error = JsonDocument.Parse(await refused.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal("ownerOnly", error.GetProperty("error").GetString());
            Assert.Contains("site admin key", error.GetProperty("message").GetString());
        }
        var (owner, _) = await ListAsync(host);
        Assert.True(owner.GetProperty("canManage").GetBoolean());
        Assert.Single(owner.GetProperty("keys").EnumerateArray(), key => key.GetProperty("source").GetString() == "page" && key.GetProperty("state").GetString() == "active");
    }

    [Fact]
    public async Task AnMcpKey_NeverGetsIn_AsABearer_OrAsAnAdminKey_EvenAStoredAdminOne()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var (stored, id) = await CreateAsync(host);

        foreach (var key in new[] { McpTestHost.AdminKey, McpTestHost.ReadKey, stored })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await host.Http.SendAsync(Request(HttpMethod.Get, Path, adminKey: null, bearer: key))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await host.Http.SendAsync(Request(HttpMethod.Post, Path, adminKey: null, bearer: key,
                body: new { label = "Sneaky", level = "admin", expiry = "never" }))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await host.Http.SendAsync(Request(HttpMethod.Delete, $"{Path}/{id}", adminKey: null, bearer: key))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await host.Http.SendAsync(Request(HttpMethod.Get, Path, adminKey: key))).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Http.SendAsync(Request(HttpMethod.Get, Path, adminKey: null))).StatusCode);
        using var context = database.Factory.CreateDbContext();
        Assert.Single(context.McpKeys);
        Assert.Null(context.McpKeys.Single().RevokedAt);
    }

    // On and off without a restart

    [Fact]
    public async Task TheFirstKeyMade_SwitchesTheServerOn_AndRevokingTheLast_SwitchesItOff()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(SiteKeyOnly(), database.Factory);
        var off = await host.Http.SendAsync(Initialize("snk_admin_not-a-key-0123456789abcdefghijklmnopq"));
        Assert.Equal(HttpStatusCode.NotFound, off.StatusCode);
        Assert.Equal("", await off.Content.ReadAsStringAsync());

        var (key, id) = await CreateAsync(host);
        Assert.Equal(HttpStatusCode.OK, (await host.Http.SendAsync(Initialize(key))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Http.SendAsync(Initialize("snk_admin_wrong-0123456789abcdefghijklmnopqrstuv"))).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await host.Http.SendAsync(Request(HttpMethod.Delete, $"{Path}/{id}"))).StatusCode);
        var offAgain = await host.Http.SendAsync(Initialize(key));
        Assert.Equal(HttpStatusCode.NotFound, offAgain.StatusCode);
        Assert.Equal("", await offAgain.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ARevokedKey_GetsABare401_AtOnce_WhileAnotherKeyKeepsTheServerOn()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var (key, id) = await CreateAsync(host);

        await host.Http.SendAsync(Request(HttpMethod.Delete, $"{Path}/{id}"));
        var response = await host.Http.SendAsync(Initialize(key));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await host.Http.SendAsync(Request(HttpMethod.Delete, $"{Path}/{id}"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Http.SendAsync(Request(HttpMethod.Delete, $"{Path}/{Guid.NewGuid()}"))).StatusCode);
    }

    [Fact]
    public async Task AStoredReadKey_SeesTheReadToolsOnly_AndAStoredAdminKey_Writes_WithItsLabelInTheHistory()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var (reader, _) = await CreateAsync(host, "Reader bot", "read");
        var (writer, _) = await CreateAsync(host, "Claude laptop", "admin");
        await using var readClient = await host.ClientAsync(reader);
        await using var adminClient = await host.ClientAsync(writer);

        Assert.DoesNotContain(await readClient.ListToolsAsync(), tool => McpToolGate.WriteToolNames.Contains(tool.Name));
        var changes = new Dictionary<string, object?> { ["changes"] = new Dictionary<string, object> { ["damageMass"] = 6 } };
        var proposed = JsonDocument.Parse(McpTestHost.TextOf(await adminClient.CallToolAsync("change_zone", changes))).RootElement;
        await adminClient.CallToolAsync("change_zone", new Dictionary<string, object?>(changes) { ["confirm"] = proposed.GetProperty("confirmToken").GetString() });

        Assert.Equal(6, host.Store.Current.Config.WorldEvents.Zone.DamageMass);
        var entry = host.Services.GetRequiredService<McpChangeLog>().Page(0, 10).Items.Single(item => item.Tool == "change_zone");
        Assert.Equal(("admin", "Claude laptop"), (entry.KeyLevel, entry.KeyLabel));
        Assert.Contains(host.Logs.Lines, line => line.StartsWith("MCP gameplay change") && line.Contains("Claude laptop"));
        Assert.DoesNotContain(host.Logs.Lines, line => line.Contains(writer) || line.Contains(reader));
    }

    [Fact]
    public async Task AConfirmTokenOfAStoredKey_DoesNotWorkForAnotherKey()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var (stored, _) = await CreateAsync(host, "Stored admin", "admin");
        await using var storedClient = await host.ClientAsync(stored);
        await using var settingsClient = await host.ClientAsync(McpTestHost.AdminKey);
        var changes = new Dictionary<string, object?> { ["changes"] = new Dictionary<string, object> { ["damageMass"] = 6 } };
        var token = JsonDocument.Parse(McpTestHost.TextOf(await storedClient.CallToolAsync("change_zone", changes))).RootElement.GetProperty("confirmToken").GetString();

        var result = await settingsClient.CallToolAsync("change_zone", new Dictionary<string, object?>(changes) { ["confirm"] = token });

        Assert.True(result.IsError);
        Assert.Equal(4, host.Store.Current.Config.WorldEvents.Zone.DamageMass);
    }

    // The status of the MCP tab

    [Fact]
    public async Task TheStatus_CountsTheKeysOfTheSettingsAndTheStoredOnes()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        await CreateAsync(host, "A", "admin");
        await CreateAsync(host, "B", "read");
        await CreateAsync(host, "C", "read");

        var response = await host.Http.SendAsync(Request(HttpMethod.Get, "/admin/mcp"));
        var status = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("status");

        Assert.True(status.GetProperty("on").GetBoolean());
        Assert.Equal((3, 2), (status.GetProperty("keys").GetProperty("read").GetInt32(), status.GetProperty("keys").GetProperty("admin").GetInt32()));
        Assert.Equal((1, 1), (status.GetProperty("fromSettings").GetProperty("read").GetInt32(), status.GetProperty("fromSettings").GetProperty("admin").GetInt32()));
        Assert.Equal((2, 1), (status.GetProperty("stored").GetProperty("read").GetInt32(), status.GetProperty("stored").GetProperty("admin").GetInt32()));
    }

    [Fact]
    public async Task ServerHealth_SaysHowManyKeysOfEachLevelWork_AndNothingMore()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var (key, _) = await CreateAsync(host, "Reader", "read");
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var text = McpTestHost.TextOf(await client.CallToolAsync("server_health"));
        var health = JsonDocument.Parse(text).RootElement;

        Assert.Equal(["read", "admin"], health.GetProperty("activeKeys").EnumerateObject().Select(property => property.Name));
        Assert.Equal((2, 1), (health.GetProperty("activeKeys").GetProperty("read").GetInt32(), health.GetProperty("activeKeys").GetProperty("admin").GetInt32()));
        Assert.DoesNotContain("Reader", text);
        Assert.DoesNotContain(key[..12], text);
    }

    // No MCP tool manages keys

    [Fact]
    public async Task NoMcpTool_MakesListsOrRevokesKeys_ByNameOrDescription()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var tools = await client.ListToolsAsync();

        var (generatedRead, generatedWrite) = McpGeneratedToolsTests.GeneratedNames();
        Assert.Equal(McpToolGate.AllToolNames.Concat(generatedRead).Concat(generatedWrite).Order(StringComparer.Ordinal), tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));
        Assert.All(tools, tool =>
        {
            Assert.DoesNotContain("key", tool.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotMatch(KeyManagement(), tool.Description ?? "");
            Assert.DoesNotMatch(KeyManagement(), tool.ProtocolTool.InputSchema.GetRawText());
        });
    }

    [Fact]
    public async Task TheMcpHistoryTool_LeavesOutTheKeysMadeAndRevoked_WhileTheTabShowsThem()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var (key, id) = await CreateAsync(host, "Claude laptop");
        await host.Http.SendAsync(Request(HttpMethod.Delete, $"{Path}/{id}"));
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var text = McpTestHost.TextOf(await client.CallToolAsync("mcp_changes"));
        var tab = await (await host.Http.SendAsync(Request(HttpMethod.Get, "/admin/mcp"))).Content.ReadAsStringAsync();

        Assert.Equal(0, JsonDocument.Parse(text).RootElement.GetProperty("total").GetInt32());
        Assert.DoesNotContain("Claude laptop", text);
        Assert.DoesNotContain(key[..16], text);
        var history = JsonDocument.Parse(tab).RootElement.GetProperty("history");
        Assert.Equal(2, history.GetProperty("total").GetInt32());
        Assert.Equal([McpKeyAdmin.RevokeTool, McpKeyAdmin.CreateTool], history.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("tool").GetString()));
        Assert.All(history.GetProperty("items").EnumerateArray(), item => Assert.Contains("'Claude laptop'", item.GetProperty("summary").GetString()));
        Assert.DoesNotContain(key, tab);
    }

    [GeneratedRegex(@"(?i)(revok|new key|make (a |an )?(mcp )?key|creat\w* (a |an )?(mcp )?key|list\w* (of )?(the )?(mcp )?keys|key prefix|snk_|mcp/keys)")]
    private static partial Regex KeyManagement();

    // Without the table, or without a database

    [Fact]
    public async Task WithoutTheTable_TheSettingsKeysWorkAsBefore_TheListSaysWhy_AndMakingIsRefusedInPlainWords_NeverA500()
    {
        await using var host = await McpTestHost.StartAsync(database: new EmptyDatabaseFactory());

        var (list, _) = await ListAsync(host);
        var make = await host.Http.SendAsync(Request(HttpMethod.Post, Path, body: new { label = "Too soon", level = "admin", expiry = "never" }));
        var revoke = await host.Http.SendAsync(Request(HttpMethod.Delete, $"{Path}/{Guid.NewGuid()}"));
        var overview = await host.Http.SendAsync(Request(HttpMethod.Get, "/admin/mcp"));

        Assert.False(list.GetProperty("available").GetBoolean());
        Assert.Contains("McpKeys migration", list.GetProperty("note").GetString());
        Assert.Equal(["admin-1", "read-1"], list.GetProperty("keys").EnumerateArray().Select(key => key.GetProperty("label").GetString()));
        Assert.Equal(HttpStatusCode.Conflict, make.StatusCode);
        Assert.Contains("McpKeys migration", await make.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.OK, overview.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Http.SendAsync(Initialize(McpTestHost.AdminKey))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Http.SendAsync(Initialize("snk_admin_wrong-0123456789abcdefghijklmnopqrstuv"))).StatusCode);
    }

    [Fact]
    public async Task WithoutTheTableAndWithNoSettingsKey_TheEndpointIs404AsBefore()
    {
        await using var host = await McpTestHost.StartAsync(SiteKeyOnly(), new EmptyDatabaseFactory());

        Assert.Equal(HttpStatusCode.NotFound, (await host.Http.SendAsync(Initialize(McpTestHost.SiteAdminKey))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Http.SendAsync(Request(HttpMethod.Get, Path))).StatusCode);
    }

    [Fact]
    public async Task WithoutADatabase_TheListSaysWhy_AndMakingIsRefused()
    {
        await using var host = await McpTestHost.StartAsync();

        var (list, _) = await ListAsync(host);
        var make = await host.Http.SendAsync(Request(HttpMethod.Post, Path, body: new { label = "No db", level = "read", expiry = "never" }));

        Assert.False(list.GetProperty("available").GetBoolean());
        Assert.Contains("No database", list.GetProperty("note").GetString());
        Assert.Equal(HttpStatusCode.Conflict, make.StatusCode);
        Assert.Equal("unavailable", JsonDocument.Parse(await make.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
    }

    [Fact]
    public async Task ABadRequest_IsRefusedInPlainWords_AndTheLimitsAreInTheList()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);

        var noLabel = await host.Http.SendAsync(Request(HttpMethod.Post, Path, body: new { label = " ", level = "admin", expiry = "never" }));
        var badLevel = await host.Http.SendAsync(Request(HttpMethod.Post, Path, body: new { label = "X", level = "owner", expiry = "never" }));
        var badExpiry = await host.Http.SendAsync(Request(HttpMethod.Post, Path, body: new { label = "X", level = "read", expiry = "7d" }));
        await CreateAsync(host, "Taken");
        var taken = await host.Http.SendAsync(Request(HttpMethod.Post, Path, body: new { label = "taken", level = "read", expiry = "never" }));
        var (list, _) = await ListAsync(host);

        Assert.Equal("invalidLabel", JsonDocument.Parse(await noLabel.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
        Assert.Equal("invalidLevel", JsonDocument.Parse(await badLevel.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
        Assert.Equal("invalidExpiry", JsonDocument.Parse(await badExpiry.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("labelTaken", JsonDocument.Parse(await taken.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
        var limits = list.GetProperty("limits");
        Assert.Equal((20, 32), (limits.GetProperty("maxActive").GetInt32(), limits.GetProperty("maxLabel").GetInt32()));
        Assert.Equal(["never", "30d", "90d", "1y"], limits.GetProperty("expiries").EnumerateArray().Select(item => item.GetString()));
    }

    /// <summary>A database without tables: the migration was not applied.</summary>
    private sealed class EmptyDatabaseFactory : IDbContextFactory<SnakeDbContext>
    {
        private readonly Microsoft.Data.Sqlite.SqliteConnection _keeper;
        private readonly DbContextOptions<SnakeDbContext> _options;

        public EmptyDatabaseFactory()
        {
            var connectionString = $"Data Source=file:empty-{Guid.NewGuid():N}?mode=memory&cache=shared";
            _keeper = new Microsoft.Data.Sqlite.SqliteConnection(connectionString);
            _keeper.Open();
            _options = new DbContextOptionsBuilder<SnakeDbContext>().UseSqlite(connectionString).Options;
        }

        public SnakeDbContext CreateDbContext() => new(_options);
    }
}
