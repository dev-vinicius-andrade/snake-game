using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Mcp.Generated;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Microsoft.Extensions.DependencyInjection;
using static Application.Manager.Api.Tests.Mcp.McpRuleMechanicTests;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// The generated pair of every stored rule mechanic (docs/research/CONFIG_ENGINE.md, 2.5, decision 6): <c>rule_&lt;id&gt;</c> and <c>change_rule_&lt;id&gt;</c>,
/// following the stored rules, gated as every tool, and a typed front over the same plan and service as <c>save_rule_mechanic</c>.
/// </summary>
public sealed class McpRuleMechanicGeneratedToolsTests
{
    private static void Store(McpTestHost host, params RuleMechanicDefinition[] rules)
        => host.Store.Update(host.Store.Current.Config with { RuleMechanics = rules.ToList() });

    [Fact]
    public async Task EveryStoredRule_HasItsPair_WithValidNames_AndTheReadKeySeesOnlyTheRead()
    {
        await using var host = await McpTestHost.StartAsync();
        var longId = new string('a', RuleMechanicLimits.MaxIdLength - 2) + "-z";
        Store(host, RuleMechanicSamples.GiantSlayer(), RuleMechanicSamples.ZoneTax(), RuleMechanicSamples.ZoneTax() with { Id = longId });
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var adminTools = (await admin.ListToolsAsync()).ToDictionary(tool => tool.Name);
        var readerTools = (await reader.ListToolsAsync()).Select(tool => tool.Name).ToHashSet();

        foreach (var id in host.Store.Current.Config.RuleMechanics.Select(rule => rule.Id))
        {
            var (read, write) = ("rule_" + id.Replace('-', '_'), "change_rule_" + id.Replace('-', '_'));
            Assert.True(adminTools.ContainsKey(read), read);
            Assert.True(adminTools.ContainsKey(write), write);
            Assert.Matches("^[a-zA-Z0-9_-]{1,64}$", write);
            Assert.Contains(read, readerTools);
            Assert.DoesNotContain(write, readerTools);
            Assert.True(adminTools[read].ProtocolTool.Annotations?.ReadOnlyHint);
            Assert.Contains("two calls", adminTools[write].Description, StringComparison.OrdinalIgnoreCase);
        }
        var catalog = McpToolCatalog.With(host.Services.GetRequiredService<McpGeneratedTools>()).ToDictionary(tool => tool.Name);
        Assert.Equal(("write", "admin", true), (catalog["change_rule_giant_slayer"].Kind, catalog["change_rule_giant_slayer"].Level, catalog["change_rule_giant_slayer"].TwoCalls));
    }

