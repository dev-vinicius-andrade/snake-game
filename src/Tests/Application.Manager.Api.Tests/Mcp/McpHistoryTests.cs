using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Library.Commons.Api.Entities.Requests.Room;
using Library.Commons.Game.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The history of MCP changes (docs/MCP.md): every write that reaches its second call is recorded by the one service the two write helpers share.</summary>
public sealed class McpHistoryTests
{
    private const string BaseUrl = "http://game-1.internal:8080";
    private static readonly CustomEventActor Owner = new(IsOwner: true);

    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(ModelContextProtocol.Protocol.CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private static McpChangeLog History(McpTestHost host) => host.Services.GetRequiredService<McpChangeLog>();

    private static async Task<string> TwoCallsAsync(McpClient client, string tool, Dictionary<string, object?> arguments, List<string>? tokens = null)
    {
        var proposed = await client.CallToolAsync(tool, arguments);
        Assert.True(proposed.IsError is not true, $"{tool}: {McpTestHost.TextOf(proposed)}");
        var token = Json(proposed).GetProperty("confirmToken").GetString()!;
        tokens?.Add(token);
        var applied = await client.CallToolAsync(tool, new Dictionary<string, object?>(arguments) { ["confirm"] = token });
        return McpTestHost.TextOf(applied);
    }

    private static CustomEventDefinition Rush() => new()
    {
        Id = "gold-rush", Status = CustomEventStatus.Trial, NameEn = "Gold rush", Radius = 400, DurationSeconds = 40, TextEn = "{n}: gold falls on the circle, {s}s",
        Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 12, ValueFactor = 4 }],
    };

    [Fact]
    public async Task AnAppliedWrite_IsKept_WithTheKeyLabel_TheSummaryTheOutcomeAndTheRevisions()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var before = host.Store.Current.Revision;
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await TwoCallsAsync(client, "change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 6 })));

        var entry = Assert.Single(History(host).Page(0, 10).Items);
        Assert.Equal(("admin", "admin-1", "change_zone", "applied"), (entry.KeyLevel, entry.KeyLabel, entry.Tool, entry.Outcome));
        Assert.Equal("World event 'zone': damageMass from 4 to 6.", entry.Summary);
        Assert.Equal(before, entry.RevisionBefore);
        Assert.Equal(host.Store.Current.Revision, entry.RevisionAfter);
        Assert.Equal(host.Time.GetUtcNow(), entry.At);
    }

    [Fact]
    public async Task TheFirstCallAlone_IsNotRecorded_NorIsAChangeThatIsRefusedThere()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await client.CallToolAsync("change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 6 })));
        await client.CallToolAsync("change_zone", Args(("changes", new Dictionary<string, object> { ["shrinkSeconds"] = 1 })));

        Assert.Equal(0, History(host).Page(0, 10).Total);
    }

    [Fact]
    public async Task AChangeRefusedWhenItWasToBeApplied_IsKeptAsRefused_WithWhy()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var arguments = Args(("changes", new Dictionary<string, object> { ["damageMass"] = 6 }));
        var token = Json(await client.CallToolAsync("change_zone", arguments)).GetProperty("confirmToken").GetString();
        var proposedAt = host.Store.Current.Revision;
        host.Store.Update(host.Store.Current.Config); // the admin page saves in between

        var result = await client.CallToolAsync("change_zone", new Dictionary<string, object?>(arguments) { ["confirm"] = token });

        Assert.True(result.IsError);
        var entry = Assert.Single(History(host).Page(0, 10).Items);
        Assert.Equal("refused", entry.Outcome);
        Assert.Contains("changed since", entry.Reason);
        Assert.Equal(proposedAt, entry.RevisionBefore);
        Assert.Null(entry.RevisionAfter);
        Assert.Equal(4, host.Store.Current.Config.WorldEvents.Zone.DamageMass);
    }

    [Fact]
    public async Task AnEventPutLiveByTheMcpKey_RefusedByTheServiceAtTheSecondCall_IsKeptAsRefused()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var writes = host.Services.GetRequiredService<McpCustomEventWrites>();
        var caller = new McpAccess(McpLevel.Admin, "admin-1");
        var plan = new CustomEventPlan(["Put it live."], (events, _) => Task.FromResult(events.Save(Rush() with { Status = CustomEventStatus.Live }, McpCustomEventWrites.Actor)));
        var proposed = await writes.RunAsync(caller, "save_custom_event", new { id = "x" }, null, _ => plan);

        await writes.RunAsync(caller, "save_custom_event", new { id = "x" }, Json(proposed).GetProperty("confirmToken").GetString(), _ => plan);

        var entry = Assert.Single(History(host).Page(0, 10).Items);
        Assert.Equal(("save_custom_event", "refused", "Put it live."), (entry.Tool, entry.Outcome, entry.Summary));
        Assert.Contains("Only the owner can put an event live", entry.Reason);
    }

    [Fact]
    public async Task TheHistory_SurvivesARestart()
    {
        using var database = new PersistenceTestHost();
        await using (var first = await McpTestHost.StartAsync(database: database.Factory))
        {
            await using var client = await first.ClientAsync(McpTestHost.AdminKey);
            await TwoCallsAsync(client, "change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 6 })));
        }

        await using var second = await McpTestHost.StartAsync(database: database.Factory);

        Assert.Equal("change_zone", Assert.Single(History(second).Page(0, 10).Items).Tool);
    }

    [Fact]
    public async Task WithoutTheTable_TheWriteWorksAsBefore_AndTheLogGetsOneWarning()
    {
        await using var host = await McpTestHost.StartAsync(database: new EmptyDatabaseFactory());
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var first = await TwoCallsAsync(client, "change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 6 })));
        var second = await TwoCallsAsync(client, "change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 7 })));

        Assert.Equal("applied", JsonDocument.Parse(first).RootElement.GetProperty("status").GetString());
        Assert.Equal("applied", JsonDocument.Parse(second).RootElement.GetProperty("status").GetString());
        Assert.Equal(7, host.Store.Current.Config.WorldEvents.Zone.DamageMass);
        Assert.Single(host.Logs.Lines, line => line.Contains("was not recorded in its history"));
        Assert.Equal(2, host.Logs.Lines.Count(line => line.StartsWith("MCP gameplay change")));
    }

    [Fact]
    public async Task WithoutADatabase_TheWriteWorksAsBefore_AndTheLogGetsOneWarning()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await TwoCallsAsync(client, "change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 6 })));
        await TwoCallsAsync(client, "change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 7 })));

        Assert.Equal(7, host.Store.Current.Config.WorldEvents.Zone.DamageMass);
        Assert.Single(host.Logs.Lines, line => line.Contains("was not recorded in its history"));
        Assert.False(History(host).Page(0, 10).Stored);
    }

    [Fact]
    public async Task EveryWriteTool_IsRecorded_AndNoRowHoldsAKeyATokenAHashOrAPrivateRoom()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new Application.Manager.Api.Persistence.EfAchievementCatalog(database.Factory, TimeProvider.System),
            cosmetics: new Application.Manager.Api.Persistence.EfCosmeticCatalog(database.Factory, TimeProvider.System),
            configure: services => services.AddSingleton<IGameStylesSource>(new Styles.MemoryGameStylesSource().Add(Styles.GameStyleTestFiles.Entry("four",
                new Dictionary<string, object> { ["snakeRules.shotCostMass"] = 4 }))));
        var privateRoom = SeedPrivateRoom(host);
        host.Services.GetRequiredService<CustomEventsAdmin>().Save(Rush(), Owner);
        var prize = host.Store.Current.Config.Prize.Definitions().First().Id;
        var perk = host.Store.Current.Config.Perks.Perks.First().Id;
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var tokens = new List<string>();
        var recipe = new Dictionary<string, object?> { ["id"] = "second-event", ["nameEn"] = "Second", ["effects"] = new[] { new Dictionary<string, object?> { ["block"] = "FoodRain" } } };
        var calls = new List<(string Tool, Dictionary<string, object?> Arguments)>
        {
            ("change_world_event", Args(("kind", "lightning"), ("changes", new Dictionary<string, object> { ["minIntervalSeconds"] = 61 }))),
            ("switch_world_event", Args(("kind", "meteors"), ("on", false))),
            ("change_zone", Args(("changes", new Dictionary<string, object> { ["damageMass"] = 6 }))),
            ("change_vault", Args(("changes", new Dictionary<string, object> { ["potMass"] = 61 }))),
            ("change_turret", Args(("changes", new Dictionary<string, object> { ["hitPoints"] = 61 }))),
            ("change_bounty", Args(("changes", new Dictionary<string, object> { ["enabled"] = false }))),
            ("change_prize", Args(("prizeId", prize), ("changes", new Dictionary<string, object> { ["spawnIntervalSeconds"] = 61 }))),
            ("switch_prizes", Args(("on", !host.Store.Current.Config.Prize.Enabled))),
            ("change_private_rooms", Args(("changes", new Dictionary<string, object> { ["maxPrivateRoomMinutes"] = 61 }))),
            ("change_perk", Args(("perkId", perk), ("changes", new Dictionary<string, object> { ["enabled"] = false }))),
            ("change_perk_options", Args(("changes", new Dictionary<string, object> { ["killFoodsCredit"] = 4 }))),
            ("add_perk", Args(("perkId", "mcp-perk"), ("name", "Mcp perk"), ("effects", new[] { new Dictionary<string, object?> { ["effect"] = "Magnet", ["amount"] = 40 } }))),
            ("remove_perk", Args(("perkId", "mcp-perk"))),
            ("add_prize", Args(("prizeId", "mcp-prize"), ("name", "Mcp prize"))),
            ("remove_prize", Args(("prizeId", "mcp-prize"))),
            ("save_reward", Args(("rewardId", "my-reward"), ("name", "My reward"), ("settings", new Dictionary<string, object> { ["extraLives"] = 1 }))),
            ("remove_reward", Args(("rewardId", "my-reward"))),
            ("save_custom_event", Args(("recipe", recipe))),
            ("save_achievement", Args(("id", "double-up"), ("icon", "game-icons:trophy"), ("scope", "oneLife"), ("nameEn", "Double up"), ("descriptionEn", "Eat 100 fruits and kill 4 snakes in one life."),
                ("conditions", new[] { new Dictionary<string, object?> { ["stat"] = "foods", ["threshold"] = 100 }, new Dictionary<string, object?> { ["stat"] = "kills", ["threshold"] = 4 } }))),
            ("save_cosmetic", Args(("id", "eat-test"), ("kind", "eat"), ("price", 40), ("style", "coin"), ("nameEn", "Test coin"), ("namePt", "Moeda de teste"))),
            ("start_custom_event", Args(("id", "gold-rush"), ("room", privateRoom.ToString()))),
            ("set_custom_event_status", Args(("id", "gold-rush"), ("status", "off"))),
            ("delete_custom_event", Args(("id", "gold-rush"))),
            ("change_game_settings", Args(("changes", new[] { new Dictionary<string, object?> { ["key"] = "snakeRules.shotCostMass", ["value"] = 3 } }))),
            ("save_game_preset", Args(("name", "three"))),
            ("reset_game_settings", Args(("keys", new[] { "snakeRules.shotCostMass" }))),
            ("apply_game_preset", Args(("name", "three"))),
            ("import_game_settings", Args(("settings", new { version = 1, values = new Dictionary<string, object> { ["massDamage.bodyShare"] = 0.1 } }))),
            ("delete_game_preset", Args(("name", "three"))),
            ("apply_game_style", Args(("id", "four"))),
            ("save_rule_mechanic", Args(("rule", McpRuleMechanicTests.Written(RuleMechanicSamples.GiantSlayer())))),
            ("set_rule_mechanic_status", Args(("id", "giant-slayer"), ("status", "live"))),
            ("delete_rule_mechanic", Args(("id", "giant-slayer"))),
        };

        foreach (var (tool, arguments) in calls) await TwoCallsAsync(client, tool, arguments, tokens);

        // every write tool that takes two calls is in the table above: a new one must be added to it, so the history is proved for it too
        var oneCall = new[] { "check_custom_event", "refresh_game_styles" };
        Assert.Equal(McpToolGate.WriteToolNames.Except(oneCall).Order(StringComparer.Ordinal), calls.Select(call => call.Tool).Distinct().Order(StringComparer.Ordinal));
        var page = History(host).Page(0, McpChangeLog.MaxPage);
        Assert.Equal(calls.Count, page.Total);
        Assert.Equal(calls.Select(call => call.Tool).Order(StringComparer.Ordinal), page.Items.Select(entry => entry.Tool).Order(StringComparer.Ordinal));
        Assert.All(page.Items, entry =>
        {
            Assert.Equal("admin-1", entry.KeyLabel);
            Assert.False(string.IsNullOrWhiteSpace(entry.Summary), entry.Tool);
        });
        var everything = JsonSerializer.Serialize(page, McpResults.Json);
        var keys = new[] { McpTestHost.ReadKey, McpTestHost.AdminKey, McpTestHost.SiteAdminKey };
        var secrets = keys.Concat(tokens).Concat(keys.SelectMany(key =>
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
            return new[] { Convert.ToHexString(hash), Convert.ToHexString(hash).ToLowerInvariant(), Convert.ToBase64String(hash) };
        })).Concat(["Vini's room", "QWE234"]);
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, everything, StringComparison.OrdinalIgnoreCase));
        Assert.Contains("a private room", page.Items.Single(entry => entry.Tool == "start_custom_event").Summary);
        Assert.DoesNotContain(host.Logs.Lines, line => line.Contains("Vini's room") || line.Contains("QWE234"));
    }

    private static Guid SeedPrivateRoom(McpTestHost host)
    {
        var id = Guid.NewGuid();
        host.Services.GetRequiredService<RoomRegistry>().Update(new RoomHeartbeatRequest
        {
            GameServerUrl = BaseUrl + "/game", BaseUrl = BaseUrl,
            Rooms =
            [
                new RoomSummary { Id = id, Code = "QWE234", Name = "Vini's room", IsPrivate = true, Players = 2, Snakes = 2, MaxPlayers = 4, CreatedAt = host.Time.GetUtcNow() },
            ],
        });
        return id;
    }

    /// <summary>A database without tables: the migration was not applied.</summary>
    private sealed class EmptyDatabaseFactory : IDbContextFactory<SnakeDbContext>
    {
        private readonly Microsoft.Data.Sqlite.SqliteConnection _keeper;
        private readonly DbContextOptions<SnakeDbContext> _options;

        public EmptyDatabaseFactory()
        {
            var connectionString = $"Data Source=file:empty-{Guid.NewGuid():N}?mode=memory&cache=shared";
            _keeper = new Microsoft.Data.Sqlite.SqliteConnection(connectionString);
            _keeper.Open();
            _options = new DbContextOptionsBuilder<SnakeDbContext>().UseSqlite(connectionString).Options;
        }

        public SnakeDbContext CreateDbContext() => new(_options);
    }
}
