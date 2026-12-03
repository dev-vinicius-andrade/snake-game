using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Mcp.Generated;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Settings;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// Keys that speak for the owner (docs/research/CONFIG_ENGINE.md, decision 1; docs/MCP.md, "Keys of the owner"): a key with write rights that the owner made on the
/// admin page acts as the owner for the owner-only game settings and their tools. A read key, a key an admin who is not the owner made, a key of the deploy settings
/// and every key stored before the mark existed never do, and nothing any of them lists tells that owner-only settings exist.
/// </summary>
public sealed class McpOwnerKeyTests
{
    private const string KeysPath = "/admin/mcp/keys";

    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(ModelContextProtocol.Protocol.CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private static IReadOnlyList<SettingDescriptor> OwnerOnlySettings => GameSettings.Schema.Where(setting => setting.OwnerOnly).ToList();

    /// <summary>A category every setting of which is owner only (Bots), whose generated tools only the owner's keys see.</summary>
    private static string OwnerOnlyCategory => GameSettings.Schema.GroupBy(setting => setting.Category).First(group => group.All(setting => setting.OwnerOnly)).Key;

    private static string Snake(string category) => McpGeneratedToolsTests.Snake(category);

    /// <summary>Makes a key on the admin page as the owner (the site admin key) or as a signed-in account; answers the key, given once.</summary>
    private static async Task<string> MakeAsync(McpTestHost host, string label, string level, string? adminKey = McpTestHost.SiteAdminKey, string? bearer = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, KeysPath) { Content = JsonContent.Create(new { label, level, expiry = "never" }) };
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("key").GetString()!;
    }

