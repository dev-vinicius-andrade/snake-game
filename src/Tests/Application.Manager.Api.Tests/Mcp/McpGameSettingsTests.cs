using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Microsoft.Extensions.DependencyInjection;
using SettingChange = Domain.Game.Settings.SettingChange;
using ModelContextProtocol.Client;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The game settings tools of the MCP server (docs/GAME_SETTINGS.md): reads, a check, and two-call changes and resets through the same service as the page.</summary>
public sealed class McpGameSettingsTests
{
    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(ModelContextProtocol.Protocol.CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private static object[] Changes(params (string Key, object Value)[] changes) => changes.Select(change => (object)new Dictionary<string, object?> { ["key"] = change.Key, ["value"] = change.Value }).ToArray();

    [Fact]
    public async Task ChangeGameSettings_FirstCallChangesNothing_TheConfirmChangesTheValue_AndTheLogHasIt()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var arguments = Args(("changes", Changes(("snakeRules.shotCostMass", 2), ("massDamage.headShare", 0.3))));
        var before = host.Store.Current.Revision;

        var proposed = await client.CallToolAsync("change_game_settings", arguments);

        Assert.True(proposed.IsError is not true, McpTestHost.TextOf(proposed));
        var plan = Json(proposed);
        Assert.Equal("needs_confirmation", plan.GetProperty("status").GetString());
        Assert.Contains("snakeRules.shotCostMass: from 1 to 2.", plan.GetProperty("summary").EnumerateArray().Select(line => line.GetString()));
        Assert.Equal(before, host.Store.Current.Revision);

        var applied = await client.CallToolAsync("change_game_settings", new Dictionary<string, object?>(arguments) { ["confirm"] = plan.GetProperty("confirmToken").GetString() });

        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        Assert.Equal("applied", Json(applied).GetProperty("status").GetString());
        Assert.Equal(2, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(0.3, host.Store.Current.Config.MassDamage.HeadShare);
        var entry = host.Services.GetRequiredService<McpChangeLog>().Page(0, 10, withAdminPage: false).Items.Single();
        Assert.Equal(("mcp", "admin-1", "change_game_settings", "applied"), (entry.KeyLevel, entry.KeyLabel, entry.Tool, entry.Outcome));
        Assert.Contains("massDamage.headShare: from 0.25 to 0.3.", entry.Summary);
    }

    [Fact]
    public async Task ChangeGameSettings_ThatBreaksAStoredRuleMechanic_IsRefusedAtTheFirstCall_NamingTheRule()
    {
        await using var host = await McpTestHost.StartAsync();
        host.Store.Update(host.Store.Current.Config with
        {
            RuleMechanics =
            [
                new RuleMechanicDefinition
                {
                    Id = "cost-gift", Status = RuleMechanicStatus.Trial, Trigger = RuleTrigger.Eat,
                    Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Amount = "shotCostMass * 50" }],
                },
            ],
        });
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var result = await client.CallToolAsync("change_game_settings", Args(("changes", Changes(("snakeRules.shotCostMass", 5)))));

        Assert.True(result.IsError);
        Assert.Contains("snakeRules.shotCostMass", McpTestHost.TextOf(result));
        Assert.Contains("cost-gift", McpTestHost.TextOf(result));
        Assert.Equal(1, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public async Task ChangeGameSettings_AValueOutOfRange_IsRefusedAtTheFirstCall_WithItsKey()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var result = await client.CallToolAsync("change_game_settings", Args(("changes", Changes(("snakeRules.shotCooldownMilliseconds", 1)))));

        Assert.True(result.IsError);
        Assert.Contains("snakeRules.shotCooldownMilliseconds", McpTestHost.TextOf(result));
        Assert.Equal(250, host.Store.Current.Config.SnakeRules.ShotCooldownMilliseconds);
    }

    [Fact]
    public async Task ChangeGameSettings_AChangeMadeBetweenTheTwoCalls_RefusesTheConfirm()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var arguments = Args(("changes", Changes(("snakeRules.shotCostMass", 2))));
        var token = Json(await client.CallToolAsync("change_game_settings", arguments)).GetProperty("confirmToken").GetString();
        host.Store.Update(host.Store.Current.Config with { Rooms = new RoomLifetimeOptions { EmptyPrivateRoomMinutes = 8, MaxPrivateRoomMinutes = 80 } });

        var applied = await client.CallToolAsync("change_game_settings", new Dictionary<string, object?>(arguments) { ["confirm"] = token });

