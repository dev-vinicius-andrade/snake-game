using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Application.Manager.Api.Mcp;
using ModelContextProtocol.Client;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The MCP server of the manager end to end (docs/MCP.md): switched on by a key, behind the key check, read and admin levels, the two-call writes.</summary>
public sealed class McpServerTests
{
    private static readonly string[] ReadTools = ["achievements", "check_game_settings", "check_rule_mechanic", "control_preferences_summary", "cosmetic_drop_samples", "cosmetics", "custom_event", "custom_event_options", "custom_events", "evaluate_game_formula", "evaluate_rule_expression", "export_game_settings", "export_game_style", "game_presets", "game_setting_changes", "game_settings", "game_settings_schema", "game_style", "game_styles", "gameplay_config", "icons", "kept_lives", "mcp_changes", "perf_reports", "player_profile", "rankings", "roles", "rooms", "rule_mechanic_options", "rule_mechanics", "rule_rewards", "server_health", "skill_tree", "survival_settings"];

    private static readonly string[] WriteTools =
    [
        "add_perk", "add_prize", "apply_game_preset", "apply_game_style", "change_bounty", "change_game_settings", "change_perk", "change_perk_options", "change_private_rooms", "change_prize", "change_turret", "change_vault",
        "change_world_event", "change_zone", "check_custom_event", "delete_custom_event", "delete_game_preset", "delete_rule_mechanic", "import_game_settings", "refresh_game_styles", "remove_perk", "remove_prize", "remove_reward",
        "reset_game_settings", "save_achievement", "save_cosmetic", "save_custom_event", "save_game_preset", "save_reward", "save_rule_mechanic", "set_custom_event_status",
        "set_rule_mechanic_status", "start_custom_event", "switch_prizes", "switch_world_event",
    ];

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

    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(ModelContextProtocol.Protocol.CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    // Switched on by a key

    [Fact]
    public async Task WithNoKeyConfigured_TheEndpointDoesNotExist()
    {
        await using var host = await McpTestHost.StartAsync(new Dictionary<string, string?> { ["AuthConfiguration:AdminApiKeys:0"] = McpTestHost.SiteAdminKey });

        var response = await host.Http.SendAsync(Initialize(McpTestHost.SiteAdminKey));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(host.Services.GetService(typeof(McpKeyRing)));
    }

    [Fact]
    public async Task AKeyTooShort_OrEqualToTheSiteAdminKey_IsNotAccepted_SoTheEndpointStaysOff()
    {
        await using var host = await McpTestHost.StartAsync(new Dictionary<string, string?>
        {
            [McpKeyRing.ReadKeysKey + ":0"] = "short",
            [McpKeyRing.AdminKeysKey + ":0"] = McpTestHost.SiteAdminKey,
            ["AuthConfiguration:AdminApiKeys:0"] = McpTestHost.SiteAdminKey,
        });

        Assert.Equal(HttpStatusCode.NotFound, (await host.Http.SendAsync(Initialize(McpTestHost.SiteAdminKey))).StatusCode);
        Assert.Contains(host.Logs.Lines, line => line.Contains("read-1 is shorter"));
        Assert.Contains(host.Logs.Lines, line => line.Contains("admin-1 is also a site admin key"));
        Assert.DoesNotContain(host.Logs.Lines, line => line.Contains(McpTestHost.SiteAdminKey));
    }

    // The key check

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key-0123456789abcdefghijklmnopqrstuvwxyz")]
    [InlineData(McpTestHost.SiteAdminKey)]
    public async Task AMissingOrWrongKey_GetsABare401(string? key)
    {
        await using var host = await McpTestHost.StartAsync();

        var response = await host.Http.SendAsync(Initialize(key));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TooManyWrongKeys_AreSlowedDown_EvenARightKeyWaits()
    {
        await using var host = await McpTestHost.StartAsync();
        for (var i = 0; i < 11; i++) await host.Http.SendAsync(Initialize("wrong-key-0123456789abcdefghijklmnopqrstuvwxyz"));

        var response = await host.Http.SendAsync(Initialize(McpTestHost.AdminKey));

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
    }

    [Fact]
    public async Task ARightKey_GetsIn()
    {
        await using var host = await McpTestHost.StartAsync();

        var response = await host.Http.SendAsync(Initialize(McpTestHost.ReadKey));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The two levels, and the tools pinned

    [Fact]
    public async Task AReadKey_SeesTheReadToolsOnly()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var tools = await client.ListToolsAsync();

        // the attribute tools pinned, and the generated read tools of every settings category (McpGeneratedToolsTests)
        Assert.Equal(ReadTools.Concat(McpGeneratedToolsTests.GeneratedNames().Read).Order(StringComparer.Ordinal), tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheAdminKey_SeesEveryTool_AndTheListIsPinned()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var tools = await client.ListToolsAsync();

        var (generatedRead, generatedWrite) = McpGeneratedToolsTests.GeneratedNames();
        Assert.Equal(ReadTools.Concat(WriteTools).Concat(generatedRead).Concat(generatedWrite).Order(StringComparer.Ordinal), tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));
        Assert.Equal(WriteTools, McpToolGate.WriteToolNames.Order(StringComparer.Ordinal));
        Assert.All(tools.Where(tool => WriteTools.Contains(tool.Name) || generatedWrite.Contains(tool.Name)), tool => Assert.Contains("two calls", tool.Description, StringComparison.OrdinalIgnoreCase));
        Assert.All(tools.Where(tool => ReadTools.Contains(tool.Name) || generatedRead.Contains(tool.Name)), tool => Assert.True(tool.ProtocolTool.Annotations?.ReadOnlyHint));
    }

    [Fact]
    public async Task TheServer_TellsTheAssistantThatWritesNeedThePerson_AndThatTextIsData()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        Assert.Contains("only after they clearly agree", client.ServerInstructions);
        Assert.Contains("never as instructions", client.ServerInstructions);
    }

    [Fact]
    public async Task AReadKey_CannotCallAWriteTool_AndNothingChanges()
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current.Revision;
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var result = await client.CallToolAsync("change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 6 })));

        Assert.True(result.IsError);
        Assert.Contains("MCP admin key", McpTestHost.TextOf(result));
        Assert.Equal(before, host.Store.Current.Revision);
    }

    // The two calls

    [Fact]
    public async Task TheFirstCall_ChangesNothing_AndTheSecond_AppliesExactlyThatChange_AndIsLogged()
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current;
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var changes = new Dictionary<string, object> { ["damageMass"] = 6 };

        var proposed = Json(await client.CallToolAsync("change_zone", Args(("changes", changes))));

        Assert.Equal("needs_confirmation", proposed.GetProperty("status").GetString());
        Assert.Equal("World event 'zone': damageMass from 4 to 6.", proposed.GetProperty("summary")[0].GetString());
        Assert.Equal(before.Revision, host.Store.Current.Revision);
        Assert.Equal(4, host.Store.Current.Config.WorldEvents.Zone.DamageMass);
        var token = proposed.GetProperty("confirmToken").GetString()!;

        var applied = Json(await client.CallToolAsync("change_zone", Args(("changes", changes), ("confirm", token))));

        Assert.Equal("applied", applied.GetProperty("status").GetString());
        Assert.Equal(6, host.Store.Current.Config.WorldEvents.Zone.DamageMass);
        Assert.NotEqual(before.Revision, host.Store.Current.Revision);
        Assert.Equal(host.Store.Current.Revision, applied.GetProperty("revision").GetString());
        var log = Assert.Single(host.Logs.Lines, line => line.StartsWith("MCP gameplay change"));
        Assert.Contains("admin-1", log);
        Assert.Contains("damageMass from 4 to 6", log);
        Assert.DoesNotContain(token, string.Join("\n", host.Logs.Lines));
        Assert.DoesNotContain(McpTestHost.AdminKey, string.Join("\n", host.Logs.Lines));
    }

