using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Mcp;
using Domain.Game.Settings;
using Library.Commons.Api.Contants;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The routes of presets, export, import and the change log of the game settings over HTTP with the admin auth, and the revision a game server waits on
/// (docs/GAME_SETTINGS.md, docs/research/CONFIG_ENGINE.md 2.2 and 2.4).
/// </summary>
public sealed class GameSettingsTransferEndpointTests
{
    private const string GameServerKey = "test-game-server-key-0123456789";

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
        return (response.StatusCode, text.StartsWith('{') ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    private static async Task<string> RevisionAsync(McpTestHost host)
        => (await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/settings"))).Body.GetProperty("revision").GetString()!;

    private static async Task<string> PatchAsync(McpTestHost host, string key, object value)
    {
        var (status, body) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = await RevisionAsync(host), changes = new object[] { new { key, value } } }));
        Assert.Equal(HttpStatusCode.OK, status);
        return body.GetProperty("revision").GetString()!;
    }

    [Fact]
    public async Task APreset_IsSaved_Listed_Read_Applied_AndDeleted_OverHttp()
    {
        await using var host = await McpTestHost.StartAsync();
        await PatchAsync(host, "snakeRules.shotCostMass", 4);

        var (saved, savedBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/presets", new { name = "Event night" }));
        var (again, againBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/presets", new { name = "event night" }));
        var (badName, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/presets", new { name = "a/b" }));
        await PatchAsync(host, "snakeRules.shotCostMass", 2);
        var (listed, list) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/presets"));
        var (read, preset) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/presets/Event%20night"));
        var (applied, appliedBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/presets/event%20NIGHT/apply", new { expectedRevision = await RevisionAsync(host) }));
        var (unknown, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/presets/nope/apply", new { expectedRevision = await RevisionAsync(host) }));
        var (deleted, _) = await SendAsync(host, Request(HttpMethod.Delete, "/admin/gameplay/presets/Event%20night"));
        var (gone, _) = await SendAsync(host, Request(HttpMethod.Delete, "/admin/gameplay/presets/Event%20night"));

        Assert.Equal(HttpStatusCode.OK, saved);
        Assert.Equal(("Event night", "owner"), (savedBody.GetProperty("preset").GetProperty("name").GetString(), savedBody.GetProperty("preset").GetProperty("createdBy").GetString()));
        Assert.Equal(HttpStatusCode.Conflict, again);
        Assert.Equal("presetExists", againBody.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, badName);
        Assert.Equal(HttpStatusCode.OK, listed);
        Assert.True(list.GetProperty("stored").GetBoolean());
        Assert.Equal(GameSettings.Schema.Count, list.GetProperty("presets").EnumerateArray().Single().GetProperty("settings").GetInt32());
        Assert.Equal(HttpStatusCode.OK, read);
        Assert.Equal(4, preset.GetProperty("values").GetProperty("snakeRules.shotCostMass").GetDouble());
        Assert.Equal(HttpStatusCode.OK, applied);
        Assert.Equal(4, appliedBody.GetProperty("values").GetProperty("snakeRules.shotCostMass").GetDouble());
        Assert.Empty(appliedBody.GetProperty("skipped").EnumerateArray());
        Assert.Equal(4, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(HttpStatusCode.NotFound, unknown);
        Assert.Equal(HttpStatusCode.NoContent, deleted);
        Assert.Equal(HttpStatusCode.NotFound, gone);
    }

    [Fact]
    public async Task ApplyingAPreset_OnAStaleRevision_Is409_AndChangesNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        await PatchAsync(host, "snakeRules.shotCostMass", 4);
        await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/presets", new { name = "four" }));
        var stale = await RevisionAsync(host);
        await PatchAsync(host, "snakeRules.shotCostMass", 2);

        var (status, body) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/presets/four/apply", new { expectedRevision = stale }));

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal(("revisionChanged", host.Store.Current.Revision), (body.GetProperty("error").GetString(), body.GetProperty("revision").GetString()));
        Assert.Equal(2, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public async Task ExportThenImport_OverHttp_GivesBackTheSameValues_ReportsUnknownKeys_And409OnAStaleRevision()
    {
        await using var host = await McpTestHost.StartAsync();
        await PatchAsync(host, "massDamage.bodyShare", 0.1);
        var (exported, export) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/export"));
        var stale = await RevisionAsync(host);
        await PatchAsync(host, "massDamage.bodyShare", 0.2);
        await PatchAsync(host, "snakeRules.shotCostMass", 9);
        var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(export.GetProperty("values").GetRawText())!;
        values["nope.nothing"] = JsonSerializer.SerializeToElement(1);
        var file = new { format = export.GetProperty("format").GetString(), version = export.GetProperty("version").GetInt32(), values };

        var (staleStatus, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/import", new { expectedRevision = stale, file.format, file.version, file.values }));
        var (status, body) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/import",
            new { expectedRevision = await RevisionAsync(host), file.format, file.version, file.values }));

        Assert.Equal(HttpStatusCode.OK, exported);
        Assert.Equal(("snake-game-settings", 1), (export.GetProperty("format").GetString(), export.GetProperty("version").GetInt32()));
        Assert.Equal(HttpStatusCode.Conflict, staleStatus);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("nope.nothing", body.GetProperty("skipped").EnumerateArray().Single().GetProperty("key").GetString());
        var (_, after) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/export"));
        Assert.Equal(export.GetProperty("values").GetRawText(), after.GetProperty("values").GetRawText());
        Assert.Equal(0.1, host.Store.Current.Config.MassDamage.BodyShare);
        Assert.Equal(1, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public async Task Changes_ListsEachKeyWithOldAndNew_FromEveryChannel_NeverAnAccount()
    {
        using var database = new Persistence.PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        await PatchAsync(host, "snakeRules.turnRateDegreesPerSecond", 300);
        await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/presets", new { name = "turn" }));
        await PatchAsync(host, "snakeRules.turnRateDegreesPerSecond", 330);
        await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/presets/turn/apply", new { expectedRevision = await RevisionAsync(host) }));

        var (status, body) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/changes?take=10"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(body.GetProperty("stored").GetBoolean());
        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([GameSettingsTransfer.ApplyPresetTool, GameSettingsService.ChangeTool, GameSettingsService.ChangeTool], items.Select(item => item.GetProperty("tool").GetString()));
        var newest = items[0];
        Assert.Equal(("admin", "owner", "applied"), (newest.GetProperty("channel").GetString(), newest.GetProperty("who").GetString(), newest.GetProperty("outcome").GetString()));
        var change = newest.GetProperty("changes").EnumerateArray().Single();
        Assert.Equal(("snakeRules.turnRateDegreesPerSecond", "330", "300"), (change.GetProperty("key").GetString(), change.GetProperty("old").GetString(), change.GetProperty("new").GetString()));
    }

    [Theory]
    [InlineData("GET", "/admin/gameplay/presets")]
    [InlineData("GET", "/admin/gameplay/presets/a")]
    [InlineData("POST", "/admin/gameplay/presets")]
    [InlineData("DELETE", "/admin/gameplay/presets/a")]
    [InlineData("POST", "/admin/gameplay/presets/a/apply")]
    [InlineData("GET", "/admin/gameplay/export")]
    [InlineData("POST", "/admin/gameplay/import")]
    [InlineData("GET", "/admin/gameplay/changes")]
    public async Task EveryRoute_NeedsAnAdmin_401WithoutOne_403ForAPlayer(string method, string path)
    {
        await using var host = await McpTestHost.StartAsync();
        var player = host.Services.GetRequiredService<AccountService>().Register("Vini", 9291, null, "203.0.113.1").Value!.Token;
        var body = new { name = "a", expectedRevision = "x" };

        var (nobody, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: null));
        var (mcpKey, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: McpTestHost.AdminKey));
        var (plain, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: null, bearer: player));

        Assert.Equal(HttpStatusCode.Unauthorized, nobody);
        Assert.Equal(HttpStatusCode.Unauthorized, mcpKey);
        Assert.Equal(HttpStatusCode.Forbidden, plain);
    }

    // The revision a game server waits on

    private static async Task<McpTestHost> HostWithGameServerKeyAsync()
    {
        var settings = McpTestHost.Keys();
        settings["AuthConfiguration:ApiKeys:0"] = GameServerKey;
        return await McpTestHost.StartAsync(settings);
    }

    private static HttpRequestMessage Wait(string? after, int wait, string? key = GameServerKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/gameplay/revision?wait={wait}" + (after is null ? "" : "&after=" + Uri.EscapeDataString(after)));
        if (key is not null) request.Headers.Add(AuthConstants.ApiKeyHeaderName, key);
        return request;
    }

    [Fact]
    public async Task TheRevision_IsAnsweredAtOnce_WhenTheGameServerHasAnother_AndAfterTheWait_WhenNothingChanged()
    {
        await using var host = await HostWithGameServerKeyAsync();
        var revision = host.Store.Current.Revision;

        var (other, otherBody) = await SendAsync(host, Wait("old-one", 20));
        var clock = Stopwatch.StartNew();
        var (same, sameBody) = await SendAsync(host, Wait(revision, 0));
        var (noKey, _) = await SendAsync(host, Wait(revision, 0, key: null));

        Assert.Equal(HttpStatusCode.OK, other);
        Assert.Equal(revision, otherBody.GetProperty("revision").GetString());
        Assert.Equal(HttpStatusCode.OK, same);
        Assert.Equal(revision, sameBody.GetProperty("revision").GetString());
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5));
        Assert.Equal(HttpStatusCode.Unauthorized, noKey);
    }

    [Fact]
    public async Task AHeldRequest_IsAnsweredWithTheNewRevision_WellUnderASecondAfterAChange()
    {
        await using var host = await HostWithGameServerKeyAsync();
        var revision = host.Store.Current.Revision;
        var held = SendAsync(host, Wait(revision, 20));
        await Task.Delay(300);
        Assert.False(held.IsCompleted);

        var clock = Stopwatch.StartNew();
        var changed = host.Services.GetRequiredService<IGameSettingsService>().Change([new SettingChange("snakeRules.shotCostMass", 3L)], revision,
            new GameSettingsActor(GameSettingsChannels.Admin, "admin"), isOwner: false);
        var (status, body) = await held;

        Assert.True(clock.Elapsed < TimeSpan.FromMilliseconds(900), $"took {clock.Elapsed.TotalMilliseconds} ms");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(changed.Revision, body.GetProperty("revision").GetString());
        Assert.NotEqual(revision, changed.Revision);
    }
}
