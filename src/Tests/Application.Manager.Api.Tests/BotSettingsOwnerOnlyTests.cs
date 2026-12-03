using System.Text.Json;
using System.Text.Json.Nodes;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Mcp.Generated;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Mcp;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SettingChange = Domain.Game.Settings.SettingChange;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The settings groups bots and botBrain are the owner's only (docs/research/CONFIG_ENGINE.md, section 4): no plain admin, MCP key (but the owner's write
/// key) or browser ever sees a key, a value, a change-log line, a preset entry or a tool of them; yet the game servers, which play by them, get both in the
/// config they fetch, while bot careers (read by the manager alone) stay out of it.
/// </summary>
public sealed class BotSettingsOwnerOnlyTests : IDisposable
{
    private static readonly GameSettingsActor Owner = new(GameSettingsChannels.Admin, "owner");
    private static readonly string[] Groups = ["bots", "botBrain"];

    private readonly PersistenceTestHost _database = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly GameplayConfigStore _store = new();
    private readonly McpChangeLog _log;
    private readonly GameSettingsService _settings;
    private readonly GameSettingsTransfer _transfer;
    private readonly GameSettingsHistory _history;

    public BotSettingsOwnerOnlyTests()
    {
        _log = new McpChangeLog(_database.Factory, _time);
        _settings = new GameSettingsService(_store, _log);
        _transfer = new GameSettingsTransfer(_settings, new InMemoryGameplayPresetStore(), _time, _log);
        _history = new GameSettingsHistory(_settings, _log);
    }

    public void Dispose() => _database.Dispose();

    /// <summary>The owner changes one setting of each bot group, saves a preset of everything and so leaves a change-log entry.</summary>
    private void OwnerTunesTheBots()
    {
        var outcome = _settings.Change([
            new SettingChange("bots.targetSnakes", JsonSerializer.SerializeToElement(12)),
            new SettingChange("botBrain.sightRadius", JsonSerializer.SerializeToElement(700))], _store.Current.Revision, Owner, isOwner: true);
        Assert.Equal(GameSettingsStatus.Saved, outcome.Status);
        Assert.Equal(PresetSaveStatus.Saved, _transfer.SavePreset("owners", replace: false, Owner, isOwner: true).Status);
    }

    private static ControllerContext Context(bool isOwner)
    {
        var http = new DefaultHttpContext();
        if (!isOwner) http.Items[AdminAuth.AccountItem] = Guid.NewGuid();
        return new ControllerContext { HttpContext = http };
    }

    private static string Text(IActionResult result) => result switch
    {
        JsonResult json => JsonSerializer.Serialize(json.Value, json.SerializerSettings as JsonSerializerOptions ?? GameplayConfig.Json),
        ObjectResult objectResult => JsonSerializer.Serialize(objectResult.Value, GameplayConfig.Json),
        _ => throw new InvalidOperationException(result.GetType().Name)
    };