    private static async Task<JsonElement> KeyListAsync(McpTestHost host)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, KeysPath);
        request.Headers.Add(AdminAuth.HeaderName, McpTestHost.SiteAdminKey);
        var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    private static string SignedIn(McpTestHost host, string role)
    {
        var accounts = host.Services.GetRequiredService<AccountService>();
        var made = accounts.Register("Vini", 9291, null, "203.0.113.1").Value!;
        Assert.True(host.Services.GetRequiredService<IRoleStore>().Grant(made.Account.Id, role));
        return made.Token;
    }

    // Which keys speak for the owner

    [Fact]
    public async Task AWriteKeyTheOwnerMakes_SpeaksForTheOwner_AReadKeyNever_AndTheListMarksIt()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);

        var write = await MakeAsync(host, "Owner laptop", "admin");
        var read = await MakeAsync(host, "Owner reader", "read");

        var keys = host.Services.GetRequiredService<McpKeys>();
        Assert.True(McpToolGate.IsOwner(keys.Match(write)));
        Assert.True(keys.Match(write)!.IsOwner);
        Assert.False(keys.Match(read)!.IsOwner);
        Assert.False(McpToolGate.IsOwner(keys.Match(read)));
        Assert.False(keys.Match(McpTestHost.AdminKey)!.IsOwner);
        Assert.False(keys.Match(McpTestHost.ReadKey)!.IsOwner);
        var listed = (await KeyListAsync(host)).GetProperty("keys").EnumerateArray().ToDictionary(key => key.GetProperty("label").GetString()!);
        Assert.True(listed["Owner laptop"].GetProperty("speaksForOwner").GetBoolean());
        Assert.False(listed["Owner reader"].GetProperty("speaksForOwner").GetBoolean());
        Assert.False(listed["admin-1"].GetProperty("speaksForOwner").GetBoolean());
        using var context = database.Factory.CreateDbContext();
        Assert.Equal([("Owner laptop", true), ("Owner reader", false)],
            context.McpKeys.AsEnumerable().OrderBy(row => row.Label, StringComparer.Ordinal).Select(row => (row.Label, row.SpeaksForOwner)));
    }

    [Fact]
    public async Task ASignedInOwner_MakesAWriteKeyThatSpeaksForTheOwner()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var token = SignedIn(host, Roles.Owner);

        var write = await MakeAsync(host, "Owner phone", "admin", adminKey: null, bearer: token);

        Assert.True(McpToolGate.IsOwner(host.Services.GetRequiredService<McpKeys>().Match(write)));
    }

    [Fact]
    public async Task AKeyMadeByAnAdminWhoIsNotTheOwner_NeverSpeaksForTheOwner()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);

        var made = host.Services.GetRequiredService<McpKeyAdmin>().Create("Admin laptop", "admin", "never", byOwner: false);

        Assert.Equal(McpKeyOutcome.Done, made.Outcome);
        Assert.False(made.Listing!.SpeaksForOwner);
        Assert.Equal("admin", made.Listing.CreatedBy);
        Assert.False(host.Services.GetRequiredService<McpKeys>().Match(made.Key)!.IsOwner);
        // and through the page an admin who is not the owner makes no key at all
        var request = new HttpRequestMessage(HttpMethod.Post, KeysPath) { Content = JsonContent.Create(new { label = "Mine", level = "admin", expiry = "never" }) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SignedIn(host, Roles.Admin));
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task AStoredKeyWithoutTheMark_AsEveryKeyMadeBeforeIt_IsNotTheOwners_NorAReadKeyWithIt()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        // Test values only: made up for this test, never a real key.
        const string before = "snk_admin_madeBeforeTheMarkExisted0123456789abcdefgh";
        const string forgedRead = "snk_read_aReadKeyWithTheMarkSetByHand0123456789abcdefg";
        using (var context = database.Factory.CreateDbContext())
        {
            context.McpKeys.Add(Row("Before", "admin", before, speaksForOwner: false));
            context.McpKeys.Add(Row("Forged", "read", forgedRead, speaksForOwner: true));
            context.SaveChanges();
        }
        var keys = host.Services.GetRequiredService<McpKeys>();
        keys.Invalidate();

        Assert.Equal(McpLevel.Admin, keys.Match(before)?.Level);
        Assert.False(keys.Match(before)!.IsOwner);
        Assert.False(McpToolGate.IsOwner(keys.Match(forgedRead)));
    }

    private static McpKeyRow Row(string label, string level, string key, bool speaksForOwner) => new()
    {
        Id = Guid.NewGuid(), Label = label, Level = level, Hash = McpKeyFormat.HashOf(key), Prefix = key[..16], CreatedAt = DateTimeOffset.UnixEpoch, CreatedBy = "owner",
        SpeaksForOwner = speaksForOwner,
    };

    // What the owner's key sees, and nobody else

    [Fact]
    public async Task TheOwnersKey_ListsTheOwnerOnlyToolsAndSettings_AndNoOtherKeySeesAnyOfThem()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var ownerKey = await MakeAsync(host, "Owner laptop", "admin");
        var ownersReadKey = await MakeAsync(host, "Owner reader", "read");
        await using var owner = await host.ClientAsync(ownerKey);
        var category = Snake(OwnerOnlyCategory);

        var ownerTools = (await owner.ListToolsAsync()).Select(tool => tool.Name).ToHashSet();
        var ownerSchema = McpTestHost.TextOf(await owner.CallToolAsync("game_settings_schema", Args()));
        var ownerValues = McpTestHost.TextOf(await owner.CallToolAsync("game_settings", Args()));
        var ownerExport = McpTestHost.TextOf(await owner.CallToolAsync("export_game_settings", Args()));
        var ownerRules = await owner.CallToolAsync("rules_" + category, Args());

        Assert.Contains("rules_" + category, ownerTools);
        Assert.Contains("change_rules_" + category, ownerTools);
        Assert.True(ownerRules.IsError is not true, McpTestHost.TextOf(ownerRules));
        Assert.NotEmpty(OwnerOnlySettings);
        Assert.All(OwnerOnlySettings, setting =>
        {
            Assert.Contains(setting.Key, ownerSchema);
            Assert.Contains(setting.Key, ownerValues);
            Assert.Contains(setting.Key, ownerExport);
        });

        foreach (var other in new[] { McpTestHost.AdminKey, McpTestHost.ReadKey, ownersReadKey })
        {
            await using var client = await host.ClientAsync(other);
            var tools = await client.ListToolsAsync();
            var everything = string.Join("\n", tools.Select(tool => tool.Name + " " + tool.Description + " " + tool.ProtocolTool.InputSchema.GetRawText()))
                             + McpTestHost.TextOf(await client.CallToolAsync("game_settings_schema", Args()))
                             + McpTestHost.TextOf(await client.CallToolAsync("game_settings", Args()))
                             + McpTestHost.TextOf(await client.CallToolAsync("export_game_settings", Args()));
            Assert.DoesNotContain(tools, tool => tool.Name.EndsWith("_" + category, StringComparison.Ordinal));
            Assert.All(OwnerOnlySettings, setting => Assert.DoesNotContain(setting.Key, everything));
            var categories = Json(await client.CallToolAsync("game_settings_schema", Args())).GetProperty("categories").EnumerateArray().Select(name => name.GetString());
            Assert.DoesNotContain(OwnerOnlyCategory, categories);
            await Assert.ThrowsAsync<ModelContextProtocol.McpProtocolException>(() => client.CallToolAsync("rules_" + category, Args()).AsTask());
        }
    }

    [Fact]
    public async Task AnOwnerOnlySetting_ChangesThroughTheOwnersKey_LabelledByTheKey_AndIsAnUnknownSettingForAnyOtherKey()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var ownerKey = await MakeAsync(host, "Owner laptop", "admin");
        var setting = OwnerOnlySettings.First(one => one.Type == SettingTypes.Integer);
        var value = Convert.ToInt64(setting.Default) + 1;
        var arguments = Args(("changes", new object[] { new Dictionary<string, object?> { ["key"] = setting.Key, ["value"] = value } }));
        await using var owner = await host.ClientAsync(ownerKey);
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);

        var refused = await admin.CallToolAsync("change_game_settings", arguments);
        var madeUp = await admin.CallToolAsync("change_game_settings", Args(("changes", new object[] { new Dictionary<string, object?> { ["key"] = "botCareer.noSuchThing", ["value"] = value } })));
        var plan = Json(await owner.CallToolAsync("change_game_settings", arguments));
        var applied = await owner.CallToolAsync("change_game_settings", new Dictionary<string, object?>(arguments) { ["confirm"] = plan.GetProperty("confirmToken").GetString() });

        Assert.True(refused.IsError);
        Assert.Contains(GameSettingsService.UnknownSetting, McpTestHost.TextOf(refused));
        Assert.Equal(McpTestHost.TextOf(madeUp).Replace("botCareer.noSuchThing", "X"), McpTestHost.TextOf(refused).Replace(setting.Key, "X"));
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        Assert.Equal(value, Convert.ToInt64(GameSettings.Read(host.Store.Current.Config)[setting.Key]));
        var entry = host.Services.GetRequiredService<McpChangeLog>().Page(0, 10, withAdminPage: false).Items.Single(item => item.Outcome == "applied");
        Assert.Equal(("mcp", "Owner laptop", "change_game_settings"), (entry.KeyLevel, entry.KeyLabel, entry.Tool));

        // The change is in the owner's history, and in nobody else's
        Assert.Contains(setting.Key, McpTestHost.TextOf(await owner.CallToolAsync("game_setting_changes", Args())));
        Assert.Contains(setting.Key, McpTestHost.TextOf(await owner.CallToolAsync("mcp_changes", Args())));
        Assert.DoesNotContain(setting.Key, McpTestHost.TextOf(await admin.CallToolAsync("game_setting_changes", Args())));
        Assert.DoesNotContain(setting.Key, McpTestHost.TextOf(await admin.CallToolAsync("mcp_changes", Args())));
    }

    [Fact]
    public async Task TheOwnersKey_ChangesAnOwnerOnlySetting_ThroughItsGeneratedTool_AndOthersCannotCallIt()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var ownerKey = await MakeAsync(host, "Owner laptop", "admin");
        var setting = OwnerOnlySettings.First(one => one.Type == SettingTypes.Integer && one.Category == OwnerOnlyCategory);
        var argument = GameSettingsToolSource.ArgumentsOf(GameSettings.Schema.Where(one => one.Category == OwnerOnlyCategory))[setting.Key];
        var value = Convert.ToInt64(setting.Default) + 1;
        var tool = "change_rules_" + Snake(OwnerOnlyCategory);
        await using var owner = await host.ClientAsync(ownerKey);
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);

        await Assert.ThrowsAsync<ModelContextProtocol.McpProtocolException>(() => admin.CallToolAsync(tool, Args((argument, value))).AsTask());
        var plan = Json(await owner.CallToolAsync(tool, Args((argument, value))));
        var applied = await owner.CallToolAsync(tool, Args((argument, value), ("confirm", plan.GetProperty("confirmToken").GetString())));

        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        Assert.Equal(value, Convert.ToInt64(GameSettings.Read(host.Store.Current.Config)[setting.Key]));
    }
}
