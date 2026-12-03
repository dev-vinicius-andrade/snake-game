using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Mcp;
using Library.Commons.Api.Contants;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Tests.Shared;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The manager's half of the config engine's end-to-end check (docs/research/CONFIG_ENGINE.md, section 3: the "done when" of phases 6 and 7), over the real
/// routes and the real MCP JSON-RPC of a manager without a database (its stores in memory): a change made through MCP, seen on the Rules tab's route,
/// served to the game servers by <c>GET /gameplay</c> exactly as the shared fixture says (<see cref="ConfigEngineFeed"/>), put back on the Rules tab's route,
/// and read back through MCP. The game server's half (<c>Application.Game.Server.Tests.ConfigEngineEndToEndTests</c>) feeds that same document to the
/// game server and proves it in the game.
/// </summary>
public sealed class ConfigEngineEndToEndTests
{
    // Test values only, made up for these tests: the key the game servers call the manager with.
    private const string GameServerKey = "test-e2e-game-server-key-0123456789abcdefghijklmnop";

    private const string ShotCostKey = "snakeRules.shotCostMass";

    /// <summary>
    /// A manager in memory with an admin-level MCP key this test makes. Without a database the admin page cannot make keys (<c>/admin/mcp/keys</c> answers
    /// "No database"), so the key goes in the manager's settings, the way keys are configured there; a fresh test value each run, never a real one.
    /// </summary>
    private static async Task<(McpTestHost Host, string McpAdminKey)> StartAsync()
    {
        var mcpAdminKey = "test-e2e-mcp-admin-" + Guid.NewGuid().ToString("N");
        var host = await McpTestHost.StartAsync(new Dictionary<string, string?>
        {
            [McpKeyRing.ReadKeysKey + ":0"] = McpTestHost.ReadKey,
            [McpKeyRing.AdminKeysKey + ":0"] = mcpAdminKey,
            ["AuthConfiguration:AdminApiKeys:0"] = McpTestHost.SiteAdminKey,
            ["AuthConfiguration:ApiKeys:0"] = GameServerKey,
        });
        return (host, mcpAdminKey);
    }

    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement.Clone();

    /// <summary>A write tool's two calls; the first must change nothing and ask for the confirmation the second gives.</summary>
    private static async Task<JsonElement> TwoCallsAsync(McpTestHost host, McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var revision = host.Store.Current.Revision;
        var proposed = await client.CallToolAsync(tool, arguments);
        Assert.True(proposed.IsError is not true, McpTestHost.TextOf(proposed));
        var plan = Json(proposed);
        Assert.Equal("needs_confirmation", plan.GetProperty("status").GetString());
        Assert.Equal(revision, host.Store.Current.Revision);
        var applied = await client.CallToolAsync(tool, new Dictionary<string, object?>(arguments) { ["confirm"] = plan.GetProperty("confirmToken").GetString() });
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        return Json(applied);
    }

