using System.Text.Json;
using System.Text.RegularExpressions;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Mcp.Generated;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// The generated tools of the MCP server (docs/MCP.md, "Generated tools"; docs/research/CONFIG_ENGINE.md, 2.5, decision 6): a pair per settings category,
/// served next to the attribute tools, gated the same way, going through the same service as <c>change_game_settings</c>.
/// </summary>
public sealed partial class McpGeneratedToolsTests
{
    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    /// <summary>The category as the tools name it, worked out here on its own: lower case, other characters one underscore.</summary>
    internal static string Snake(string category) => NotAlphanumeric().Replace(category.ToLowerInvariant(), "_").Trim('_');

    /// <summary>The names of every generated tool a key that is not the owner's may see, read tools first.</summary>
    internal static (string[] Read, string[] Write) GeneratedNames()
    {
        var categories = GameSettings.Schema.Where(setting => !setting.OwnerOnly).Select(setting => setting.Category).Distinct().ToList();
        return (categories.Select(category => "rules_" + Snake(category)).ToArray(), categories.Select(category => "change_rules_" + Snake(category)).ToArray());
    }

    private static string CategoryOf(string key) => GameSettings.Schema.Single(setting => setting.Key == key).Category;

    private static string Property(string key) => key[(key.IndexOf('.') + 1)..];

    // Every category has its pair

    [Fact]
    public async Task EveryCategory_HasItsPair_WithValidNames_AndTheReadKeySeesOnlyTheReadOnes()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var adminTools = (await admin.ListToolsAsync()).ToDictionary(tool => tool.Name);
        var readerTools = (await reader.ListToolsAsync()).Select(tool => tool.Name).ToHashSet();