        Assert.True(applied.IsError);
        Assert.Contains("changed since", McpTestHost.TextOf(applied));
        Assert.Equal(1, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public async Task ResetGameSettings_PutsACategoryBack_InTwoCalls()
    {
        await using var host = await McpTestHost.StartAsync();
        var service = host.Services.GetRequiredService<IGameSettingsService>();
        service.Change([new SettingChange("snakeRules.shotCostMass", 5L), new SettingChange("snakeRules.boostSpeedMultiplier", 2.0)], host.Store.Current.Revision,
            new GameSettingsActor(GameSettingsChannels.Admin, "admin"), isOwner: false);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var arguments = Args(("category", "Shots"));

        var plan = Json(await client.CallToolAsync("reset_game_settings", arguments));
        var applied = await client.CallToolAsync("reset_game_settings", new Dictionary<string, object?>(arguments) { ["confirm"] = plan.GetProperty("confirmToken").GetString() });

        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        Assert.Equal(["snakeRules.shotCostMass: from 5 to 1."], plan.GetProperty("summary").EnumerateArray().Select(line => line.GetString()));
        Assert.Equal(1, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(2.0, host.Store.Current.Config.SnakeRules.BoostSpeedMultiplier);
    }

    [Fact]
    public async Task TheReadKey_CannotChangeOrReset_ButReadsAndChecks()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var change = await client.CallToolAsync("change_game_settings", Args(("changes", Changes(("snakeRules.shotCostMass", 2)))));
        var reset = await client.CallToolAsync("reset_game_settings", Args(("all", true)));
        var check = Json(await client.CallToolAsync("check_game_settings", Args(("changes", Changes(("snakeRules.shotCostMass", 2.5), ("massDamage.bodyShare", 0.1))))));

        Assert.True(change.IsError);
        Assert.True(reset.IsError);
        Assert.False(check.GetProperty("ok").GetBoolean());
        Assert.Equal("snakeRules.shotCostMass", check.GetProperty("errors").EnumerateArray().Single().GetProperty("key").GetString());
        Assert.Equal(1, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public async Task TheReadTools_ListTheSchema_TheValues_AndFilterThem()
    {
        await using var host = await McpTestHost.StartAsync();
        host.Store.Update(host.Store.Current.Config with { MassDamage = new MassDamageOptions { BodyShare = 0.1 } });
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var schema = Json(await client.CallToolAsync("game_settings_schema", Args(("category", "damage"))));
        var all = Json(await client.CallToolAsync("game_settings", Args()));
        var changed = Json(await client.CallToolAsync("game_settings", Args(("changedOnly", true))));
        var one = Json(await client.CallToolAsync("game_settings", Args(("key", "snakeRules.shotRange"))));
        var unknown = await client.CallToolAsync("game_settings", Args(("key", "snakeRules.nope")));

        Assert.All(schema.GetProperty("settings").EnumerateArray(), setting => Assert.Equal("Damage", setting.GetProperty("category").GetString()));
        // An MCP key is never the owner: the owner-only settings (bot careers) are not among them.
        Assert.Equal(GameSettings.Schema.Count(setting => !setting.OwnerOnly), all.GetProperty("settings").GetArrayLength());
        Assert.DoesNotContain(all.GetProperty("settings").EnumerateArray(), setting => setting.GetProperty("key").GetString()!.StartsWith("botCareer.", StringComparison.Ordinal));
        Assert.Equal(host.Store.Current.Revision, all.GetProperty("revision").GetString());
        var only = changed.GetProperty("settings").EnumerateArray().Single();
        Assert.Equal(("massDamage.bodyShare", 0.1, 0.08), (only.GetProperty("key").GetString(), only.GetProperty("value").GetDouble(), only.GetProperty("default").GetDouble()));
        Assert.Equal(900, one.GetProperty("settings").EnumerateArray().Single().GetProperty("value").GetDouble());
        Assert.True(unknown.IsError);
    }

    // Formulas (docs/research/CONFIG_ENGINE.md, 3b)

    private const string ShotCost = "snakeRules.shotCostFormula";

    private const string NewShotCost = "max(shotCostMass, floor(mass * 0.01))";

    private static Dictionary<string, object?> Mass(double mass) => new() { ["mass"] = mass };

    [Fact]
    public async Task TheShotCostFormula_ChangedInTwoCalls_ReadsBack_AndEvaluatesToTheNewNumber()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = Json(await client.CallToolAsync("evaluate_game_formula", Args(("key", ShotCost), ("inputs", Mass(2000)))));
        var arguments = Args(("changes", Changes((ShotCost, NewShotCost))));

        var plan = Json(await client.CallToolAsync("change_game_settings", arguments));
        var applied = await client.CallToolAsync("change_game_settings", new Dictionary<string, object?>(arguments) { ["confirm"] = plan.GetProperty("confirmToken").GetString() });
        var read = Json(await client.CallToolAsync("game_settings", Args(("key", ShotCost))));
        var after = Json(await client.CallToolAsync("evaluate_game_formula", Args(("key", ShotCost), ("inputs", Mass(2000)))));

        Assert.Equal(10, before.GetProperty("outputs").EnumerateArray().Single().GetProperty("output").GetDouble());
        Assert.Equal($"{ShotCost}: from max(shotCostMass, floor(mass * shotCostShare + 1e-9)) to {NewShotCost}.", plan.GetProperty("summary").EnumerateArray().Single().GetString());
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        var row = read.GetProperty("settings").EnumerateArray().Single();
        Assert.Equal(("formula", NewShotCost, true), (row.GetProperty("type").GetString(), row.GetProperty("value").GetString(), row.GetProperty("changed").GetBoolean()));
        Assert.Empty(after.GetProperty("errors").EnumerateArray());
        var point = after.GetProperty("outputs").EnumerateArray().Single();
        Assert.Equal((2000.0, 20.0), (point.GetProperty("inputs").GetProperty("mass").GetDouble(), point.GetProperty("output").GetDouble()));
        Assert.Equal(NewShotCost, host.Store.Current.Config.SnakeRules.ShotCostFormula);
    }

    [Fact]
    public async Task ABadFormula_IsRefusedAtTheFirstCall_WithItsKeyAndPosition_AndCheckSaysThePosition()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var revision = host.Store.Current.Revision;

        var refused = await client.CallToolAsync("change_game_settings", Args(("changes", Changes((ShotCost, "mass * nope")))));
        var check = Json(await client.CallToolAsync("check_game_settings", Args(("changes", Changes((ShotCost, "mass * nope"))))));
        var numberForFormula = await client.CallToolAsync("change_game_settings", Args(("changes", Changes((ShotCost, 3)))));

        Assert.True(refused.IsError);
        Assert.Contains($"{ShotCost}:", McpTestHost.TextOf(refused));
        Assert.Contains("position 7", McpTestHost.TextOf(refused));
        Assert.False(check.GetProperty("ok").GetBoolean());
        var error = check.GetProperty("errors").EnumerateArray().Single();
        Assert.Equal((ShotCost, 7), (error.GetProperty("key").GetString(), error.GetProperty("position").GetInt32()));
        Assert.True(numberForFormula.IsError);
        Assert.Contains(ShotCost, McpTestHost.TextOf(numberForFormula));
        Assert.Equal(revision, host.Store.Current.Revision);
    }

    [Fact]
    public async Task TheReadKey_SeesAFormulasInputsAndNames_ChecksWithSamples_AndEvaluatesASweep()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var schema = Json(await client.CallToolAsync("game_settings_schema", Args(("category", "Shots"))));
        var check = Json(await client.CallToolAsync("check_game_settings", Args(("changes", Changes((ShotCost, NewShotCost))))));
        var sweep = Json(await client.CallToolAsync("evaluate_game_formula", Args(("key", ShotCost), ("expression", NewShotCost),
            ("sweep", new Dictionary<string, object?> { ["input"] = "mass", ["from"] = 0, ["to"] = 4000, ["points"] = 5 }))));
        var wrong = Json(await client.CallToolAsync("evaluate_game_formula", Args(("key", "snakeRules.shotCostMass"))));

        var formula = schema.GetProperty("settings").EnumerateArray().Single(setting => setting.GetProperty("key").GetString() == ShotCost);
        Assert.Equal("formula", formula.GetProperty("type").GetString());
        Assert.Equal("mass", formula.GetProperty("inputs").EnumerateArray().Single().GetProperty("name").GetString());
        Assert.Contains("shotCostShare", formula.GetProperty("names").EnumerateArray().Select(name => name.GetString()));
        Assert.True(check.GetProperty("ok").GetBoolean());
        Assert.Equal(ShotCost, check.GetProperty("samples").EnumerateArray().Single().GetProperty("key").GetString());
        Assert.Equal([1.0, 10, 20, 30, 40], sweep.GetProperty("outputs").EnumerateArray().Select(point => point.GetProperty("output").GetDouble()));
        Assert.Equal("snakeRules.shotCostMass", wrong.GetProperty("errors").EnumerateArray().Single().GetProperty("key").GetString());
        Assert.Empty(wrong.GetProperty("outputs").EnumerateArray());
    }

    [Fact]
    public async Task TheWholeConfigWriteTools_KeepTheSettingsGroups()
    {
        await using var host = await McpTestHost.StartAsync();
        host.Store.Update(host.Store.Current.Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 6 }, MassDamage = new MassDamageOptions { HeadMinimum = 14 } });
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var arguments = Args(("changes", new Dictionary<string, object> { ["hitPoints"] = 61 }));
        var token = Json(await client.CallToolAsync("change_turret", arguments)).GetProperty("confirmToken").GetString();

        var applied = await client.CallToolAsync("change_turret", new Dictionary<string, object?>(arguments) { ["confirm"] = token });

        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        Assert.Equal(61, host.Store.Current.Config.WorldEvents.Turret.HitPoints);
        Assert.Equal(6, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(14, host.Store.Current.Config.MassDamage.HeadMinimum);
    }
}
