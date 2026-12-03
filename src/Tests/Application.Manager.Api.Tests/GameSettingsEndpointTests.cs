using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Mcp;
using Domain.Game.Rules;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The routes of the Rules tab (docs/research/CONFIG_ENGINE.md, 3a) over HTTP, with the admin auth: shapes and status codes exactly as
/// <c>useGameSettings.ts</c> reads them, and the old whole-config <c>PUT /admin/gameplay</c> keeping the groups it does not carry.
/// </summary>
public sealed class GameSettingsEndpointTests
{
    private static HttpRequestMessage Request(HttpMethod method, string path, object? body = null, string? adminKey = McpTestHost.SiteAdminKey, string? bearer = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body is not null) request.Content = JsonContent.Create(body);
        return request;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(McpTestHost host, HttpRequestMessage request)
    {
        var response = await host.Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        // The auth filter answers in plain words, not JSON.
        return (response.StatusCode, text.StartsWith('{') ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    private static async Task<string> RevisionAsync(McpTestHost host)
        => (await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/settings"))).Body.GetProperty("revision").GetString()!;

    private static string Token(McpTestHost host, string role)
    {
        var accounts = host.Services.GetRequiredService<AccountService>();
        var registered = accounts.Register(role == Roles.Owner ? "Owner" : "Vini", role == Roles.Owner ? 1111 : 9291, null, role == Roles.Owner ? "203.0.113.2" : "203.0.113.1").Value!;
        if (role != "") Assert.True(host.Services.GetRequiredService<IRoleStore>().Grant(registered.Account.Id, role));
        return registered.Token;
    }

    [Fact]
    public async Task Schema_HasTheCategoriesAndEverySetting_InTheContractShape()
    {
        await using var host = await McpTestHost.StartAsync();

        var (status, body) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/schema"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Shots", body.GetProperty("categories").EnumerateArray().Select(entry => entry.GetString()));
        var cost = body.GetProperty("settings").EnumerateArray().Single(entry => entry.GetProperty("key").GetString() == "snakeRules.shotCostMass");
        Assert.Equal("Shots", cost.GetProperty("category").GetString());
        Assert.Equal("integer", cost.GetProperty("type").GetString());
        Assert.Equal("live", cost.GetProperty("applies").GetString());
        Assert.Equal(1, cost.GetProperty("default").GetDouble());
        Assert.Equal(1000, cost.GetProperty("max").GetDouble());
        Assert.Equal("mass", cost.GetProperty("unit").GetString());
        Assert.False(cost.GetProperty("advanced").GetBoolean());
        Assert.False(cost.TryGetProperty("ownerOnly", out _));
        var exponent = body.GetProperty("settings").EnumerateArray().Single(entry => entry.GetProperty("key").GetString() == "massDamage.sizeRatioExponent");
        Assert.Equal("number", exponent.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Settings_HasTheRevision_TheValues_AndTheDefaults_ByKey()
    {
        await using var host = await McpTestHost.StartAsync();

        var (status, body) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/settings"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(host.Store.Current.Revision, body.GetProperty("revision").GetString());
        Assert.Equal(0.08, body.GetProperty("values").GetProperty("massDamage.bodyShare").GetDouble());
        Assert.Equal(250, body.GetProperty("defaults").GetProperty("snakeRules.shotCooldownMilliseconds").GetDouble());
    }

    [Fact]
    public async Task Patch_Saves_AndAnswersAsGet_400WithErrorsByKey_409WhenTheRevisionMovedOn()
    {
        await using var host = await McpTestHost.StartAsync();
        var revision = await RevisionAsync(host);

        var (saved, savedBody) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.shotCostMass", value = 2 } } }));
        var (invalid, invalidBody) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = savedBody.GetProperty("revision").GetString(), changes = new object[] { new { key = "snakeRules.shotCostMass", value = 2.5 } } }));
        var (stale, staleBody) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.shotCostMass", value = 3 } } }));

        Assert.Equal(HttpStatusCode.OK, saved);
        Assert.NotEqual(revision, savedBody.GetProperty("revision").GetString());
        Assert.Equal(2, savedBody.GetProperty("values").GetProperty("snakeRules.shotCostMass").GetDouble());
        Assert.True(savedBody.TryGetProperty("defaults", out _));
        Assert.Equal(HttpStatusCode.BadRequest, invalid);
        var error = invalidBody.GetProperty("errors").EnumerateArray().Single();
        Assert.Equal("snakeRules.shotCostMass", error.GetProperty("key").GetString());
        Assert.False(string.IsNullOrEmpty(error.GetProperty("message").GetString()));
        Assert.Equal(HttpStatusCode.Conflict, stale);
        Assert.Equal("revisionChanged", staleBody.GetProperty("error").GetString());
        Assert.Equal(host.Store.Current.Revision, staleBody.GetProperty("revision").GetString());
        Assert.Equal(2, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public async Task Check_Is200WithTheErrors_EmptyWhenFine_AndSavesNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current.Revision;

        var (badStatus, bad) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/check",
            new { changes = new object[] { new { key = "massDamage.headShare", value = 5 }, new { key = "nope.nothing", value = 1 } } }));
        var (fineStatus, fine) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/check",
            new { changes = new object[] { new { key = "massDamage.headShare", value = 0.3 } } }));

        Assert.Equal(HttpStatusCode.OK, badStatus);
        Assert.Equal(["massDamage.headShare", "nope.nothing"], bad.GetProperty("errors").EnumerateArray().Select(entry => entry.GetProperty("key").GetString()).Order());
        Assert.Equal(HttpStatusCode.OK, fineStatus);
        Assert.Empty(fine.GetProperty("errors").EnumerateArray());
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Fact]
    public async Task Reset_PutsACategoryBack_AndAnswersAsPatch_409OnAStaleRevision()
    {
        await using var host = await McpTestHost.StartAsync();
        var first = await RevisionAsync(host);
        var (_, changed) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = first, changes = new object[] { new { key = "massDamage.bodyShare", value = 0.2 } } }));

        var (stale, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/reset", new { expectedRevision = first, category = "Damage" }));
        var (status, body) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/reset",
            new { expectedRevision = changed.GetProperty("revision").GetString(), category = "Damage" }));
        var (nothing, nothingBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/reset", new { expectedRevision = body.GetProperty("revision").GetString() }));

        Assert.Equal(HttpStatusCode.Conflict, stale);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(0.08, body.GetProperty("values").GetProperty("massDamage.bodyShare").GetDouble());
        Assert.Equal(HttpStatusCode.BadRequest, nothing);
        Assert.Single(nothingBody.GetProperty("errors").EnumerateArray());
    }

    [Fact]
    public async Task AChangeOnThePage_IsInTheChangeLog_ByChannelAndRole_NeverAnAccount()
    {
        using var database = new Persistence.PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var admin = Token(host, Roles.Admin);
        var revision = await RevisionAsync(host);

        var (status, _) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.turnRateDegreesPerSecond", value = 300 } } }, adminKey: null, bearer: admin));

        Assert.Equal(HttpStatusCode.OK, status);
        var entry = host.Services.GetRequiredService<Application.Manager.Api.Mcp.McpChangeLog>().Page(0, 10, withAdminPage: false).Items.Single();
        Assert.Equal(("admin", "admin", "change_game_settings"), (entry.KeyLevel, entry.KeyLabel, entry.Tool));
        Assert.Contains("snakeRules.turnRateDegreesPerSecond: from 360 to 300.", entry.Summary);
        Assert.DoesNotContain("Vini", JsonSerializer.Serialize(entry));
    }

    [Theory]
    [InlineData("GET", "/admin/gameplay/schema")]
    [InlineData("GET", "/admin/gameplay/settings")]
    [InlineData("PATCH", "/admin/gameplay/settings")]
    [InlineData("POST", "/admin/gameplay/settings/check")]
    [InlineData("POST", "/admin/gameplay/settings/reset")]
    public async Task EveryRoute_NeedsAnAdmin_401WithoutOne_403ForAPlayer_401ForAnMcpKey(string method, string path)
    {
        await using var host = await McpTestHost.StartAsync();
        var player = Token(host, "");
        var body = new { expectedRevision = "x", changes = Array.Empty<object>() };

        var (nobody, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: null));
        var (wrongKey, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: "not-the-key"));
        var (mcpKey, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: McpTestHost.AdminKey));
        var (plain, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: null, bearer: player));

        Assert.Equal(HttpStatusCode.Unauthorized, nobody);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKey);
        Assert.Equal(HttpStatusCode.Unauthorized, mcpKey);
        Assert.Equal(HttpStatusCode.Forbidden, plain);
    }

    [Fact]
    public async Task ASignedInAdmin_AndAnOwner_GetIn()
    {
        await using var host = await McpTestHost.StartAsync();

        var (admin, _) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/settings", adminKey: null, bearer: Token(host, Roles.Admin)));
        var (owner, _) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/schema", adminKey: null, bearer: Token(host, Roles.Owner)));

        Assert.Equal(HttpStatusCode.OK, admin);
        Assert.Equal(HttpStatusCode.OK, owner);
    }

    // The old whole-config save

    [Fact]
    public async Task Put_WithoutTheGroups_KeepsTheStoredOnes_WithThemSavesThem()
    {
        await using var host = await McpTestHost.StartAsync();
        var revision = await RevisionAsync(host);
        await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.shotCostMass", value = 7 }, new { key = "massDamage.headMinimum", value = 15 } } }));
        var whole = JsonSerializer.SerializeToNode(host.Store.Current.Config, GameplayConfig.Json)!.AsObject();
        whole.Remove("snakeRules");
        whole.Remove("massDamage");
        whole["rooms"]!["emptyPrivateRoomMinutes"] = 12;

        var (kept, _) = await SendAsync(host, new HttpRequestMessage(HttpMethod.Put, "/admin/gameplay")
        {
            Headers = { { AdminAuth.HeaderName, McpTestHost.SiteAdminKey } },
            Content = new StringContent(whole.ToJsonString(), System.Text.Encoding.UTF8, "application/json"),
        });

        Assert.Equal(HttpStatusCode.OK, kept);
        Assert.Equal(12, host.Store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
        Assert.Equal(7, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(15, host.Store.Current.Config.MassDamage.HeadMinimum);

        whole["snakeRules"] = JsonSerializer.SerializeToNode(new SnakeRulesOptions { ShotCostMass = 9 }, GameplayConfig.Json);
        var (sent, _) = await SendAsync(host, new HttpRequestMessage(HttpMethod.Put, "/admin/gameplay")
        {
            Headers = { { AdminAuth.HeaderName, McpTestHost.SiteAdminKey } },
            Content = new StringContent(whole.ToJsonString(), System.Text.Encoding.UTF8, "application/json"),
        });

        Assert.Equal(HttpStatusCode.OK, sent);
        Assert.Equal(9, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(15, host.Store.Current.Config.MassDamage.HeadMinimum);
    }
}