        var (read, write) = GeneratedNames();
        Assert.NotEmpty(read);
        Assert.All(read.Concat(write), name =>
        {
            Assert.True(adminTools.ContainsKey(name), name);
            Assert.Matches("^[a-zA-Z0-9_-]{1,64}$", name);
        });
        Assert.All(read, name => Assert.Contains(name, readerTools));
        Assert.All(write, name => Assert.DoesNotContain(name, readerTools));
        Assert.All(read, name => Assert.True(adminTools[name].ProtocolTool.Annotations?.ReadOnlyHint));
        Assert.All(write, name => Assert.Contains("two calls", adminTools[name].Description, StringComparison.OrdinalIgnoreCase));
        Assert.Contains("rules_shots", read);
    }

    [Fact]
    public void ACategoryName_IsSnakeCase()
    {
        Assert.Equal("kept_lives", GameSettingsToolSource.SnakeCase("Kept lives"));
        Assert.Equal("rooms_and_map", GameSettingsToolSource.SnakeCase("Rooms and map"));
        Assert.Equal("shots", GameSettingsToolSource.SnakeCase("Shots"));
        Assert.All(SettingCategories.All, category => Assert.True(McpGeneratedTools.IsValidName("change_rules_" + GameSettingsToolSource.SnakeCase(category))));
    }

    // The arguments match the schema

    [Fact]
    public async Task TheArgumentsOfEveryChangeTool_MatchTheSchema()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        var tools = (await admin.ListToolsAsync()).ToDictionary(tool => tool.Name);

        foreach (var group in GameSettings.Schema.Where(setting => !setting.OwnerOnly).GroupBy(setting => setting.Category))
        {
            var schema = tools["change_rules_" + Snake(group.Key)].ProtocolTool.InputSchema;
            var properties = schema.GetProperty("properties").EnumerateObject().ToDictionary(property => property.Name, property => property.Value);
            var arguments = GameSettingsToolSource.ArgumentsOf(group);
            Assert.Equal(group.Select(setting => arguments[setting.Key]).Append("confirm"), properties.Keys);
            Assert.False(schema.TryGetProperty("required", out var required) && required.GetArrayLength() > 0, group.Key);
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
            foreach (var setting in group)
            {
                var argument = properties[arguments[setting.Key]];
                // named as the key's property, unless two settings of the category share it
                Assert.EndsWith(Property(setting.Key), arguments[setting.Key], StringComparison.OrdinalIgnoreCase);
                var type = setting.Type switch { SettingTypes.Integer => "integer", SettingTypes.Boolean => "boolean", SettingTypes.Formula => "string", _ => "number" };
                Assert.Equal(type, argument.GetProperty("type").GetString());
                if (setting.Type is SettingTypes.Number or SettingTypes.Integer)
                {
                    if (setting.Min is { } min) Assert.Equal(min, argument.GetProperty("minimum").GetDouble());
                    if (setting.Max is { } max) Assert.Equal(max, argument.GetProperty("maximum").GetDouble());
                }
                Assert.Contains(setting.Key, argument.GetProperty("description").GetString());
            }
            var readSchema = tools["rules_" + Snake(group.Key)].ProtocolTool.InputSchema;
            Assert.Empty(readSchema.GetProperty("properties").EnumerateObject());
        }
    }

    [Fact]
    public void TwoSettingsOfACategory_WithTheSameProperty_GetTheirGroupInFront()
    {
        var one = GameSettings.Schema.First(setting => setting.Type == SettingTypes.Number);
        var settings = new[] { one, one with { Key = "otherGroup." + Property(one.Key) }, one with { Key = "someGroup.confirm" } };

        var arguments = GameSettingsToolSource.ArgumentsOf(settings);

        var capitalized = char.ToUpperInvariant(Property(one.Key)[0]) + Property(one.Key)[1..];
        Assert.Equal(one.Key[..one.Key.IndexOf('.')] + capitalized, arguments[one.Key]);
        Assert.Equal("otherGroup" + capitalized, arguments[settings[1].Key]);
        Assert.Equal("someGroupConfirm", arguments["someGroup.confirm"]);
        Assert.Equal(3, arguments.Values.Distinct().Count());
    }

    // The read tool

    [Fact]
    public async Task TheReadTool_GivesEachSettingsArgument_Value_Default_Range_AndFormulaInputs()
    {
        await using var host = await McpTestHost.StartAsync();
        host.Store.Update(host.Store.Current.Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 3 } });
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);
        var tool = "rules_" + Snake(CategoryOf("snakeRules.shotCostMass"));

        var answer = Json(await reader.CallToolAsync(tool, Args()));

        Assert.Equal(host.Store.Current.Revision, answer.GetProperty("revision").GetString());
        var rows = answer.GetProperty("settings").EnumerateArray().ToDictionary(row => row.GetProperty("key").GetString()!);
        Assert.Equal(GameSettings.Schema.Where(setting => setting.Category == CategoryOf("snakeRules.shotCostMass")).Select(setting => setting.Key).Order(), rows.Keys.Order());
        var cost = rows["snakeRules.shotCostMass"];
        Assert.Equal(("shotCostMass", 3.0, 1.0, true), (cost.GetProperty("argument").GetString(), cost.GetProperty("value").GetDouble(), cost.GetProperty("default").GetDouble(),
            cost.GetProperty("changed").GetBoolean()));
        Assert.True(cost.TryGetProperty("min", out _));
        if (rows.TryGetValue("snakeRules.shotCostFormula", out var formula))
        {
            Assert.Equal("formula", formula.GetProperty("type").GetString());
            Assert.Equal("mass", formula.GetProperty("inputs").EnumerateArray().Single().GetProperty("name").GetString());
            Assert.False(formula.GetProperty("changed").GetBoolean());
        }
    }

    /// <summary>The rules that were constants of the services (docs/GAME_SETTINGS.md, "Magic numbers") are listed by their category's read tool, for a read key.</summary>
    [Theory]
    [InlineData("rules_world_events", "worldEventTuning.mazeWallHitCooldownMilliseconds", 500)]
    [InlineData("rules_world_events", "worldEventTuning.mazeEdgeMarginHeads", 4)]
    [InlineData("rules_world_events", "worldEventTuning.mazeHeadClearanceHeads", 2)]
    [InlineData("rules_food", "snakeRules.wholeSnakeLeastPellets", 3)]
    [InlineData("rules_survival", "survival.maxPlayers", 4)]
    public async Task TheReadToolOfItsCategory_ListsASettingThatWasAConstant(string tool, string key, double value)
    {
        await using var host = await McpTestHost.StartAsync();
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var rows = Json(await reader.CallToolAsync(tool, Args())).GetProperty("settings").EnumerateArray().ToDictionary(row => row.GetProperty("key").GetString()!);

        Assert.Equal(tool, "rules_" + Snake(CategoryOf(key)));
        Assert.Equal(value, rows[key].GetProperty("value").GetDouble());
        Assert.Equal(value, rows[key].GetProperty("default").GetDouble());
    }

    // A change through a generated tool is the same change as through change_game_settings

    [Fact]
    public async Task AChangeThroughAGeneratedTool_EqualsTheSameChangeThroughChangeGameSettings()
    {
        const string formula = "max(shotCostMass, floor(mass * 0.01))";
        var category = CategoryOf("snakeRules.shotCostMass");
        var formulaToo = CategoryOf("snakeRules.shotCostFormula") == category;
        using var databaseA = new PersistenceTestHost();
        using var databaseB = new PersistenceTestHost();
        await using var generated = await McpTestHost.StartAsync(database: databaseA.Factory);
        await using var generic = await McpTestHost.StartAsync(database: databaseB.Factory);
        await using var generatedClient = await generated.ClientAsync(McpTestHost.AdminKey);
        await using var genericClient = await generic.ClientAsync(McpTestHost.AdminKey);
        var typed = formulaToo ? Args(("shotCostMass", 2), ("shotCostFormula", formula)) : Args(("shotCostMass", 2));
        var changes = new List<object> { new Dictionary<string, object?> { ["key"] = "snakeRules.shotCostMass", ["value"] = 2 } };
        if (formulaToo) changes.Add(new Dictionary<string, object?> { ["key"] = "snakeRules.shotCostFormula", ["value"] = formula });
        var keyed = Args(("changes", changes));

        var (generatedPlan, generatedApplied) = await TwoCallsAsync(generatedClient, "change_rules_" + Snake(category), typed);
        var (genericPlan, genericApplied) = await TwoCallsAsync(genericClient, "change_game_settings", keyed);

        Assert.Equal(Lines(genericPlan), Lines(generatedPlan));
        Assert.Equal(Lines(genericApplied), Lines(generatedApplied));
        Assert.Equal(GameSettings.Read(generic.Store.Current.Config), GameSettings.Read(generated.Store.Current.Config));
        Assert.Equal(2, generated.Store.Current.Config.SnakeRules.ShotCostMass);
        if (formulaToo) Assert.Equal(formula, generated.Store.Current.Config.SnakeRules.ShotCostFormula);
        var entry = generated.Services.GetRequiredService<McpChangeLog>().Page(0, 10, withAdminPage: false).Items.Single();
        Assert.Equal(("mcp", "admin-1", "change_rules_" + Snake(category), "applied"), (entry.KeyLevel, entry.KeyLabel, entry.Tool, entry.Outcome));
    }

    private static IEnumerable<string?> Lines(JsonElement answer) => answer.GetProperty("summary").EnumerateArray().Select(line => line.GetString());

    private static async Task<(JsonElement Plan, JsonElement Applied)> TwoCallsAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var proposed = await client.CallToolAsync(tool, arguments);
        Assert.True(proposed.IsError is not true, McpTestHost.TextOf(proposed));
        var plan = Json(proposed);
        Assert.Equal("needs_confirmation", plan.GetProperty("status").GetString());
        var applied = await client.CallToolAsync(tool, new Dictionary<string, object?>(arguments) { ["confirm"] = plan.GetProperty("confirmToken").GetString() });
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        return (plan, Json(applied));
    }

    [Fact]
    public async Task TheGeneratedChange_TakesTwoCalls_TheFirstChangesNothing_AndATokenOfChangeGameSettingsDoesNotWork()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var tool = "change_rules_" + Snake(CategoryOf("snakeRules.shotCostMass"));
        var revision = host.Store.Current.Revision;
        var genericToken = Json(await client.CallToolAsync("change_game_settings",
            Args(("changes", new[] { new Dictionary<string, object?> { ["key"] = "snakeRules.shotCostMass", ["value"] = 2 } })))).GetProperty("confirmToken").GetString();

        var plan = Json(await client.CallToolAsync(tool, Args(("shotCostMass", 2))));
        var withOtherToken = await client.CallToolAsync(tool, Args(("shotCostMass", 2), ("confirm", genericToken)));

        Assert.Equal(["snakeRules.shotCostMass: from 1 to 2."], Lines(plan));
        Assert.Equal(revision, host.Store.Current.Revision);
        Assert.True(withOtherToken.IsError);
        Assert.Equal(1, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public async Task AValueOutOfRange_OrOfTheWrongKind_IsRefusedWithItsKey_AsChangeGameSettingsRefusesIt()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var tool = "change_rules_" + Snake(CategoryOf("snakeRules.shotCooldownMilliseconds"));

        var outOfRange = await client.CallToolAsync(tool, Args(("shotCooldownMilliseconds", 1)));
        var fraction = await client.CallToolAsync(tool, Args(("shotCooldownMilliseconds", 250.5)));

        Assert.True(outOfRange.IsError);
        Assert.Contains("snakeRules.shotCooldownMilliseconds", McpTestHost.TextOf(outOfRange));
        Assert.True(fraction.IsError);
        Assert.Contains("snakeRules.shotCooldownMilliseconds", McpTestHost.TextOf(fraction));
        Assert.Equal(250, host.Store.Current.Config.SnakeRules.ShotCooldownMilliseconds);
    }

    [Fact]
    public async Task AnUnknownArgument_IsRefused_AndNothingChanges()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);
        var category = Snake(CategoryOf("snakeRules.shotCostMass"));
        var revision = host.Store.Current.Revision;

        var change = await admin.CallToolAsync("change_rules_" + category, Args(("shotCostMass", 2), ("bodyShare", 0.1)));
        var key = await admin.CallToolAsync("change_rules_" + category, Args(("snakeRules.shotCostMass", 2)));
        var read = await reader.CallToolAsync("rules_" + category, Args(("nope", 1)));

        Assert.True(change.IsError);
        Assert.Contains("'bodyShare'", McpTestHost.TextOf(change));
        Assert.Contains("shotCostMass", McpTestHost.TextOf(change));
        Assert.True(key.IsError);
        Assert.True(read.IsError);
        Assert.Contains("'nope'", McpTestHost.TextOf(read));
        Assert.Equal(revision, host.Store.Current.Revision);
    }

    [Fact]
    public async Task TheReadKey_CannotCallAGeneratedWriteTool()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var result = await reader.CallToolAsync("change_rules_" + Snake(CategoryOf("snakeRules.shotCostMass")), Args(("shotCostMass", 2)));

        Assert.True(result.IsError);
        Assert.Equal(McpResults.NeedsAdmin, McpTestHost.TextOf(result));
        Assert.Equal(1, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    // Owner only

    /// <summary>The schema with every setting of the last category owner only, and one setting of another category too.</summary>
    private static (List<SettingDescriptor> Schema, string HiddenCategory, SettingDescriptor HiddenSetting) OwnerOnlySchema()
    {
        var categories = GameSettings.Schema.Select(setting => setting.Category).Distinct().ToList();
        var hiddenCategory = categories[^1];
        var hiddenSetting = GameSettings.Schema.First(setting => setting.Category == categories[0]);
        var schema = GameSettings.Schema.Select(setting => setting.Category == hiddenCategory || setting.Key == hiddenSetting.Key ? setting with { OwnerOnly = true } : setting).ToList();
        return (schema, hiddenCategory, hiddenSetting);
    }

    private static Task<McpTestHost> OwnerOnlyHostAsync(IReadOnlyList<SettingDescriptor> schema)
        => McpTestHost.StartAsync(configure: services => services.AddSingleton<IGameSettingsService>(provider =>
            new GameSettingsService(provider.GetRequiredService<IGameplayConfigStore>(), provider.GetService<McpChangeLog>(), null, schema)));

    [Fact]
    public async Task KeysThatAreNotTheOwners_NeverListAnOwnerOnlyTool_OrArgument_NorCanCallOne()
    {
        var (schema, hiddenCategory, hiddenSetting) = OwnerOnlySchema();
        await using var host = await OwnerOnlyHostAsync(schema);
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var adminTools = await admin.ListToolsAsync();
        var readerTools = await reader.ListToolsAsync();
        var everything = string.Join("\n", adminTools.Concat(readerTools).Where(tool => !McpToolGate.AllToolNames.Contains(tool.Name)).Select(tool => tool.Name + " " + tool.Description + " " + tool.ProtocolTool.InputSchema.GetRawText()));
        var catalog = McpToolCatalog.With(host.Services.GetRequiredService<McpGeneratedTools>());

        Assert.DoesNotContain(adminTools.Concat(readerTools), tool => tool.Name.EndsWith("_" + Snake(hiddenCategory), StringComparison.Ordinal));
        Assert.DoesNotContain(catalog, tool => tool.Name.EndsWith("_" + Snake(hiddenCategory), StringComparison.Ordinal));
        Assert.DoesNotContain(hiddenSetting.Key, everything);
        Assert.All(schema.Where(setting => setting.OwnerOnly), setting => Assert.DoesNotContain(setting.Key, everything));
        Assert.DoesNotContain(Property(hiddenSetting.Key) + "\"", adminTools.Single(tool => tool.Name == "change_rules_" + Snake(hiddenSetting.Category)).ProtocolTool.InputSchema.GetRawText());
        // calling one answers exactly as a name that does not exist
        var hidden = await Assert.ThrowsAsync<McpProtocolException>(() => admin.CallToolAsync("rules_" + Snake(hiddenCategory), Args()).AsTask());
        var madeUp = await Assert.ThrowsAsync<McpProtocolException>(() => admin.CallToolAsync("rules_no_such_category", Args()).AsTask());
        Assert.Equal(madeUp.Message.Replace("rules_no_such_category", "X"), hidden.Message.Replace("rules_" + Snake(hiddenCategory), "X"));
        Assert.Equal(madeUp.ErrorCode, hidden.ErrorCode);
        var hiddenArgument = await admin.CallToolAsync("change_rules_" + Snake(hiddenSetting.Category), Args((Property(hiddenSetting.Key), hiddenSetting.Default)));
        Assert.True(hiddenArgument.IsError);
        var read = McpTestHost.TextOf(await reader.CallToolAsync("rules_" + Snake(hiddenSetting.Category), Args()));
        Assert.DoesNotContain(hiddenSetting.Key, read);
    }

    [Fact]
    public async Task TheOwnersAdminKey_SeesTheOwnerOnlyTools_AndTheOwnersReadKeyDoesNot()
    {
        var (schema, hiddenCategory, hiddenSetting) = OwnerOnlySchema();
        await using var host = await OwnerOnlyHostAsync(schema);
        var registry = host.Services.GetRequiredService<McpGeneratedTools>();
        var owner = new McpAccess(McpLevel.Admin, "owner-1") { IsOwner = true };
        var ownersReadKey = new McpAccess(McpLevel.Read, "owner-read") { IsOwner = true };
        var admin = new McpAccess(McpLevel.Admin, "admin-1");

        var ownerTools = registry.Visible(owner).Select(entry => entry.Tool).ToList();
        var ownersReader = registry.Visible(ownersReadKey).Select(entry => entry.Tool.Name).ToList();
        var adminTools = registry.Visible(admin).Select(entry => entry.Tool.Name).ToList();

        Assert.True(ownerTools.Single(tool => tool.Name == "change_rules_" + Snake(hiddenCategory)).OwnerOnly);
        var mixed = ownerTools.Single(tool => tool.Name == "change_rules_" + Snake(hiddenSetting.Category));
        Assert.False(mixed.OwnerOnly);
        Assert.Contains(Property(hiddenSetting.Key), mixed.InputSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name));
        Assert.DoesNotContain("rules_" + Snake(hiddenCategory), ownersReader);
        Assert.DoesNotContain("change_rules_" + Snake(hiddenCategory), adminTools);
        var read = registry.Visible(owner).Single(entry => entry.Tool.Name == "rules_" + Snake(hiddenCategory));
        var answer = await read.Source.CallAsync(new McpGeneratedCall(read.Tool.Name, new Dictionary<string, JsonElement>(), owner, IsOwner: true), CancellationToken.None);
        Assert.True(answer.IsError is not true, McpTestHost.TextOf(answer));
        Assert.All(schema.Where(setting => setting.Category == hiddenCategory), setting => Assert.Contains(setting.Key, McpTestHost.TextOf(answer)));
    }

    // The list changes with the revision

    [Fact]
    public async Task WhenTheRevisionChanges_TheToolCollectionSaysTheListChanged_AndNotBefore()
    {
        await using var host = await McpTestHost.StartAsync();
        var registry = host.Services.GetRequiredService<McpGeneratedTools>();
        var collection = host.Services.GetRequiredService<McpToolCollection>();
        var watcher = host.Services.GetRequiredService<McpConfigRevisionWatcher>();
        var options = host.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ModelContextProtocol.Server.McpServerOptions>>().Value;
        var raised = 0;
        collection.Changed += (_, _) => Interlocked.Increment(ref raised);
        watcher.Check();

        var unchanged = watcher.Check();
        host.Store.Update(host.Store.Current.Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 4 } });
        var changed = watcher.Check();

        Assert.Same(collection, options.ToolCollection);
        Assert.Contains("change_game_settings", collection.PrimitiveNames);
        Assert.NotNull(registry);
        Assert.False(unchanged);
        Assert.True(changed);
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task OnAServerThatKeepsSessions_AConnectedClientIsToldTheToolListChanged_WhenTheRevisionChanges()
    {
        // The manager's server keeps no session (docs/MCP.md), so this one is made to keep them: then the SDK has a channel to push on.
        await using var host = await McpTestHost.StartAsync(configure: services =>
            services.PostConfigure<ModelContextProtocol.AspNetCore.HttpServerTransportOptions>(options => options.Stateless = false));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var handler = client.RegisterNotificationHandler(NotificationMethods.ToolListChangedNotification, (_, _) =>
        {
            told.TrySetResult();
            return ValueTask.CompletedTask;
        });
        await client.ListToolsAsync();
        var watcher = host.Services.GetRequiredService<McpConfigRevisionWatcher>();
        host.Services.GetRequiredService<McpGeneratedTools>();
        watcher.Check();

        host.Store.Update(host.Store.Current.Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 4 } });
        watcher.Check();

        await told.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Contains("rules_shots", (await client.ListToolsAsync()).Select(tool => tool.Name));
    }

    // The admin page's list

    [Fact]
    public async Task TheCatalog_HasTheGeneratedTools_WithTheirKindLevelAndTwoCalls()
    {
        await using var host = await McpTestHost.StartAsync();

        var catalog = McpToolCatalog.With(host.Services.GetRequiredService<McpGeneratedTools>()).ToDictionary(tool => tool.Name);

        var (read, write) = GeneratedNames();
        Assert.All(read, name => Assert.Equal(("read", "read", false), (catalog[name].Kind, catalog[name].Level, catalog[name].TwoCalls)));
        Assert.All(write, name => Assert.Equal(("write", "admin", true), (catalog[name].Kind, catalog[name].Level, catalog[name].TwoCalls)));
        Assert.Contains(catalog[write[0]].Inputs, input => input.Name == "confirm" && !input.Required);
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotAlphanumeric();
}
