using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using SettingChange = Domain.Game.Settings.SettingChange;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The preset, export, import and change log tools of the MCP server (docs/GAME_SETTINGS.md): reads, and two-call writes through the same service as the page.</summary>
public sealed class McpGamePresetTests
{
    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(ModelContextProtocol.Protocol.CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private static async Task<JsonElement> TwoCallsAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var plan = await client.CallToolAsync(tool, arguments);
        Assert.True(plan.IsError is not true, McpTestHost.TextOf(plan));
        var planned = Json(plan);
        Assert.Equal("needs_confirmation", planned.GetProperty("status").GetString());
        var applied = await client.CallToolAsync(tool, new Dictionary<string, object?>(arguments) { ["confirm"] = planned.GetProperty("confirmToken").GetString() });
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        Assert.Equal("applied", Json(applied).GetProperty("status").GetString());
        return planned;
    }

    private static void Set(McpTestHost host, string key, object value)
        => Assert.Equal(GameSettingsStatus.Saved, host.Services.GetRequiredService<IGameSettingsService>()
            .Change([new SettingChange(key, JsonSerializer.SerializeToElement(value))], host.Store.Current.Revision, new GameSettingsActor(GameSettingsChannels.Admin, "admin"), false).Status);

    [Fact]
    public async Task AKeyThatIsNotTheOwners_CannotReplaceNorDeleteTheOwnersPreset()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var transfer = host.Services.GetRequiredService<GameSettingsTransfer>();
        Assert.Equal(PresetSaveStatus.Saved, transfer.SavePreset("owners", false, new GameSettingsActor(GameSettingsChannels.Admin, "owner"), isOwner: true).Status);

        var replace = await client.CallToolAsync("save_game_preset", Args(("name", "owners"), ("replace", true)));
        var delete = await client.CallToolAsync("delete_game_preset", Args(("name", "owners")));

        Assert.True(replace.IsError);
        Assert.True(delete.IsError);
        Assert.Contains("Only the owner", McpTestHost.TextOf(replace));
        Assert.Contains("Only the owner", McpTestHost.TextOf(delete));
        Assert.NotNull(transfer.Preset("owners", isOwner: true));
    }

    [Fact]
    public async Task APreset_IsSaved_Listed_Applied_AndDeleted_InTwoCallsEach_AndTheLogHasThem()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        Set(host, "snakeRules.shotCostMass", 4);

        var saveFirst = await client.CallToolAsync("save_game_preset", Args(("name", "Event night")));
        Assert.Empty(host.Services.GetRequiredService<GameSettingsTransfer>().Presets(false));
        await client.CallToolAsync("save_game_preset", new Dictionary<string, object?>(Args(("name", "Event night"))) { ["confirm"] = Json(saveFirst).GetProperty("confirmToken").GetString() });
        var listed = Json(await client.CallToolAsync("game_presets", Args()));
        var values = Json(await client.CallToolAsync("game_presets", Args(("name", "event night"))));
        Set(host, "snakeRules.shotCostMass", 2);
        var applyPlan = await TwoCallsAsync(client, "apply_game_preset", Args(("name", "event night")));
        var appliedCost = host.Store.Current.Config.SnakeRules.ShotCostMass;
        await TwoCallsAsync(client, "delete_game_preset", Args(("name", "Event night")));

        var preset = listed.GetProperty("presets").EnumerateArray().Single();
        Assert.Equal(("Event night", "admin-1"), (preset.GetProperty("name").GetString(), preset.GetProperty("createdBy").GetString()));
        Assert.Equal(4, values.GetProperty("values").GetProperty("snakeRules.shotCostMass").GetDouble());
        Assert.Equal(["snakeRules.shotCostMass: from 2 to 4."], applyPlan.GetProperty("summary").EnumerateArray().Select(line => line.GetString()));
        Assert.Equal(4, appliedCost);
        Assert.Empty(host.Services.GetRequiredService<GameSettingsTransfer>().Presets(false));
        var tools = host.Services.GetRequiredService<McpChangeLog>().Page(0, 10, withAdminPage: false).Items.Select(entry => entry.Tool).ToList();
        Assert.Contains(GameSettingsTransfer.SavePresetTool, tools);
        Assert.Contains(GameSettingsTransfer.ApplyPresetTool, tools);
        Assert.Contains(GameSettingsTransfer.DeletePresetTool, tools);
        var changes = Json(await client.CallToolAsync("game_setting_changes", Args()));
        Assert.Equal(GameSettingsTransfer.ApplyPresetTool, changes.GetProperty("items").EnumerateArray().First().GetProperty("tool").GetString());
    }

    [Fact]
    public async Task ApplyingAPreset_AfterAChangeBetweenTheTwoCalls_ChangesNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        Set(host, "snakeRules.shotCostMass", 4);
        await TwoCallsAsync(client, "save_game_preset", Args(("name", "four")));
        Set(host, "snakeRules.shotCostMass", 2);
        var plan = Json(await client.CallToolAsync("apply_game_preset", Args(("name", "four"))));
        Set(host, "massDamage.bodyShare", 0.1);

        var applied = await client.CallToolAsync("apply_game_preset", Args(("name", "four"), ("confirm", plan.GetProperty("confirmToken").GetString())));

        Assert.True(applied.IsError);
        Assert.Contains("changed since", McpTestHost.TextOf(applied));
        Assert.Equal(2, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public async Task ExportThenImport_InTwoCalls_GivesBackTheValues_AndListsWhatIsSkipped()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        Set(host, "massDamage.bodyShare", 0.1);
        var export = Json(await client.CallToolAsync("export_game_settings", Args()));
        Set(host, "massDamage.bodyShare", 0.2);
        var file = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(export.GetRawText())!;
        var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(file["values"].GetRawText())!;
        values["nope.nothing"] = JsonSerializer.SerializeToElement(1);
        file["values"] = JsonSerializer.SerializeToElement(values);

        var plan = await TwoCallsAsync(client, "import_game_settings", Args(("settings", file)));

        Assert.Equal(["massDamage.bodyShare: from 0.2 to 0.1."], plan.GetProperty("summary").EnumerateArray().Select(line => line.GetString()));
        Assert.Contains("nope.nothing", plan.GetProperty("skipped").EnumerateArray().Single().GetString());
        Assert.Equal(0.1, host.Store.Current.Config.MassDamage.BodyShare);
    }

    [Fact]
    public async Task TheReadKey_ReadsPresetsExportAndChanges_ButCannotWrite()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var save = await client.CallToolAsync("save_game_preset", Args(("name", "x")));
        var import = await client.CallToolAsync("import_game_settings", Args(("settings", new { version = 1, values = new Dictionary<string, object> { ["snakeRules.shotCostMass"] = 3 } })));
        var presets = await client.CallToolAsync("game_presets", Args());
        var export = Json(await client.CallToolAsync("export_game_settings", Args()));

        Assert.True(save.IsError);
        Assert.True(import.IsError);
        Assert.True(presets.IsError is not true);
        Assert.Equal(host.Store.Current.Revision, export.GetProperty("revision").GetString());
        Assert.Equal(1, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }
}