    /// <summary>A Rules tab request, with the site admin key as the admin page sends it (<c>useGameSettings.ts</c>).</summary>
    private static async Task<(HttpStatusCode Status, JsonElement Body)> RulesTabAsync(McpTestHost host, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, "/admin/gameplay/" + path);
        request.Headers.Add(AdminAuth.HeaderName, McpTestHost.SiteAdminKey);
        if (body is not null) request.Content = JsonContent.Create(body);
        var response = await host.Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.StartsWith('{') ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    /// <summary><c>GET /gameplay</c> with the game servers' key, as <c>ManagementApiService.GetGameplayJsonAsync</c> asks it: the raw text it hands the applier.</summary>
    private static async Task<string> GameServerFeedAsync(McpTestHost host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/gameplay");
        request.Headers.Add(AuthConstants.ApiKeyHeaderName, GameServerKey);
        var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static string RevisionOf(string feed) => JsonDocument.Parse(feed).RootElement.GetProperty("revision").GetString()!;

    // Phase 6: change by MCP, see it on the page, prove it in a game-server test, revert on the page, read the revert by MCP

    [Fact]
    public async Task ShotCost_ChangedByMcp_ShowsOnTheRulesTab_IsWhatTheGameServersAreServed_RevertedOnTheRulesTab_AndReadBackByMcp()
    {
        var fixture = ConfigEngineFeed.Fixture(ConfigEngineFeed.ShotCostFixture);
        var newCost = ConfigEngineFeed.ChangesOf(fixture)["snakeRules"]!["shotCostMass"]!.GetValue<long>();
        var (host, mcpAdminKey) = await StartAsync();
        await using var _ = host;
        await using var mcp = await host.ClientAsync(mcpAdminKey);
        var (_, before) = await RulesTabAsync(host, HttpMethod.Get, "settings");
        var defaultCost = before.GetProperty("defaults").GetProperty(ShotCostKey).GetInt64();
        Assert.NotEqual(defaultCost, newCost);
        Assert.Equal(defaultCost, before.GetProperty("values").GetProperty(ShotCostKey).GetInt64());

        // A. Changed through MCP: the generated tool of the Shots category, two calls, with the admin-level key.
        var applied = await TwoCallsAsync(host, mcp, "change_rules_shots", Args(("shotCostMass", newCost)));
        Assert.Equal("applied", applied.GetProperty("status").GetString());

        // B. Seen on the page: the route the Rules tab reads (GET /admin/gameplay/settings) has the new value, the default beside it.
        var (pageStatus, page) = await RulesTabAsync(host, HttpMethod.Get, "settings");
        Assert.Equal(HttpStatusCode.OK, pageStatus);
        Assert.Equal(newCost, page.GetProperty("values").GetProperty(ShotCostKey).GetInt64());
        Assert.Equal(defaultCost, page.GetProperty("defaults").GetProperty(ShotCostKey).GetInt64());
        Assert.NotEqual(before.GetProperty("revision").GetString(), page.GetProperty("revision").GetString());

        // C, the manager's half: the game servers are served exactly the shared fixture's feed, which the game server's half proves in the game.
        var changedFeed = await GameServerFeedAsync(host);
        Assert.Equal(page.GetProperty("revision").GetString(), RevisionOf(changedFeed));
        Assert.Equal(ConfigEngineFeed.ConfigAsRead(ConfigEngineFeed.Feed("any", fixture)), ConfigEngineFeed.ConfigAsRead(changedFeed));

        // D. Put back on the page: the Rules tab's reset of one setting (POST /admin/gameplay/settings/reset { expectedRevision, keys }).
        var (resetStatus, reset) = await RulesTabAsync(host, HttpMethod.Post, "settings/reset",
            new { expectedRevision = page.GetProperty("revision").GetString(), keys = new[] { ShotCostKey } });
        Assert.Equal(HttpStatusCode.OK, resetStatus);
        Assert.Equal(defaultCost, reset.GetProperty("values").GetProperty(ShotCostKey).GetInt64());
        var revertedFeed = await GameServerFeedAsync(host);
        Assert.Equal(ConfigEngineFeed.ConfigAsRead(ConfigEngineFeed.Defaults("any")), ConfigEngineFeed.ConfigAsRead(revertedFeed));

        // E. Read back through MCP: the category's read tool has the default again, not marked changed, at the revision of the reset.
        var read = Json(await mcp.CallToolAsync("rules_shots", Args()));
        Assert.Equal(reset.GetProperty("revision").GetString(), read.GetProperty("revision").GetString());
        var cost = read.GetProperty("settings").EnumerateArray().Single(row => row.GetProperty("key").GetString() == ShotCostKey);
        Assert.Equal(defaultCost, cost.GetProperty("value").GetInt64());
        Assert.False(cost.GetProperty("changed").GetBoolean());
        var generic = Json(await mcp.CallToolAsync("game_settings", Args(("key", ShotCostKey))));
        Assert.Contains(defaultCost.ToString(System.Globalization.CultureInfo.InvariantCulture), generic.GetRawText());
    }

    // Phase 7: the example rule of 3c made by MCP in Trial; bad rules refused

    [Fact]
    public async Task TheExampleRule_MadeByMcpInTrial_IsListed_GetsItsOwnTools_AndIsWhatTheGameServersAreServed()
    {
        var fixture = ConfigEngineFeed.Fixture(ConfigEngineFeed.GiantSlayerFixture);
        var written = ConfigEngineFeed.ChangesOf(fixture)["ruleMechanics"]![0]!;
        var rule = JsonSerializer.Deserialize<Dictionary<string, object?>>(written.ToJsonString())!;
        var (host, mcpAdminKey) = await StartAsync();
        await using var _ = host;
        await using var mcp = await host.ClientAsync(mcpAdminKey);

        var check = Json(await mcp.CallToolAsync("check_rule_mechanic", Args(("rule", rule))));
        Assert.True(check.GetProperty("valid").GetBoolean(), check.GetRawText());
        var applied = await TwoCallsAsync(host, mcp, "save_rule_mechanic", Args(("rule", rule)));

        Assert.Equal("applied", applied.GetProperty("status").GetString());
        var listed = Json(await mcp.CallToolAsync("rule_mechanics", Args())).GetProperty("rules").EnumerateArray().Single();
        Assert.Equal(("giant-slayer", "Trial"), (listed.GetProperty("id").GetString(), listed.GetProperty("status").GetString()));
        var tools = (await mcp.ListToolsAsync()).Select(tool => tool.Name).ToList();
        Assert.Contains("rule_giant_slayer", tools);
        Assert.Contains("change_rule_giant_slayer", tools);
        // The manager's half of the game-server proof: the game servers are served exactly the shared fixture's feed.
        var feed = await GameServerFeedAsync(host);
        Assert.Equal(host.Store.Current.Revision, RevisionOf(feed));
        Assert.Equal(ConfigEngineFeed.ConfigAsRead(ConfigEngineFeed.Feed("any", fixture)), ConfigEngineFeed.ConfigAsRead(feed));
    }

    [Theory]
    [InlineData("when", "otherMass >= 2 * mas")]
    [InlineData("trigger", "Teleport")]
    [InlineData("chance", 2)]
    [InlineData("cooldownSeconds", 3601)]
    public async Task ABadRule_IsRefusedByMcp_WithAnError_AndNothingReachesTheGameServers(string field, object value)
    {
        var fixture = ConfigEngineFeed.Fixture(ConfigEngineFeed.GiantSlayerFixture);
        var rule = JsonSerializer.Deserialize<Dictionary<string, object?>>(ConfigEngineFeed.ChangesOf(fixture)["ruleMechanics"]![0]!.ToJsonString())!;
        rule[field] = value;
        var (host, mcpAdminKey) = await StartAsync();
        await using var _ = host;
        await using var mcp = await host.ClientAsync(mcpAdminKey);
        var revision = host.Store.Current.Revision;
        var feedBefore = await GameServerFeedAsync(host);

        var refused = await mcp.CallToolAsync("save_rule_mechanic", Args(("rule", rule)));

        Assert.True(refused.IsError, McpTestHost.TextOf(refused));
        Assert.Contains(field, McpTestHost.TextOf(refused), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(revision, host.Store.Current.Revision);
        Assert.Empty(host.Store.Current.Config.RuleMechanics);
        Assert.Equal(feedBefore, await GameServerFeedAsync(host));
    }
}
