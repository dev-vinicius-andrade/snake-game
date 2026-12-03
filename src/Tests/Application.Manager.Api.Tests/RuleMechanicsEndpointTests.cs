using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Mcp;
using Domain.Game.Rules;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The routes of the Mechanics tab (docs/RULE_MECHANICS.md) over HTTP with the admin auth, in the contract's shapes, and the whole-config saves (the old
/// Gameplay tab, an import) keeping the stored rule mechanics when they do not carry them.
/// </summary>
public sealed class RuleMechanicsEndpointTests
{
    private static HttpRequestMessage Request(HttpMethod method, string path, object? body = null, string? adminKey = McpTestHost.SiteAdminKey)
    {
        var request = new HttpRequestMessage(method, path);
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        if (body is not null) request.Content = new StringContent(body as string ?? JsonSerializer.Serialize(body, GameplayConfig.Json), System.Text.Encoding.UTF8, "application/json");
        return request;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(McpTestHost host, HttpRequestMessage request)
    {
        var response = await host.Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.StartsWith('{') || text.StartsWith('[') ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    private static void Store(McpTestHost host, params RuleMechanicDefinition[] rules)
        => host.Store.Update(host.Store.Current.Config with { RuleMechanics = rules.ToList() });

    private static string[] Problems(JsonElement body) => body.GetProperty("problems").EnumerateArray().Select(problem => problem.GetString()!).ToArray();

    // The whole-config saves keep the rule mechanics

    [Fact]
    public async Task GameplayPut_WithoutRuleMechanics_KeepsTheStoredOnes_WithThemSavesThem()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());
        var whole = JsonSerializer.SerializeToNode(host.Store.Current.Config, GameplayConfig.Json)!.AsObject();
        whole.Remove("ruleMechanics");
        whole["rooms"]!["emptyPrivateRoomMinutes"] = 12;

        var (kept, _) = await SendAsync(host, Request(HttpMethod.Put, "/admin/gameplay", whole.ToJsonString()));

        Assert.Equal(HttpStatusCode.OK, kept);
        Assert.Equal(12, host.Store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
        Assert.Equal("giant-slayer", Assert.Single(host.Store.Current.Config.RuleMechanics).Id);

        whole["ruleMechanics"] = JsonSerializer.SerializeToNode(new[] { RuleMechanicSamples.ZoneTax() }, GameplayConfig.Json);
        var (sent, _) = await SendAsync(host, Request(HttpMethod.Put, "/admin/gameplay", whole.ToJsonString()));

        Assert.Equal(HttpStatusCode.OK, sent);
        Assert.Equal("zone-tax", Assert.Single(host.Store.Current.Config.RuleMechanics).Id);
    }

    [Fact]
    public async Task AnImportOfTheGameSettings_KeepsTheRuleMechanics()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer(), RuleMechanicSamples.ZoneTax());
        var (_, file) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/export"));
        var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(file.GetProperty("values").GetRawText())!;
        values["snakeRules.shotCostMass"] = JsonSerializer.SerializeToElement(3);

        var (status, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/import",
            new { expectedRevision = host.Store.Current.Revision, format = file.GetProperty("format").GetString(), version = file.GetProperty("version").GetInt32(), values }));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(3, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(["giant-slayer", "zone-tax"], host.Store.Current.Config.RuleMechanics.Select(rule => rule.Id));
    }
}