    /// <summary>Nothing in <paramref name="text"/> tells the bot groups exist: no key of theirs, no group of the config.</summary>
    private static void TellsNothingOfTheBotGroups(string text)
    {
        Assert.DoesNotContain("bots.", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("botBrain", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"bots\"", text, StringComparison.OrdinalIgnoreCase);
    }

    // The game servers get them

    [Fact]
    public void TheConfigTheGameServersFetch_HasTheBotsAndTheirBrain_AsTheOwnerSetThem_ButNotTheBotCareers()
    {
        OwnerTunesTheBots();

        var text = Text(new GameplayController(_store).Get());

        var config = JsonNode.Parse(text)!["config"]!.AsObject();
        Assert.True(config.ContainsKey("bots"));
        Assert.True(config.ContainsKey("botBrain"));
        Assert.False(config.ContainsKey("botCareer"));
        var document = JsonSerializer.Deserialize<GameplayDocument>(text, GameplayConfig.Json)!;
        Assert.Equal(12, document.Config.Bots.TargetSnakes);
        Assert.Equal(700, document.Config.BotBrain.SightRadius);
        Assert.Equal(new Domain.Game.Accounts.BotCareerOptions(), document.Config.BotCareer);
    }

    [Fact]
    public void OnlyTheBotCareers_AreManagerOnly()
    {
        Assert.Equal(["botCareer"], GameplaySections.ManagerOnly.Select(section => section.Name));
        Assert.Equal(new[] { "botBrain", "botCareer", "bots" }, GameplaySections.OwnerOnly.Select(section => section.Name).Order(StringComparer.Ordinal));
    }

    // No one else sees them

    [Fact]
    public void ThePlainAdminsRoutes_NeverShowThem_TheOwnersDo()
    {
        OwnerTunesTheBots();
        var admin = Context(isOwner: false);
        var owner = Context(isOwner: true);

        var adminTexts = new[]
        {
            Text(new AdminGameplayController(_store) { ControllerContext = admin }.Get()),
            Text(new AdminGameSettingsController(_settings) { ControllerContext = admin }.Schema()),
            Text(new AdminGameSettingsController(_settings) { ControllerContext = admin }.Current()),
            Text(new AdminGameSettingsTransferController(_transfer, _history) { ControllerContext = admin }.Export()),
            Text(new AdminGameSettingsTransferController(_transfer, _history) { ControllerContext = admin }.Presets()),
            Text(new AdminGameSettingsTransferController(_transfer, _history) { ControllerContext = admin }.Preset("owners")),
            Text(new AdminGameSettingsTransferController(_transfer, _history) { ControllerContext = admin }.Changes()),
        };

        Assert.All(adminTexts, TellsNothingOfTheBotGroups);
        Assert.Contains("bots.targetSnakes", Text(new AdminGameSettingsController(_settings) { ControllerContext = owner }.Schema()));
        Assert.Contains("botBrain.sightRadius", Text(new AdminGameSettingsTransferController(_transfer, _history) { ControllerContext = owner }.Export()));
        Assert.Contains("\"botBrain\"", Text(new AdminGameplayController(_store) { ControllerContext = owner }.Get()));
    }

    [Fact]
    public void TheSettingsService_ForANonOwner_HasNoKeyNoCategoryNoValue_AndRefusesThemAsUnknown()
    {
        OwnerTunesTheBots();

        var schema = _settings.Schema(isOwner: false);
        var state = _settings.Current(isOwner: false);
        var refused = _settings.Change([new SettingChange("bots.enabled", JsonSerializer.SerializeToElement(false))], _store.Current.Revision,
            new GameSettingsActor(GameSettingsChannels.Admin, "admin"), isOwner: false);
        var evaluated = _settings.Evaluate(new FormulaEvaluationRequest("botBrain.sightRadius"), isOwner: false);

        Assert.DoesNotContain(schema.Settings, setting => Groups.Any(group => setting.Key.StartsWith(group + ".", StringComparison.Ordinal)));
        Assert.DoesNotContain(SettingCategories.Bots, schema.Categories);
        Assert.DoesNotContain(state.Values.Keys.Concat(state.Defaults.Keys), key => Groups.Any(group => key.StartsWith(group + ".", StringComparison.Ordinal)));
        Assert.Equal(("bots.enabled", GameSettingsService.UnknownSetting), (refused.Errors.Single().Key, refused.Errors.Single().Message));
        Assert.True(_store.Current.Config.Bots.Enabled);
        Assert.Equal(GameSettingsService.UnknownSetting, Assert.Single(evaluated.Errors).Message);
        Assert.Contains(_settings.Schema(isOwner: true).Settings, setting => setting.Key == "botBrain.sightRadius");
    }

    [Fact]
    public void TheExport_ThePresets_AndTheChangeLog_ForANonOwner_LeaveThemOut()
    {
        OwnerTunesTheBots();

        var export = _transfer.Export(isOwner: false);
        var listed = Assert.Single(_transfer.Presets(isOwner: false));
        var preset = _transfer.Preset("owners", isOwner: false)!;
        var page = _history.Page(0, 50, isOwner: false);
        var mcpView = _log.Page(0, 50, withAdminPage: false, view: entry => _history.View(entry, isOwner: false));

        Assert.DoesNotContain(export.Values.Keys, key => Groups.Any(group => key.StartsWith(group + ".", StringComparison.Ordinal)));
        Assert.Equal(_settings.Schema(isOwner: false).Settings.Count, listed.Settings);
        Assert.DoesNotContain(preset.Values.Keys, key => Groups.Any(group => key.StartsWith(group + ".", StringComparison.Ordinal)));
        Assert.Empty(page.Items);
        // The change log of every channel keeps the preset saved (no setting in it), never the change of the bot settings.
        Assert.Equal("save_game_preset", Assert.Single(mcpView.Items).Tool);
        TellsNothingOfTheBotGroups(JsonSerializer.Serialize(mcpView.Items));
        Assert.Contains("bots.targetSnakes", _transfer.Export(isOwner: true).Values.Keys);
        Assert.Contains(_history.Page(0, 50, isOwner: true).Items, item => item.Changes.Any(change => change.Key == "botBrain.sightRadius"));
    }

    [Fact]
    public void ThePlainAdminsRoutes_CannotReplaceNorDeleteTheOwnersPreset_403OwnerOnly_TheOwnersCan()
    {
        OwnerTunesTheBots();
        var admin = new AdminGameSettingsTransferController(_transfer, _history) { ControllerContext = Context(isOwner: false) };
        var owner = new AdminGameSettingsTransferController(_transfer, _history) { ControllerContext = Context(isOwner: true) };

        var replaced = Assert.IsAssignableFrom<ObjectResult>(admin.SavePreset(new AdminGameSettingsTransferController.SavePresetBody("owners", true)));
        var deleted = Assert.IsAssignableFrom<ObjectResult>(admin.DeletePreset("owners"));

        Assert.Equal((StatusCodes.Status403Forbidden, StatusCodes.Status403Forbidden), (replaced.StatusCode, deleted.StatusCode));
        Assert.Contains("ownerOnly", Text(replaced));
        Assert.Contains("ownerOnly", Text(deleted));
        Assert.Contains("bots.targetSnakes", _transfer.Preset("owners", isOwner: true)!.Values.Keys);
        Assert.IsType<OkObjectResult>(owner.SavePreset(new AdminGameSettingsTransferController.SavePresetBody("owners", true)));
        Assert.IsType<NoContentResult>(owner.DeletePreset("owners"));
    }

    [Fact]
    public void TheReasonOfARefusedChange_ForANonOwner_KeepsWhatItSees_AndNamesNoBotSetting()
    {
        var revision = _store.Current.Revision;
        // A refused owner change that mixed a plain setting and bot settings, as McpGameSettingsWrites writes it.
        _log.RecordSettings("mcp", "owner-key", "change_game_settings", ["bots.targetSnakes: from 8 to 999.", "snakeRules.shotCostMass: from 1 to -5."], applied: false,
            "bots.targetSnakes: It must be 0 to 64. snakeRules.shotCostMass: It must be 0 or more. botBrain.sightRadius: It must be 50 to 2000.", revision, null);
        // One about bot settings only, one whose visible part names a bot setting, and one of another tool.
        _log.RecordSettings("mcp", "owner-key", "change_game_settings", ["bots.targetSnakes: from 8 to 999."], applied: false, "bots.targetSnakes: It must be 0 to 64.", revision, null);
        _log.RecordSettings("mcp", "owner-key", "change_game_settings", ["snakeRules.shotCostMass: from 1 to 2."], applied: false,
            "snakeRules.shotCostMass: It must stay under botBrain.sightRadius.", revision, null);
        _log.RecordSettings("mcp", "owner-key", "change_perk", ["Perk magnet: cooldown from 10 to 12."], applied: false, "The config did not hold up: bots.maxBotsPerRoom is 0.", revision, null);

        var page = _history.Page(0, 50, isOwner: false);
        var mcpView = _log.Page(0, 50, withAdminPage: false, view: entry => _history.View(entry, isOwner: false));
        var forOwner = _log.Page(0, 50, withAdminPage: false, view: entry => _history.View(entry, isOwner: true));

        TellsNothingOfTheBotGroups(JsonSerializer.Serialize(page.Items));
        TellsNothingOfTheBotGroups(JsonSerializer.Serialize(mcpView.Items));
        var mixed = mcpView.Items.Single(entry => entry.Summary.Contains("from 1 to -5"));
        Assert.Equal("snakeRules.shotCostMass: It must be 0 or more.", mixed.Reason);
        Assert.All(mcpView.Items.Where(entry => entry != mixed), entry => Assert.DoesNotContain("snakeRules", entry.Reason ?? ""));
        Assert.Contains("change_perk", mcpView.Items.Select(entry => entry.Tool));
        Assert.Contains(forOwner.Items, entry => entry.Reason!.Contains("botBrain.sightRadius: It must be 50 to 2000."));
    }

    // MCP

    [Fact]
    public async Task TheMcpReadTools_AndTheToolList_OfKeysThatAreNotTheOwners_NeverShowThem()
    {
        await using var host = await McpTestHost.StartAsync();
        foreach (var key in new[] { McpTestHost.ReadKey, McpTestHost.AdminKey })
        {
            await using var client = await host.ClientAsync(key);
            var tools = await client.ListToolsAsync();
            var schema = McpTestHost.TextOf(await client.CallToolAsync("game_settings_schema", new Dictionary<string, object?>()));
            var values = McpTestHost.TextOf(await client.CallToolAsync("game_settings", new Dictionary<string, object?>()));
            var bots = McpTestHost.TextOf(await client.CallToolAsync("game_settings_schema", new Dictionary<string, object?> { ["category"] = "bots" }));
            var madeUp = McpTestHost.TextOf(await client.CallToolAsync("game_settings_schema", new Dictionary<string, object?> { ["category"] = "nosuch" }));

            Assert.DoesNotContain(tools, tool => tool.Name is "rules_bots" or "change_rules_bots");
            TellsNothingOfTheBotGroups(schema);
            TellsNothingOfTheBotGroups(values);
            // Asked for by name, the category answers as one that does not exist.
            Assert.Equal(madeUp.Replace("nosuch", "X"), bots.Replace("bots", "X"));
            TellsNothingOfTheBotGroups(string.Join("\n", tools.Select(tool => tool.Name + " " + tool.Description + " " + tool.ProtocolTool.InputSchema.GetRawText())));
        }
    }

    [Fact]
    public async Task TheGeneratedBotsPair_IsListedForTheOwnersWriteKeyOnly_AndCarriesBothGroups()
    {
        await using var host = await McpTestHost.StartAsync();
        var registry = host.Services.GetRequiredService<McpGeneratedTools>();
        var owner = new McpAccess(McpLevel.Admin, "owner-1") { IsOwner = true };
        var ownersReadKey = new McpAccess(McpLevel.Read, "owner-read") { IsOwner = true };
        var admin = new McpAccess(McpLevel.Admin, "admin-1");
        var reader = new McpAccess(McpLevel.Read, "read-1");

        var ownerTools = registry.Visible(owner).Select(entry => entry.Tool).ToList();

        var read = ownerTools.Single(tool => tool.Name == "rules_bots");
        var write = ownerTools.Single(tool => tool.Name == "change_rules_bots");
        Assert.True(read.OwnerOnly);
        Assert.True(write.OwnerOnly);
        var arguments = write.InputSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToHashSet();
        Assert.Contains("targetSnakes", arguments);
        Assert.Contains("sightRadius", arguments);
        Assert.Contains("maxGames", arguments);
        foreach (var other in new[] { ownersReadKey, admin, reader })
            Assert.DoesNotContain(registry.Visible(other), entry => entry.Tool.Name is "rules_bots" or "change_rules_bots");
        Assert.DoesNotContain(registry.Catalog(), tool => tool.Name is "rules_bots" or "change_rules_bots");
        var entry = registry.Visible(owner).Single(candidate => candidate.Tool.Name == "rules_bots");
        var answer = McpTestHost.TextOf(await entry.Source.CallAsync(
            new McpGeneratedCall("rules_bots", new Dictionary<string, JsonElement>(), owner, IsOwner: true), CancellationToken.None));
        Assert.Contains("bots.targetSnakes", answer);
        Assert.Contains("botBrain.sightRadius", answer);
    }
}
