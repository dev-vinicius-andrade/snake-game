using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Persistence;
using Application.Manager.Api.Tests.Styles;
using Domain.Game.Settings;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// The game style tools of the MCP server (docs/GAME_STYLES.md, docs/MCP.md): game_styles, game_style and export_game_style for any key, apply_game_style in
/// two calls and refresh_game_styles in one for the admin level; owner-only settings for a key that speaks for the owner alone.
/// </summary>
public sealed class McpGameStyleTests
{
    private const string Cost = "snakeRules.shotCostMass";
    private const string Bots = "bots.targetSnakes";

    private readonly MemoryGameStylesSource _source = new();

    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(ModelContextProtocol.Protocol.CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private Task<McpTestHost> StartAsync(PersistenceTestHost? database = null)
        => McpTestHost.StartAsync(database: database?.Factory, configure: services => services.AddSingleton<IGameStylesSource>(_source));

    private static object Setting(McpTestHost host, string key) => GameSettings.Read(host.Store.Current.Config)[key];

    [Fact]
    public async Task AReadKey_ListsReadsAndExportsStyles_ButCannotApplyNorRefresh()
    {
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { [Cost] = 3 }, [RuleMechanicSamples.GiantSlayer()]));
        await using var host = await StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var tools = (await client.ListToolsAsync()).Select(tool => tool.Name).ToList();
        var list = Json(await client.CallToolAsync("game_styles"));
        var style = Json(await client.CallToolAsync("game_style", Args(("id", "wild"))));
        var unknown = await client.CallToolAsync("game_style", Args(("id", "nope")));
        var export = Json(await client.CallToolAsync("export_game_style", Args(("id", "my-style"), ("nameEn", "Mine"))));
        var apply = await client.CallToolAsync("apply_game_style", Args(("id", "wild")));
        var refresh = await client.CallToolAsync("refresh_game_styles");

