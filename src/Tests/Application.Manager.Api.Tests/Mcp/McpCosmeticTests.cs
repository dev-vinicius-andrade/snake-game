using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The cosmetic tools of the MCP server (docs/MCP.md, docs/COSMETICS.md): the catalogue as the admin page lists it, and the two-call save through the admin page's own rules.</summary>
public sealed class McpCosmeticTests
{
    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private static async Task<McpTestHost> WritableAsync(PersistenceTestHost database)
    {
        var catalog = new MemoryCosmeticCatalog();
        foreach (var item in Cosmetics.Defaults) catalog.Save(item);
        return await McpTestHost.StartAsync(database: database.Factory, cosmetics: catalog);
    }

    private static async Task<JsonElement> ConfirmAsync(McpClient client, Dictionary<string, object?> arguments)
    {
        var proposed = await client.CallToolAsync("save_cosmetic", arguments);
        Assert.True(proposed.IsError is not true, McpTestHost.TextOf(proposed));
        Assert.Equal("needs_confirmation", Json(proposed).GetProperty("status").GetString());
        var applied = await client.CallToolAsync("save_cosmetic", new Dictionary<string, object?>(arguments) { ["confirm"] = Json(proposed).GetProperty("confirmToken").GetString() });
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        return Json(applied);
    }

    private static async Task<string> RefusedAsync(McpClient client, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync("save_cosmetic", arguments);
        Assert.True(result.IsError, McpTestHost.TextOf(result));
        return McpTestHost.TextOf(result);
    }

    [Theory]
    [InlineData(McpTestHost.ReadKey)]
    [InlineData(McpTestHost.AdminKey)]
    public async Task TheCosmeticsTool_ListsTheCatalogueByKind_WithTheStyleAndWhoHearsIt(string key)
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(key);

        var music = Json(await client.CallToolAsync("cosmetics", Args(("kind", "music"))));
        var all = Json(await client.CallToolAsync("cosmetics", Args(("take", 100))));