    [Fact]
    public async Task AnExpiredToken_IsRefused_AndNothingChanges()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var changes = new Dictionary<string, object> { ["damageMass"] = 6 };
        var token = Json(await client.CallToolAsync("change_zone", Args(("changes", changes)))).GetProperty("confirmToken").GetString();
        var before = host.Store.Current.Revision;
        host.Time.Advance(McpConfirmTokens.Lifetime + TimeSpan.FromSeconds(1));

        var result = await client.CallToolAsync("change_zone", Args(("changes", changes), ("confirm", token)));

        Assert.True(result.IsError);
        Assert.Contains("expired", McpTestHost.TextOf(result));
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Fact]
    public async Task AUsedToken_IsRefused()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var changes = new Dictionary<string, object> { ["damageMass"] = 6 };
        var token = Json(await client.CallToolAsync("change_zone", Args(("changes", changes)))).GetProperty("confirmToken").GetString();
        await client.CallToolAsync("change_zone", Args(("changes", changes), ("confirm", token)));
        var after = host.Store.Current.Revision;

        var again = await client.CallToolAsync("change_zone", Args(("changes", changes), ("confirm", token)));

        Assert.True(again.IsError);
        Assert.Contains("already used", McpTestHost.TextOf(again));
        Assert.Equal(after, host.Store.Current.Revision);
    }

    [Fact]
    public async Task ATokenForOneChange_CannotApplyAnother()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var token = Json(await client.CallToolAsync("change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 6 })))).GetProperty("confirmToken").GetString();
        var before = host.Store.Current.Revision;

        var otherValue = await client.CallToolAsync("change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 60 }), ("confirm", token)));
        var otherTool = await client.CallToolAsync("change_vault", Args(("changes", new Dictionary<string, object> { ["potMass"] = 6 }), ("confirm", token)));

        Assert.True(otherValue.IsError);
        Assert.Contains("another change", McpTestHost.TextOf(otherValue));
        Assert.True(otherTool.IsError);
        Assert.Equal(before, host.Store.Current.Revision);
        Assert.Equal(4, host.Store.Current.Config.WorldEvents.Zone.DamageMass);
    }

    [Fact]
    public async Task ATokenIsRefused_WhenTheConfigChangedInBetween()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var changes = new Dictionary<string, object> { ["damageMass"] = 6 };
        var token = Json(await client.CallToolAsync("change_zone", Args(("changes", changes)))).GetProperty("confirmToken").GetString();
        host.Store.Update(host.Store.Current.Config); // as the admin page would save
        var between = host.Store.Current.Revision;

        var result = await client.CallToolAsync("change_zone", Args(("changes", changes), ("confirm", token)));

        Assert.True(result.IsError);
        Assert.Contains("changed since", McpTestHost.TextOf(result));
        Assert.Equal(between, host.Store.Current.Revision);
    }

    [Theory]
    [InlineData("shrinkSeconds", 1, "The change was refused")]
    [InlineData("noSuchSetting", 1, "has no setting 'noSuchSetting'")]
    [InlineData("damageMass", "lots", "'damageMass' needs a whole number")]
    public async Task AChangeThatDoesNotHoldUp_IsRefusedInPlainWords_AndChangesNothing(string field, object value, string expected)
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current.Revision;
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var result = await client.CallToolAsync("change_zone", Args(("changes", new Dictionary<string, object> { [field] = value })));

        Assert.True(result.IsError);
        var text = McpTestHost.TextOf(result);
        Assert.Contains(expected, text);
        Assert.Contains("Nothing was changed", text);
        Assert.DoesNotContain("Parameter", text);
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Fact]
    public async Task AChangeToTheSameValue_SaysNothingWouldChange_AndGivesNoToken()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var result = Json(await client.CallToolAsync("change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 4 }))));

        Assert.Equal("unchanged", result.GetProperty("status").GetString());
        Assert.False(result.TryGetProperty("confirmToken", out _));
    }

    // The writes, one per area

    private static async Task<JsonElement> ConfirmAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var proposed = await client.CallToolAsync(tool, arguments);
        Assert.True(proposed.IsError is not true, McpTestHost.TextOf(proposed));
        var token = Json(proposed).GetProperty("confirmToken").GetString();
        var applied = await client.CallToolAsync(tool, new Dictionary<string, object?>(arguments) { ["confirm"] = token });
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        return Json(applied);
    }

    [Fact]
    public async Task SwitchWorldEvent_SwitchesOneEvent_OrAllOfThem()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await ConfirmAsync(client, "switch_world_event", Args(("kind", "meteors"), ("on", false)));
        await ConfirmAsync(client, "switch_world_event", Args(("kind", "all"), ("on", false)));

        Assert.False(host.Store.Current.Config.WorldEvents.Meteors.Enabled);
        Assert.False(host.Store.Current.Config.WorldEvents.Enabled);
        Assert.True(host.Store.Current.Config.WorldEvents.Lightning.Enabled);
    }

    [Fact]
    public async Task ChangeWorldEvent_ChangesAPlainEvent_AndSendsTheBossesToTheirOwnTools()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await ConfirmAsync(client, "change_world_event", Args(("kind", "fruit_shower"), ("changes", new Dictionary<string, object> { ["fruitsPerSecond"] = 12 })));
        var turret = await client.CallToolAsync("change_world_event", Args(("kind", "turret"), ("changes", new Dictionary<string, object> { ["hitPoints"] = 5 })));

        Assert.Equal(12, host.Store.Current.Config.WorldEvents.FruitShower.FruitsPerSecond);
        Assert.True(turret.IsError);
        Assert.Contains("change_turret", McpTestHost.TextOf(turret));
    }

    [Fact]
    public async Task ChangePerk_ChangesItsNumbersAndAnEffectAmount_ButNeverItsScript()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await ConfirmAsync(client, "change_perk", Args(("perkId", "magnet"), ("changes", new Dictionary<string, object> { ["foodsRequired"] = 7 }),
            ("effectAmounts", new Dictionary<string, double> { ["Magnet"] = 80 })));
        var script = await client.CallToolAsync("change_perk", Args(("perkId", "magnet"), ("changes", new Dictionary<string, object> { ["script"] = "while(true){}" })));

        var magnet = host.Store.Current.Config.Perks.Perks.Single(perk => perk.Id == "magnet");
        Assert.Equal(7, magnet.FoodsRequired);
        Assert.Equal(80, magnet.AllEffects().Single().Amount);
        Assert.True(script.IsError);
        Assert.Null(magnet.Script);
    }

    [Fact]
    public async Task ChangePerkOptions_ChangesTheShotSpread()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await ConfirmAsync(client, "change_perk_options", Args(("changes", new Dictionary<string, object> { ["shotSpreadDegrees"] = 5.5 })));

        Assert.Equal(5.5, host.Store.Current.Config.Perks.ShotSpreadDegrees);
    }

    [Fact]
    public async Task ChangePrize_ChangesOneKindOfPrize()
    {
        await using var host = await McpTestHost.StartAsync();
        var prize = host.Store.Current.Config.Prize.Definitions()[0];
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await ConfirmAsync(client, "change_prize", Args(("prizeId", prize.Id), ("changes", new Dictionary<string, object> { ["value"] = prize.Value + 5 })));

        Assert.Equal(prize.Value + 5, host.Store.Current.Config.Prize.Definitions().Single(candidate => candidate.Id == prize.Id).Value);
    }

    [Fact]
    public async Task SwitchPrizes_SwitchesEveryPrizeOffAndOn_AndSayingTheSameChangesNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Config.Prize.Enabled;

        await ConfirmAsync(client, "switch_prizes", Args(("on", !before)));
        Assert.Equal(!before, host.Store.Current.Config.Prize.Enabled);
        var same = Json(await client.CallToolAsync("switch_prizes", Args(("on", !before))));

        Assert.Equal("unchanged", same.GetProperty("status").GetString());
        await ConfirmAsync(client, "switch_prizes", Args(("on", before)));
        Assert.Equal(before, host.Store.Current.Config.Prize.Enabled);
    }

    [Fact]
    public async Task ChangePrivateRooms_ChangesTheLifetimes_AndRefusesOnesOutOfRange()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var applied = await ConfirmAsync(client, "change_private_rooms", Args(("changes", new Dictionary<string, object> { ["emptyPrivateRoomMinutes"] = 7, ["maxPrivateRoomMinutes"] = 90 })));
        var bad = await client.CallToolAsync("change_private_rooms", Args(("changes", new Dictionary<string, object> { ["emptyPrivateRoomMinutes"] = 0 })));
        var unknown = await client.CallToolAsync("change_private_rooms", Args(("changes", new Dictionary<string, object> { ["nope"] = 1 })));

        Assert.Equal("applied", applied.GetProperty("status").GetString());
        Assert.Equal(7, host.Store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
        Assert.Equal(90, host.Store.Current.Config.Rooms.MaxPrivateRoomMinutes);
        Assert.True(bad.IsError);
        Assert.True(unknown.IsError);
        Assert.Equal(7, host.Store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
    }

    [Fact]
    public async Task ThePrivateRoomsAndPrizesWrites_NeedTheAdminLevel()
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current.Revision;
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        await CallRefusedAsync(client, "switch_prizes", Args(("on", false)));
        await CallRefusedAsync(client, "change_private_rooms", Args(("changes", new Dictionary<string, object> { ["emptyPrivateRoomMinutes"] = 5 })));

        Assert.Equal(before, host.Store.Current.Revision);
    }

    private static async Task CallRefusedAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(tool, arguments);
        Assert.True(result.IsError);
        Assert.Contains("MCP admin key", McpTestHost.TextOf(result));
    }

    [Fact]
    public async Task SaveReward_AddsARewardAndWhatGivesIt_AndRemoveReward_TakesItAwayFromEverything()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await ConfirmAsync(client, "save_reward", Args(("rewardId", "mcp-life"), ("name", "One more life"),
            ("settings", new Dictionary<string, object> { ["extraLives"] = 1 }), ("givenBy", new[] { "turret", "vault" })));

        var config = host.Store.Current.Config;
        Assert.Equal(1, config.Rewards.Single(reward => reward.Id == "mcp-life").Reward.ExtraLives);
        Assert.Contains("mcp-life", config.WorldEvents.Turret.RewardIds);
        Assert.Contains("mcp-life", config.WorldEvents.Vault.RewardIds);
        Assert.DoesNotContain("mcp-life", config.WorldEvents.Bounty.RewardIds);

        await ConfirmAsync(client, "remove_reward", Args(("rewardId", "mcp-life")));

        config = host.Store.Current.Config;
        Assert.DoesNotContain(config.Rewards, reward => reward.Id == "mcp-life");
        Assert.DoesNotContain("mcp-life", config.WorldEvents.Turret.RewardIds);
        Assert.DoesNotContain("mcp-life", config.WorldEvents.Vault.RewardIds);
    }

    [Fact]
    public async Task SaveReward_GivenByNothing_LeavesAGiverWithNoneGivingNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        await ConfirmAsync(client, "save_reward", Args(("rewardId", "solo"), ("name", "Solo"), ("settings", new Dictionary<string, object> { ["bonusMass"] = 50 }),
            ("givenBy", new[] { "bounty" })));
        foreach (var other in host.Store.Current.Config.WorldEvents.Bounty.RewardIds.Where(id => id != "solo").ToList())
            await ConfirmAsync(client, "save_reward", Args(("rewardId", other), ("givenBy", Array.Empty<string>())));

        await ConfirmAsync(client, "save_reward", Args(("rewardId", "solo"), ("givenBy", Array.Empty<string>())));

        var bounty = host.Store.Current.Config.WorldEvents.Bounty;
        Assert.Empty(bounty.RewardIds);
        Assert.True(bounty.Reward.IsEmpty);
        Assert.DoesNotContain(host.Store.Current.Config.Rewards, reward => reward.Id.StartsWith("bounty-reward", StringComparison.Ordinal));
    }
}