        Assert.Contains("game_styles", tools);
        Assert.DoesNotContain("apply_game_style", tools);
        Assert.DoesNotContain("refresh_game_styles", tools);
        Assert.Equal("wild", list.GetProperty("styles")[0].GetProperty("id").GetString());
        Assert.Equal(1, style.GetProperty("diff").GetProperty("settingsChanged").GetInt32());
        Assert.Equal("giant-slayer", style.GetProperty("diff").GetProperty("rulesAdded")[0].GetString());
        Assert.True(unknown.IsError);
        Assert.Equal("game-styles/my-style.json", export.GetProperty("fileName").GetString());
        var exported = GameStyleFiles.Read("my-style.json", export.GetProperty("text").GetString()!);
        Assert.True(exported.Valid);
        Assert.False(exported.Style!.Settings.ContainsKey(Bots));
        Assert.True(apply.IsError);
        Assert.True(refresh.IsError);
        Assert.Equal(0, _source.Refreshes);
        Assert.Equal(1L, Setting(host, Cost));
    }

    [Fact]
    public async Task ApplyGameStyle_TakesTwoCalls_SaysWhatChanges_AndLeavesTheOwnerOnlySettings_ToAnAdminKey()
    {
        using var database = new PersistenceTestHost();
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { [Cost] = 3, [Bots] = 2 }, [RuleMechanicSamples.GiantSlayer()]));
        await using var host = await StartAsync(database);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var plan = Json(await client.CallToolAsync("apply_game_style", Args(("id", "wild"))));
        Assert.Equal(1L, Setting(host, Cost));
        var applied = Json(await client.CallToolAsync("apply_game_style", Args(("id", "wild"), ("confirm", plan.GetProperty("confirmToken").GetString()))));

        Assert.Equal("needs_confirmation", plan.GetProperty("status").GetString());
        var summary = plan.GetProperty("summary").EnumerateArray().Select(line => line.GetString()).ToList();
        Assert.Equal([GameStyles.DefaultsNote, GameStyles.OwnerOnlyNote], summary.Take(2));
        Assert.Contains($"{Cost}: from 1 to 3.", summary);
        Assert.Contains("Rule mechanic 'giant-slayer' added.", summary);
        Assert.DoesNotContain(summary, line => line!.Contains("bots.", StringComparison.Ordinal));
        Assert.Equal("applied", applied.GetProperty("status").GetString());
        Assert.Equal(3L, Setting(host, Cost));
        Assert.Equal(GameSettings.Defaults[Bots], Setting(host, Bots));
        Assert.Equal("giant-slayer", host.Store.Current.Config.RuleMechanics.Single().Id);
        var logged = host.Services.GetRequiredService<McpChangeLog>().Page(0, 5).Items.First();
        Assert.Equal((GameStyles.ApplyTool, "admin-1"), (logged.Tool, logged.KeyLabel));
    }

    [Fact]
    public async Task TheConfirm_AppliesThePlanTheSummaryShowed_EvenWhenTheFileChangedInBetween_AndIsRefusedWhenTheConfigMovedOn()
    {
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { [Cost] = 3 }));
        await using var host = await StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var plan = Json(await client.CallToolAsync("apply_game_style", Args(("id", "wild"))));
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { [Cost] = 7 }));
        await client.CallToolAsync("apply_game_style", Args(("id", "wild"), ("confirm", plan.GetProperty("confirmToken").GetString())));
        Assert.Equal(3L, Setting(host, Cost));

        var second = Json(await client.CallToolAsync("apply_game_style", Args(("id", "wild"))));
        host.Store.Update(host.Store.Current.Config);
        var refused = await client.CallToolAsync("apply_game_style", Args(("id", "wild"), ("confirm", second.GetProperty("confirmToken").GetString())));

        Assert.True(refused.IsError);
        Assert.Contains("changed since", McpTestHost.TextOf(refused));
        Assert.Equal(3L, Setting(host, Cost));
    }

    [Fact]
    public async Task AnInvalidOrUnknownStyle_IsRefusedAtTheFirstCall_WithItsErrors()
    {
        _source.Add(GameStyleFiles.Read("bad.json", GameStyleTestFiles.Style("bad", new Dictionary<string, object> { [Cost] = -1 })));
        await using var host = await StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var bad = await client.CallToolAsync("apply_game_style", Args(("id", "bad")));
        var unknown = await client.CallToolAsync("apply_game_style", Args(("id", "nope")));

        Assert.True(bad.IsError);
        Assert.Contains(Cost, McpTestHost.TextOf(bad));
        Assert.True(unknown.IsError);
        Assert.Contains("no style 'nope'", McpTestHost.TextOf(unknown));
    }

    [Fact]
    public async Task RefreshGameStyles_IsOneCall_ForTheAdminLevel()
    {
        _source.Add(GameStyleTestFiles.Entry("wild"));
        await using var host = await StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var refreshed = Json(await client.CallToolAsync("refresh_game_styles"));

        Assert.Equal(1, _source.Refreshes);
        Assert.Equal("wild", refreshed.GetProperty("styles")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task AKeyThatSpeaksForTheOwner_SeesAndAppliesTheOwnerOnlySettings()
    {
        using var database = new PersistenceTestHost();
        _source.Add(GameStyleTestFiles.Entry("bots", new Dictionary<string, object> { [Bots] = 2 }));
        await using var host = await StartAsync(database);
        var request = new HttpRequestMessage(HttpMethod.Post, "/admin/mcp/keys") { Content = JsonContent.Create(new { label = "owner key", level = "admin", expiry = "never" }) };
        request.Headers.Add(AdminAuth.HeaderName, McpTestHost.SiteAdminKey);
        var made = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var key = JsonDocument.Parse(await made.Content.ReadAsStringAsync()).RootElement.GetProperty("key").GetString()!;
        await using var owner = await host.ClientAsync(key);
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);

        var ownersView = Json(await owner.CallToolAsync("game_style", Args(("id", "bots"))));
        var adminsView = McpTestHost.TextOf(await admin.CallToolAsync("game_style", Args(("id", "bots"))));
        var plan = Json(await owner.CallToolAsync("apply_game_style", Args(("id", "bots"))));
        await owner.CallToolAsync("apply_game_style", Args(("id", "bots"), ("confirm", plan.GetProperty("confirmToken").GetString())));

        Assert.Equal(2, ownersView.GetProperty("settings").GetProperty(Bots).GetInt32());
        Assert.DoesNotContain("bots.", adminsView, StringComparison.Ordinal);
        Assert.Equal([GameStyles.DefaultsNote], plan.GetProperty("summary").EnumerateArray().Take(1).Select(line => line.GetString()));
        Assert.Equal(2L, Setting(host, Bots));
    }
}