        Assert.Equal(5, music.GetProperty("total").GetInt32());
        Assert.All(music.GetProperty("cosmetics").EnumerateArray(), item =>
        {
            Assert.Equal("music", item.GetProperty("kind").GetString());
            Assert.Equal("owner", item.GetProperty("heardBy").GetString());
            Assert.Equal("sold", item.GetProperty("unlock").GetString());
            Assert.Equal(0, item.GetProperty("colors").GetArrayLength());
        });
        Assert.Contains(music.GetProperty("cosmetics").EnumerateArray(), item => item.GetProperty("id").GetString() == "music-calm" && item.GetProperty("style").GetString() == "calm");
        Assert.Equal(Cosmetics.Defaults.Count, all.GetProperty("total").GetInt32());
        Assert.Equal(Cosmetics.Defaults.Count, all.GetProperty("cosmetics").GetArrayLength());
        Assert.Contains(all.GetProperty("kinds").EnumerateArray(), kind => kind.GetString() == "kill");
        Assert.Equal("achievement", all.GetProperty("cosmetics").EnumerateArray().Single(item => item.GetProperty("id").GetString() == "skin-slayer").GetProperty("unlock").GetString());
        Assert.Equal("everyone", all.GetProperty("cosmetics").EnumerateArray().First(item => item.GetProperty("kind").GetString() == "skin").GetProperty("heardBy").GetString());
    }

    [Fact]
    public async Task TheCosmeticsTool_PagesAndRefusesAnUnknownKind()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var page = Json(await client.CallToolAsync("cosmetics", Args(("skip", 2), ("take", 3))));
        var unknown = await client.CallToolAsync("cosmetics", Args(("kind", "hat")));

        Assert.Equal(3, page.GetProperty("cosmetics").GetArrayLength());
        Assert.Equal(Cosmetics.Defaults[2].Id, page.GetProperty("cosmetics")[0].GetProperty("id").GetString());
        Assert.True(unknown.IsError);
        Assert.Contains("music", McpTestHost.TextOf(unknown));
    }

    [Fact]
    public async Task ASoundIsMade_InTwoCalls_ByTheRulesOfTheAdminPage()
    {
        using var database = new PersistenceTestHost();
        await using var host = await WritableAsync(database);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var made = Args(("id", "kill-test"), ("kind", "kill"), ("price", 90), ("style", "boom"), ("nameEn", "Test boom"), ("namePt", "Estrondo de teste"));

        var proposed = Json(await client.CallToolAsync("save_cosmetic", made));
        Assert.Equal("needs_confirmation", proposed.GetProperty("status").GetString());
        Assert.DoesNotContain(host.Services.GetRequiredService<ICosmeticCatalog>().All(), item => item.Id == "kill-test");
        Assert.Contains("only the player who wears it", proposed.GetProperty("summary").EnumerateArray().Select(line => line.GetString()).First(line => line!.StartsWith("Only", StringComparison.Ordinal))!, StringComparison.OrdinalIgnoreCase);

        var applied = await ConfirmAsync(client, made);

        Assert.Equal("applied", applied.GetProperty("status").GetString());
        var saved = host.Services.GetRequiredService<ICosmeticCatalog>().All().Single(item => item.Id == "kill-test");
        Assert.Equal((CosmeticKinds.Kill, 90, "boom"), (saved.Kind, saved.Price, saved.Style));
        Assert.Empty(saved.Colors);
        Assert.Equal("Estrondo de teste", saved.Names!["pt"]);
        var listed = Json(await client.CallToolAsync("cosmetics", Args(("kind", "kill"))));
        Assert.Contains(listed.GetProperty("cosmetics").EnumerateArray(), item => item.GetProperty("id").GetString() == "kill-test");
    }

    [Fact]
    public async Task AChange_SaysEachFieldFromOldToNew_AndKeepsTheRest()
    {
        using var database = new PersistenceTestHost();
        await using var host = await WritableAsync(database);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var change = Args(("id", "eat-bubble"), ("price", 70), ("enabled", false));

        var proposed = Json(await client.CallToolAsync("save_cosmetic", change));
        var lines = proposed.GetProperty("summary").EnumerateArray().Select(line => line.GetString()).ToList();
        await ConfirmAsync(client, change);

        Assert.Contains("Cosmetic 'eat-bubble': price from 50 to 70.", lines);
        Assert.Contains(lines, line => line!.Contains("from on to off"));
        var item = host.Services.GetRequiredService<ICosmeticCatalog>().All().Single(entry => entry.Id == "eat-bubble");
        Assert.Equal((70, false, "bubble", CosmeticKinds.Eat), (item.Price, item.Enabled, item.Style, item.Kind));
    }

    [Fact]
    public async Task WhatTheAdminPageRefuses_IsRefusedHereInPlainWords_OnTheFirstCall()
    {
        using var database = new PersistenceTestHost();
        await using var host = await WritableAsync(database);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var coloured = await RefusedAsync(client, Args(("id", "eat-x"), ("kind", "eat"), ("price", 10), ("style", "coin"), ("colors", new[] { "#ffffff" })));
        var noStyle = await RefusedAsync(client, Args(("id", "eat-y"), ("kind", "eat"), ("price", 10)));
        var wrongStyle = await RefusedAsync(client, Args(("id", "eat-z"), ("kind", "eat"), ("price", 10), ("style", "boom")));
        var kindChange = await RefusedAsync(client, Args(("id", "eat-bubble"), ("kind", "skin"), ("colors", new[] { "#ff8800" }), ("style", "")));
        var incomplete = await RefusedAsync(client, Args(("id", "eat-new")));

        Assert.Contains("has none", coloured);
        Assert.Contains("needs one", noStyle);
        Assert.Contains("not one this kind has", wrongStyle);
        Assert.Contains("cannot change", kindChange);
        Assert.Contains("at least its kind and its price", incomplete);
        Assert.All(new[] { coloured, noStyle, wrongStyle, kindChange }, text => Assert.Contains("Nothing was changed", text));
    }

    [Fact]
    public async Task AReadKey_NeitherSeesNorCallsTheWrite()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var tools = await client.ListToolsAsync();

        Assert.Contains(tools, tool => tool.Name == "cosmetics");
        Assert.DoesNotContain(tools, tool => tool.Name == "save_cosmetic");
        var result = await client.CallToolAsync("save_cosmetic", Args(("id", "eat-bubble"), ("price", 1)));
        Assert.True(result.IsError);
    }

    [Fact]
    public async Task WithTheCodesOwnCatalogue_TheWriteSaysItCannotChangeAnything()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var text = await RefusedAsync(client, Args(("id", "eat-bubble"), ("price", 55)));

        Assert.Contains("cannot be changed", text);
    }

    [Fact]
    public async Task ATokenOfOneChange_DoesNotApplyAnother_AndAChangeInBetweenIsNotOverwritten()
    {
        using var database = new PersistenceTestHost();
        await using var host = await WritableAsync(database);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var change = Args(("id", "eat-bubble"), ("price", 70));
        var proposed = Json(await client.CallToolAsync("save_cosmetic", change));
        var catalog = host.Services.GetRequiredService<ICosmeticCatalog>();

        var other = await client.CallToolAsync("save_cosmetic", Args(("id", "eat-bubble"), ("price", 71), ("confirm", proposed.GetProperty("confirmToken").GetString())));
        Assert.True(other.IsError);
        Assert.Equal(50, catalog.All().Single(item => item.Id == "eat-bubble").Price);

        var again = Json(await client.CallToolAsync("save_cosmetic", change));
        catalog.Save(catalog.All().Single(item => item.Id == "eat-bubble") with { Price = 99 });
        var stale = await client.CallToolAsync("save_cosmetic", Args(("id", "eat-bubble"), ("price", 70), ("confirm", again.GetProperty("confirmToken").GetString())));

        Assert.True(stale.IsError);
        Assert.Contains("changed since", McpTestHost.TextOf(stale));
        Assert.Equal(99, catalog.All().Single(item => item.Id == "eat-bubble").Price);
    }

    [Theory]
    [InlineData(McpTestHost.ReadKey, 3, 3)]
    [InlineData(McpTestHost.AdminKey, 99, 14)]
    [InlineData(McpTestHost.ReadKey, 0, 1)]
    public async Task CosmeticDropSamples_AnswersWhatTheAdminPagesSamplesAnswer_AndMakesNothing(string key, int days, int expected)
    {
        await using var host = await McpTestHost.StartAsync();
        var catalog = host.Services.GetRequiredService<ICosmeticCatalog>();
        var before = catalog.All().Count;
        await using var client = await host.ClientAsync(key);

        var answer = Json(await client.CallToolAsync("cosmetic_drop_samples", Args(("days", days))));

        var request = new HttpRequestMessage(HttpMethod.Get, $"/admin/cosmetics/samples?days={days}");
        request.Headers.Add(Application.Manager.Api.Rooms.AdminAuth.HeaderName, McpTestHost.SiteAdminKey);
        var page = JsonDocument.Parse(await (await host.Http.SendAsync(request)).Content.ReadAsStringAsync()).RootElement;
        static IEnumerable<string> Flat(JsonElement body) => body.GetProperty("days").EnumerateArray().SelectMany(day =>
            day.GetProperty("cosmetics").EnumerateArray().Select(item =>
                $"{day.GetProperty("day").GetString()} {item.GetProperty("id").GetString()} {item.GetProperty("kind").GetString()} {item.GetProperty("price").GetInt32()} "
                + $"{string.Join(",", item.GetProperty("colors").EnumerateArray().Select(colour => colour.GetString()))} {item.GetProperty("unique").GetBoolean()}"));
        Assert.Equal(expected, answer.GetProperty("days").GetArrayLength());
        Assert.Equal("2026-12-01", answer.GetProperty("days")[0].GetProperty("day").GetString());
        Assert.NotEmpty(Flat(answer));
        Assert.Equal(Flat(page), Flat(answer));
        Assert.Equal(before, catalog.All().Count);
    }

    [Fact]
    public async Task AnAppliedChange_IsKeptInTheHistory_WithTheLabelAndNoSecret()
    {
        using var database = new PersistenceTestHost();
        var catalog = new EfCosmeticCatalog(database.Factory, TimeProvider.System);
        CosmeticCatalogSeed.Sync(database.Factory, Cosmetics.Defaults);
        await using var host = await McpTestHost.StartAsync(database: database.Factory, cosmetics: catalog);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await ConfirmAsync(client, Args(("id", "music-calm"), ("price", 450)));

        var entry = Assert.Single(host.Services.GetRequiredService<McpChangeLog>().Page(0, 10).Items);
        Assert.Equal(("save_cosmetic", "applied", "admin-1"), (entry.Tool, entry.Outcome, entry.KeyLabel));
        Assert.Contains("price from 500 to 450", entry.Summary);
        Assert.Equal(450, catalog.All().Single(item => item.Id == "music-calm").Price);
    }
}
