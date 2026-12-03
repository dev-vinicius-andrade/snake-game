using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// The generic rule mechanic tools of the MCP server (docs/MCP.md, docs/RULE_MECHANICS.md): read and check with any key, save, set the status and delete in
/// two calls with an admin key, all through <see cref="RuleMechanicsAdmin"/>, every change in the change log.
/// </summary>
public sealed class McpRuleMechanicTests
{
    internal static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    internal static JsonElement Json(CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    /// <summary>A rule as an assistant writes it: the JSON of the admin page, as a dictionary.</summary>
    internal static Dictionary<string, object?> Written(RuleMechanicDefinition rule, bool withVersion = true)
    {
        var fields = JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(rule, GameplayConfig.Json))!;
        if (!withVersion) fields.Remove("version");
        return fields;
    }

    internal static IEnumerable<string?> Lines(JsonElement answer) => answer.GetProperty("summary").EnumerateArray().Select(line => line.GetString());

    /// <summary>Both calls: the plan (which must ask for a confirmation) and what the confirm answered.</summary>
    internal static async Task<(JsonElement Plan, CallToolResult Applied)> TwoCallsAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var proposed = await client.CallToolAsync(tool, arguments);
        Assert.True(proposed.IsError is not true, McpTestHost.TextOf(proposed));
        var plan = Json(proposed);
        Assert.Equal("needs_confirmation", plan.GetProperty("status").GetString());
        var applied = await client.CallToolAsync(tool, new Dictionary<string, object?>(arguments) { ["confirm"] = plan.GetProperty("confirmToken").GetString() });
        return (plan, applied);
    }

    private static void Store(McpTestHost host, params RuleMechanicDefinition[] rules)
        => host.Store.Update(host.Store.Current.Config with { RuleMechanics = rules.ToList() });

    // Read and check

    [Fact]
    public async Task TheReadTools_GiveTheRules_TheOptions_AndACheck_ToAReadKey()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer(), RuleMechanicSamples.ZoneTax());
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var list = Json(await reader.CallToolAsync("rule_mechanics", Args()));
        var options = Json(await reader.CallToolAsync("rule_mechanic_options", Args()));
        var fine = Json(await reader.CallToolAsync("check_rule_mechanic", Args(("rule", Written(RuleMechanicSamples.GiantSlayer())))));
        var bad = Json(await reader.CallToolAsync("check_rule_mechanic", Args(("rule", Written(RuleMechanicSamples.GiantSlayer() with { Chance = 2, When = "mass >" })))));

        Assert.Equal(2, list.GetProperty("total").GetInt32());
        Assert.Equal(["giant-slayer", "zone-tax"], list.GetProperty("rules").EnumerateArray().Select(rule => rule.GetProperty("id").GetString()));
        Assert.Equal("change_rule_giant_slayer", list.GetProperty("tools")[0].GetProperty("change").GetString());
        Assert.Contains("Kill", options.GetProperty("options").GetProperty("triggers").EnumerateArray().Select(trigger => trigger.GetProperty("name").GetString()));
        Assert.Equal("giant-slayer", options.GetProperty("exampleRule").GetProperty("id").GetString());
        Assert.True(fine.GetProperty("valid").GetBoolean());
        Assert.False(bad.GetProperty("valid").GetBoolean());
        var problems = bad.GetProperty("problems").EnumerateArray().Select(problem => problem.GetString()!).ToList();
        Assert.Contains(problems, problem => problem.StartsWith("chance: ", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.StartsWith("when: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EvaluateRuleExpression_GivesTheValue_OrTheProblems_ToAReadKey()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var fires = Json(await reader.CallToolAsync("evaluate_rule_expression",
            Args(("trigger", "kill"), ("expression", "otherMass >= 2 * mass"), ("inputs", new Dictionary<string, object?> { ["otherMass"] = 400, ["mass"] = 150 }))));
        var refused = Json(await reader.CallToolAsync("evaluate_rule_expression", Args(("trigger", "Eat"), ("expression", "otherMass"))));

        Assert.Equal(1, fires.GetProperty("value").GetDouble());
        Assert.StartsWith("expression: ", refused.GetProperty("problems")[0].GetString());
        Assert.False(refused.TryGetProperty("value", out _));
    }

    [Fact]
    public async Task AReadKey_SendingThousandsOfEffectsOrInputs_IsRefusedForTheSize_BeforeAnythingIsChecked()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);
        var rule = Written(RuleMechanicSamples.GiantSlayer());
        rule["effects"] = Enumerable.Repeat(new Dictionary<string, object?> { ["effect"] = "GiveMass", ["amount"] = "1 / 0" }, 5000).ToList();
        var inputs = Enumerable.Range(0, 5000).ToDictionary(index => $"x{index}", index => (object?)index);

        var check = await reader.CallToolAsync("check_rule_mechanic", Args(("rule", rule)));
        var evaluate = Json(await reader.CallToolAsync("evaluate_rule_expression", Args(("trigger", "Eat"), ("expression", "mass"), ("inputs", inputs))));

        Assert.True(check.IsError);
        Assert.Contains($"{RuleMechanicLimits.MinEffects} to {RuleMechanicLimits.MaxEffects} effects", McpTestHost.TextOf(check));
        Assert.StartsWith("inputs: ", Assert.Single(evaluate.GetProperty("problems").EnumerateArray()).GetString());
    }

    [Fact]
    public void AChecked_RuleWithTooManyEffects_OrAListTooLong_IsOneProblem()
    {
        var store = new GameplayConfigStore();
        var rules = new RuleMechanicsAdmin(store);
        store.Update(store.Current.Config with
        {
            RuleMechanics = Enumerable.Range(0, RuleMechanicLimits.MaxRules).Select(index => RuleMechanicSamples.GiantSlayer() with { Id = $"rule-{index}" }).ToList(),
        });
        var tooMany = RuleMechanicSamples.GiantSlayer() with { Effects = Enumerable.Repeat(RuleMechanicSamples.GiantSlayer().Effects[0], 5000).ToList() };

        var listTooLong = rules.Check(RuleMechanicSamples.GiantSlayer() with { Id = "one-more" });
        store.Update(store.Current.Config with { RuleMechanics = [] });
        var effects = rules.Check(tooMany);
        var (_, inputs) = rules.Evaluate("Eat", "mass", Enumerable.Range(0, 5000).Select(index => new KeyValuePair<string, JsonElement>($"x{index}", JsonSerializer.SerializeToElement(index))));

        Assert.Contains("at most 30", Assert.Single(listTooLong));
        Assert.StartsWith("effects: ", Assert.Single(effects));
        Assert.StartsWith("inputs: ", Assert.Single(inputs));
    }

    [Fact]
    public async Task AFieldARuleDoesNotHave_IsRefused_NotIgnored()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        var rule = Written(RuleMechanicSamples.GiantSlayer());
        rule["damage"] = 5;

        var check = await admin.CallToolAsync("check_rule_mechanic", Args(("rule", rule)));
        var save = await admin.CallToolAsync("save_rule_mechanic", Args(("rule", rule)));

        Assert.True(check.IsError);
        Assert.Contains("'damage'", McpTestHost.TextOf(check));
        Assert.True(save.IsError);
        Assert.Empty(host.Store.Current.Config.RuleMechanics);
    }

    // The writes take two calls

    [Fact]
    public async Task Save_TakesTwoCalls_TheFirstChangesNothing_TheSecondSaves_AndTheChangeIsLogged()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        var revision = host.Store.Current.Revision;

        var proposed = Json(await admin.CallToolAsync("save_rule_mechanic", Args(("rule", Written(RuleMechanicSamples.GiantSlayer(), withVersion: false)))));
        Assert.Equal(revision, host.Store.Current.Revision);
        Assert.Equal("needs_confirmation", proposed.GetProperty("status").GetString());
        Assert.StartsWith("New rule mechanic 'Giant slayer' (id giant-slayer), status Trial", Lines(proposed).First());

        var applied = await admin.CallToolAsync("save_rule_mechanic",
            Args(("rule", Written(RuleMechanicSamples.GiantSlayer(), withVersion: false)), ("confirm", proposed.GetProperty("confirmToken").GetString())));

        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        Assert.Equal("applied", Json(applied).GetProperty("status").GetString());
        Assert.Equal(1, Json(applied).GetProperty("rule").GetProperty("version").GetInt32());
        Assert.Equal("giant-slayer", Assert.Single(host.Store.Current.Config.RuleMechanics).Id);
        var entry = host.Services.GetRequiredService<McpChangeLog>().Page(0, 10, withAdminPage: false).Items.Single();
        Assert.Equal(("mcp", "admin-1", "save_rule_mechanic", "applied"), (entry.KeyLevel, entry.KeyLabel, entry.Tool, entry.Outcome));
    }

    [Fact]
    public async Task Save_AReplacement_SaysEachChange_AndAStaleVersion_IsRefused()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer() with { Version = 4 });
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);

        var stale = await admin.CallToolAsync("save_rule_mechanic", Args(("rule", Written(RuleMechanicSamples.GiantSlayer() with { Version = 3, CooldownSeconds = 5 }))));
        var (plan, applied) = await TwoCallsAsync(admin, "save_rule_mechanic", Args(("rule", Written(RuleMechanicSamples.GiantSlayer() with { Version = 4, CooldownSeconds = 5 }))));

        Assert.True(stale.IsError);
        Assert.Contains("version 4", McpTestHost.TextOf(stale));
        Assert.Equal(["Rule 'giant-slayer': cooldownSeconds from 10 to 5."], Lines(plan));
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        var stored = Assert.Single(host.Store.Current.Config.RuleMechanics);
        Assert.Equal((5, 5.0), (stored.Version, stored.CooldownSeconds));
    }

    [Fact]
    public async Task SetStatus_Live_IsForAnyAdminKey_AndDelete_TakesTwoCalls()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);

        var (livePlan, live) = await TwoCallsAsync(admin, "set_rule_mechanic_status", Args(("id", "giant-slayer"), ("status", "live")));
        Assert.True(live.IsError is not true, McpTestHost.TextOf(live));
        Assert.Equal("Rule 'giant-slayer': status from Trial to Live.", Lines(livePlan).First());
        Assert.Equal((RuleMechanicStatus.Live, 2), (host.Store.Current.Config.RuleMechanics[0].Status, host.Store.Current.Config.RuleMechanics[0].Version));

        var (deletePlan, deleted) = await TwoCallsAsync(admin, "delete_rule_mechanic", Args(("id", "giant-slayer")));
        Assert.True(deleted.IsError is not true, McpTestHost.TextOf(deleted));
        Assert.StartsWith("Delete rule mechanic 'Giant slayer'", Lines(deletePlan).First());
        Assert.Empty(host.Store.Current.Config.RuleMechanics);

        var missing = await admin.CallToolAsync("delete_rule_mechanic", Args(("id", "giant-slayer")));
        Assert.True(missing.IsError);
        Assert.Contains("There is no rule mechanic 'giant-slayer'", McpTestHost.TextOf(missing));
    }

    [Fact]
    public async Task AConfirm_AfterTheConfigChanged_AppliesNothing_AndIsLoggedAsRefused()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        Store(host, RuleMechanicSamples.GiantSlayer());
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        var arguments = Args(("id", "giant-slayer"), ("status", "off"));
        var plan = Json(await admin.CallToolAsync("set_rule_mechanic_status", arguments));

        host.Store.Update(host.Store.Current.Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 3 } });
        var applied = await admin.CallToolAsync("set_rule_mechanic_status", new Dictionary<string, object?>(arguments) { ["confirm"] = plan.GetProperty("confirmToken").GetString() });

        Assert.True(applied.IsError);
        Assert.Contains("changed since this change was proposed", McpTestHost.TextOf(applied));
        Assert.Equal(RuleMechanicStatus.Trial, host.Store.Current.Config.RuleMechanics[0].Status);
        var entry = host.Services.GetRequiredService<McpChangeLog>().Page(0, 10, withAdminPage: false).Items.Single();
        Assert.Equal(("set_rule_mechanic_status", "refused"), (entry.Tool, entry.Outcome));
    }

    [Fact]
    public async Task TheReadKey_NeverListsNorCallsTheWriteTools()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var names = (await reader.ListToolsAsync()).Select(tool => tool.Name).ToHashSet();
        var save = await reader.CallToolAsync("save_rule_mechanic", Args(("rule", Written(RuleMechanicSamples.ZoneTax()))));
        var status = await reader.CallToolAsync("set_rule_mechanic_status", Args(("id", "giant-slayer"), ("status", "off")));

        Assert.Contains("rule_mechanics", names);
        Assert.Contains("check_rule_mechanic", names);
        Assert.DoesNotContain(names, name => name is "save_rule_mechanic" or "set_rule_mechanic_status" or "delete_rule_mechanic" || name.StartsWith("change_rule_", StringComparison.Ordinal));
        Assert.Equal(McpResults.NeedsAdmin, McpTestHost.TextOf(save));
        Assert.Equal(McpResults.NeedsAdmin, McpTestHost.TextOf(status));
        Assert.Equal(RuleMechanicStatus.Trial, Assert.Single(host.Store.Current.Config.RuleMechanics).Status);
    }
}