    [Fact]
    public async Task TheArguments_AreTheRulesConditionPaceStatus_AndEachEffectsNumbers()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer(), RuleMechanicSamples.ZoneTax());
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        var tools = (await admin.ListToolsAsync()).ToDictionary(tool => tool.Name);

        string[] PropertiesOf(string tool) => tools[tool].ProtocolTool.InputSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray();

        Assert.Equal(["when", "chance", "cooldownSeconds", "mostPerLife", "status", "effect1Seconds", "effect1Amount", "confirm"], PropertiesOf("change_rule_giant_slayer"));
        Assert.Equal(["when", "chance", "cooldownSeconds", "mostPerLife", "everySeconds", "status", "effect1Amount", "effect2Count", "effect2Value", "confirm"],
            PropertiesOf("change_rule_zone_tax"));
        var schema = tools["change_rule_giant_slayer"].ProtocolTool.InputSchema;
        Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        Assert.False(schema.TryGetProperty("required", out var required) && required.GetArrayLength() > 0);
        Assert.Equal("integer", schema.GetProperty("properties").GetProperty("mostPerLife").GetProperty("type").GetString());
        Assert.Contains("effects[0].seconds", schema.GetProperty("properties").GetProperty("effect1Seconds").GetProperty("description").GetString());
        Assert.Empty(tools["rule_giant_slayer"].ProtocolTool.InputSchema.GetProperty("properties").EnumerateObject());
        // nothing an administrator typed is in a tool's description
        Assert.DoesNotContain("Giant slayer", tools["rule_giant_slayer"].Description);
        Assert.DoesNotContain("Speed for a big kill", tools["change_rule_giant_slayer"].Description);
    }

    [Fact]
    public async Task TheReadTool_GivesTheRule_AndEachArgumentWithItsFieldAndValue()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var answer = Json(await reader.CallToolAsync("rule_giant_slayer", Args()));

        Assert.Equal("giant-slayer", answer.GetProperty("rule").GetProperty("id").GetString());
        Assert.Equal("change_rule_giant_slayer", answer.GetProperty("changeWith").GetString());
        var seconds = answer.GetProperty("arguments").EnumerateArray().Single(argument => argument.GetProperty("argument").GetString() == "effect1Seconds");
        Assert.Equal(("effects[0].seconds", "3"), (seconds.GetProperty("field").GetString(), seconds.GetProperty("value").GetString()));
    }

    [Fact]
    public async Task APair_AppearsWithItsRule_AndGoesWithIt_AndTheListIsSaidToHaveChanged()
    {
        await using var host = await McpTestHost.StartAsync();
        var registry = host.Services.GetRequiredService<McpGeneratedTools>();
        var source = host.Services.GetServices<IMcpGeneratedToolSource>().OfType<RuleMechanicToolSource>().Single();
        var watcher = host.Services.GetRequiredService<McpConfigRevisionWatcher>();
        var rules = host.Services.GetRequiredService<RuleMechanicsAdmin>();
        var admin = new McpAccess(McpLevel.Admin, "admin-1");
        var raised = 0;
        source.Changed += (_, _) => Interlocked.Increment(ref raised);
        watcher.Check();
        Assert.DoesNotContain(registry.Visible(admin), entry => entry.Tool.Name.StartsWith("change_rule_", StringComparison.Ordinal));

        rules.Save(RuleMechanicSamples.GiantSlayer(), new GameSettingsActor(GameSettingsChannels.Admin, "admin"));
        Assert.Contains(registry.Visible(admin), entry => entry.Tool.Name == "change_rule_giant_slayer");
        watcher.Check();
        Assert.Equal(1, raised);

        // a revision that does not touch the rules says nothing of them
        host.Store.Update(host.Store.Current.Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 3 } });
        watcher.Check();
        Assert.Equal(1, raised);

        rules.Delete("giant-slayer", new GameSettingsActor(GameSettingsChannels.Admin, "admin"));
        watcher.Check();
        Assert.DoesNotContain(registry.Visible(admin), entry => entry.Tool.Name.EndsWith("giant_slayer", StringComparison.Ordinal));
        Assert.Equal(2, raised);
    }

    [Fact]
    public async Task AChangeThroughChangeRule_EqualsTheSameChangeThroughSaveRuleMechanic()
    {
        using var databaseA = new PersistenceTestHost();
        using var databaseB = new PersistenceTestHost();
        await using var generated = await McpTestHost.StartAsync(database: databaseA.Factory);
        await using var generic = await McpTestHost.StartAsync(database: databaseB.Factory);
        Store(generated, RuleMechanicSamples.GiantSlayer());
        Store(generic, RuleMechanicSamples.GiantSlayer());
        await using var generatedClient = await generated.ClientAsync(McpTestHost.AdminKey);
        await using var genericClient = await generic.ClientAsync(McpTestHost.AdminKey);
        var whole = RuleMechanicSamples.GiantSlayer() with
        {
            Status = RuleMechanicStatus.Live, CooldownSeconds = 5, When = "otherMass >= 3 * mass",
            Effects = [RuleMechanicSamples.GiantSlayer().Effects[0] with { Seconds = "4" }],
        };

        var (generatedPlan, generatedApplied) = await TwoCallsAsync(generatedClient, "change_rule_giant_slayer",
            Args(("status", "live"), ("cooldownSeconds", 5), ("when", "otherMass >= 3 * mass"), ("effect1Seconds", 4)));
        var (genericPlan, genericApplied) = await TwoCallsAsync(genericClient, "save_rule_mechanic", Args(("rule", Written(whole))));

        Assert.True(generatedApplied.IsError is not true, McpTestHost.TextOf(generatedApplied));
        Assert.True(genericApplied.IsError is not true, McpTestHost.TextOf(genericApplied));
        Assert.Equal(Lines(genericPlan), Lines(generatedPlan));
        Assert.Equal(Lines(Json(genericApplied)), Lines(Json(generatedApplied)));
        Assert.Equal(JsonSerializer.Serialize(generic.Store.Current.Config.RuleMechanics, GameplayConfig.Json),
            JsonSerializer.Serialize(generated.Store.Current.Config.RuleMechanics, GameplayConfig.Json));
        Assert.Equal(2, generated.Store.Current.Config.RuleMechanics[0].Version);
        var entry = generated.Services.GetRequiredService<McpChangeLog>().Page(0, 10, withAdminPage: false).Items.Single();
        Assert.Equal(("mcp", "admin-1", "change_rule_giant_slayer", "applied"), (entry.KeyLevel, entry.KeyLabel, entry.Tool, entry.Outcome));
    }

    [Fact]
    public async Task AValueOutOfRange_OfTheWrongKind_OrAnUnknownArgument_IsRefused_AndNothingChanges()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        var revision = host.Store.Current.Revision;

        var outOfRange = await admin.CallToolAsync("change_rule_giant_slayer", Args(("effect1Seconds", 500)));
        var wrongKind = await admin.CallToolAsync("change_rule_giant_slayer", Args(("mostPerLife", 2.5)));
        var unknown = await admin.CallToolAsync("change_rule_giant_slayer", Args(("everySeconds", 5)));
        var nothing = await admin.CallToolAsync("change_rule_giant_slayer", Args());

        Assert.True(outOfRange.IsError);
        Assert.Contains("effects[0].seconds: ", McpTestHost.TextOf(outOfRange));
        Assert.True(wrongKind.IsError);
        Assert.Contains("mostPerLife", McpTestHost.TextOf(wrongKind));
        Assert.True(unknown.IsError);
        Assert.Contains("'everySeconds'", McpTestHost.TextOf(unknown));
        Assert.True(nothing.IsError);
        Assert.Equal(revision, host.Store.Current.Revision);
    }

    [Fact]
    public async Task TheReadKey_CannotCallAChangeTool()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var result = await reader.CallToolAsync("change_rule_giant_slayer", Args(("cooldownSeconds", 5)));

        Assert.True(result.IsError);
        Assert.Equal(McpResults.NeedsAdmin, McpTestHost.TextOf(result));
        Assert.Equal(10, host.Store.Current.Config.RuleMechanics[0].CooldownSeconds);
    }
}
