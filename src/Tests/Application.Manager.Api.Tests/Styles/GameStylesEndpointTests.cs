using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Mcp;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Manager.Api.Tests.Styles;

/// <summary>The routes of the game styles over HTTP with the admin auth (docs/GAME_STYLES.md): list, one style with its diff, apply, export, refresh.</summary>
public sealed class GameStylesEndpointTests
{
    private readonly MemoryGameStylesSource _source = new();

    private Task<McpTestHost> StartAsync() => McpTestHost.StartAsync(configure: services => services.AddSingleton<IGameStylesSource>(_source));

    private static HttpRequestMessage Request(HttpMethod method, string path, object? body = null, string? adminKey = McpTestHost.SiteAdminKey, string? bearer = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body is not null) request.Content = JsonContent.Create(body);
        return request;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body, string Text)> SendAsync(McpTestHost host, HttpRequestMessage request)
    {
        var response = await host.Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.StartsWith('{') ? JsonDocument.Parse(text).RootElement.Clone() : default, text);
    }

    [Fact]
    public async Task TheList_HasEveryStyle_WithNamesValidityAndErrors_AndWhereTheyComeFrom()
    {
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { ["snakeRules.shotCostMass"] = 3 }));
        _source.Add(GameStyleFiles.Read("bad.json", "{", "s9"));
        _source.Stale = true;
        await using var host = await StartAsync();

        var (status, body, _) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/styles"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(body.GetProperty("stale").GetBoolean());
        Assert.Equal("owner/repo@main:game-styles", body.GetProperty("source").GetString());
        var styles = body.GetProperty("styles").EnumerateArray().ToList();
        Assert.Equal(("wild", "Name", "Nome", true), (styles[0].GetProperty("id").GetString(), styles[0].GetProperty("name").GetProperty("en").GetString(),
            styles[0].GetProperty("name").GetProperty("pt").GetString(), styles[0].GetProperty("valid").GetBoolean()));
        Assert.False(styles[1].GetProperty("valid").GetBoolean());
        Assert.Contains("not JSON", styles[1].GetProperty("errors")[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task OneStyle_HasItsSettingsRulesAndDiff_AndAnUnknownOneIs404()
    {
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { ["snakeRules.shotCostMass"] = 3 }, [RuleMechanicSamples.GiantSlayer()]));
        await using var host = await StartAsync();

        var (status, body, _) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/styles/wild"));
        var (unknown, unknownBody, _) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/styles/nope"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(3, body.GetProperty("settings").GetProperty("snakeRules.shotCostMass").GetInt32());
        Assert.Equal("Kill", body.GetProperty("ruleMechanics")[0].GetProperty("trigger").GetString());
        var diff = body.GetProperty("diff");
        Assert.Equal(1, diff.GetProperty("settingsChanged").GetInt32());
        Assert.Equal(("snakeRules.shotCostMass", 1, 3), (diff.GetProperty("settings")[0].GetProperty("key").GetString(), diff.GetProperty("settings")[0].GetProperty("old").GetInt32(),
            diff.GetProperty("settings")[0].GetProperty("new").GetInt32()));
        Assert.Equal("giant-slayer", diff.GetProperty("rulesAdded")[0].GetString());
        Assert.Equal(host.Store.Current.Revision, diff.GetProperty("revision").GetString());
        Assert.False(diff.GetProperty("ownerOnlyKept").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, unknown);
        Assert.Equal("unknownStyle", unknownBody.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Apply_SavesOnTheRevision_AnswersAsAPatch_And409OnAStaleOneOrAChangedFile()
    {
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { ["snakeRules.shotCostMass"] = 3 }, [RuleMechanicSamples.GiantSlayer()], sha: "s1"));
        _source.Add(GameStyleFiles.Read("bad.json", GameStyleTestFiles.Style("bad", new Dictionary<string, object> { ["snakeRules.shotCostMass"] = -1 })));
        await using var host = await StartAsync();
        var stale = host.Store.Current.Revision;
        host.Store.Update(host.Store.Current.Config);

        var (staleStatus, staleBody, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/styles/wild/apply", new { expectedRevision = stale }));
        var (changed, changedBody, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/styles/wild/apply", new { expectedRevision = host.Store.Current.Revision, sha = "s0" }));
        var (bad, badBody, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/styles/bad/apply", new { expectedRevision = host.Store.Current.Revision }));
        var (unknown, _, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/styles/nope/apply", new { expectedRevision = host.Store.Current.Revision }));
        var (status, body, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/styles/wild/apply", new { expectedRevision = host.Store.Current.Revision, sha = "s1" }));

        Assert.Equal(HttpStatusCode.Conflict, staleStatus);
        Assert.Equal("revisionChanged", staleBody.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.Conflict, changed);
        Assert.Equal(("styleChanged", "s1"), (changedBody.GetProperty("error").GetString(), changedBody.GetProperty("sha").GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, bad);
        Assert.Equal("snakeRules.shotCostMass", badBody.GetProperty("errors")[0].GetProperty("key").GetString());
        Assert.Equal(HttpStatusCode.NotFound, unknown);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(host.Store.Current.Revision, body.GetProperty("revision").GetString());
        Assert.Equal(3, body.GetProperty("values").GetProperty("snakeRules.shotCostMass").GetInt32());
        Assert.Equal("Rule mechanic 'giant-slayer' added.", body.GetProperty("ruleMechanics")[0].GetString());
        Assert.Equal(3, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal("giant-slayer", host.Store.Current.Config.RuleMechanics.Single().Id);
    }

    [Fact]
    public async Task Export_IsTheStyleFileOfTheConfigInForce_ThatReadsBackValid_And400ForABadId()
    {
        await using var host = await StartAsync();
        host.Services.GetRequiredService<RuleMechanicsAdmin>().Save(RuleMechanicSamples.GiantSlayer(), new GameSettingsActor(GameSettingsChannels.Admin, "owner"));

        var response = await host.Http.SendAsync(Request(HttpMethod.Get, "/admin/gameplay/styles/export?id=event-night&nameEn=Event%20night&namePt=Noite%20de%20evento"));
        var text = await response.Content.ReadAsStringAsync();
        var (bad, badBody, _) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/styles/export?id=Bad%20Id"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var entry = GameStyleFiles.Read("event-night.json", text);
        Assert.True(entry.Valid, string.Join(" ", entry.Errors.Select(error => error.Message)));
        Assert.Equal(("Event night", "Noite de evento"), (entry.Name.En, entry.Name.Pt));
        Assert.Contains("bots.targetSnakes", text);
        Assert.Equal("giant-slayer", entry.Style!.RuleMechanics.Single().Id);
        Assert.Equal(HttpStatusCode.BadRequest, bad);
        Assert.Equal("id", badBody.GetProperty("errors")[0].GetProperty("key").GetString());
    }

    [Fact]
    public async Task Refresh_ReadsTheStylesAgain_AndAnswersAsTheList()
    {
        _source.Add(GameStyleTestFiles.Entry("wild"));
        await using var host = await StartAsync();

        var (status, body, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/styles/refresh"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(1, _source.Refreshes);
        Assert.Equal("wild", body.GetProperty("styles")[0].GetProperty("id").GetString());
    }

    [Theory]
    [InlineData("GET", "/admin/gameplay/styles")]
    [InlineData("GET", "/admin/gameplay/styles/wild")]
    [InlineData("POST", "/admin/gameplay/styles/wild/apply")]
    [InlineData("GET", "/admin/gameplay/styles/export?id=a-b")]
    [InlineData("POST", "/admin/gameplay/styles/refresh")]
    public async Task EveryRoute_NeedsAnAdmin_401WithoutOne_403ForAPlayer(string method, string path)
    {
        _source.Add(GameStyleTestFiles.Entry("wild"));
        await using var host = await StartAsync();
        var player = host.Services.GetRequiredService<AccountService>().Register("Vini", 9291, null, "203.0.113.1").Value!.Token;
        var body = new { expectedRevision = "x" };

        var (nobody, _, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: null));
        var (mcpKey, _, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: McpTestHost.AdminKey));
        var (plain, _, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: null, bearer: player));

        Assert.Equal(HttpStatusCode.Unauthorized, nobody);
        Assert.Equal(HttpStatusCode.Unauthorized, mcpKey);
        Assert.Equal(HttpStatusCode.Forbidden, plain);
        Assert.Equal(0, _source.Refreshes);
    }
}
