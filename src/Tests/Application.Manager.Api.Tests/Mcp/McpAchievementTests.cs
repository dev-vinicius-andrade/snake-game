using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Tests.Persistence;
using Library.Commons.Game.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The achievement tools of the MCP server (docs/MCP.md, docs/ACHIEVEMENTS.md): conditions and scope in what is read, and the two-call save through the admin page's own rules.</summary>
public sealed class McpAchievementTests
{
    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private static Dictionary<string, object?> Condition(string stat, long threshold) => new() { ["stat"] = stat, ["threshold"] = threshold };

    private static Dictionary<string, object?> DoubleUp(params (string Name, object? Value)[] more)
    {
        var arguments = Args(("id", "double-up"), ("icon", "game-icons:trophy"), ("scope", "oneLife"), ("nameEn", "Double up"), ("descriptionEn", "Eat 100 fruits and kill 4 snakes in one life."),
            ("namePt", "Dobro"), ("descriptionPt", "Coma 100 frutas e derrote 4 cobras em uma vida."), ("tier", "epic"),
            ("conditions", new[] { Condition("foods", 100), Condition("kills", 4) }));
        foreach (var (name, value) in more) arguments[name] = value;
        return arguments;
    }

    private static async Task<JsonElement> ConfirmAsync(McpClient client, Dictionary<string, object?> arguments)
    {
        var proposed = await client.CallToolAsync("save_achievement", arguments);
        Assert.True(proposed.IsError is not true, McpTestHost.TextOf(proposed));
        Assert.Equal("needs_confirmation", Json(proposed).GetProperty("status").GetString());
        var applied = await client.CallToolAsync("save_achievement", new Dictionary<string, object?>(arguments) { ["confirm"] = Json(proposed).GetProperty("confirmToken").GetString() });
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        return Json(applied);
    }

    private static async Task<string> RefusedAsync(McpClient client, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync("save_achievement", arguments);
        Assert.True(result.IsError, McpTestHost.TextOf(result));
        return McpTestHost.TextOf(result);
    }

    private static IAchievementCatalog Catalog(McpTestHost host) => host.Services.GetRequiredService<IAchievementCatalog>();

    /// <summary>What the catalog has under the ids these tests make (it also has every achievement of the game).</summary>
    private static List<AchievementEntry> Made(McpTestHost host, string id = "double-up") => Catalog(host).All().Where(entry => entry.Id == id).ToList();

    [Theory]
    [InlineData(McpTestHost.ReadKey)]
    [InlineData(McpTestHost.AdminKey)]
    public async Task Achievements_ShowEachOnesConditionsAndScope_ForBothKeys(string key)
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(key);

        var answer = Json(await client.CallToolAsync("achievements", Args(("pageSize", 100))));

        var all = answer.GetProperty("achievements").EnumerateArray().ToList();
        var hunter = all.Single(achievement => achievement.GetProperty("id").GetString() == "hunter");
        Assert.Equal("lifetime", hunter.GetProperty("scope").GetString());
        Assert.Equal(("kills", 25), (hunter.GetProperty("conditions")[0].GetProperty("stat").GetString(), hunter.GetProperty("conditions")[0].GetProperty("threshold").GetInt32()));
        Assert.Equal(1, hunter.GetProperty("conditions").GetArrayLength());
        Assert.Equal("kills", hunter.GetProperty("stat").GetString());
        var combined = all.Where(achievement => achievement.GetProperty("conditions").GetArrayLength() > 1).ToList();
        Assert.NotEmpty(combined);
        Assert.All(combined, achievement =>
        {
            Assert.Equal("oneLife", achievement.GetProperty("scope").GetString());
            Assert.Equal(achievement.GetProperty("conditions")[0].GetProperty("stat").GetString(), achievement.GetProperty("stat").GetString());
        });
    }

    [Fact]
    public async Task SaveAchievement_TakesTwoCalls_AndTheSecondMakesIt_WithItsConditionsThroughTheCatalog()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var proposed = Json(await client.CallToolAsync("save_achievement", DoubleUp()));

        Assert.Equal("needs_confirmation", proposed.GetProperty("status").GetString());
        Assert.Empty(Made(host));
        var summary = string.Join("\n", proposed.GetProperty("summary").EnumerateArray().Select(line => line.GetString()));
        Assert.Contains("'double-up'", summary);
        Assert.Contains("foods at least 100 and kills at least 4, all in the same life", summary);
        Assert.Contains("Tier epic", summary);

        var applied = await ConfirmAsync(client, DoubleUp());

        Assert.Equal("applied", applied.GetProperty("status").GetString());
        var saved = Assert.Single(Made(host));
        Assert.Equal(("double-up", "oneLife", AchievementTiers.Epic), (saved.Id, saved.Scope, saved.EffectiveTier));
        Assert.Equal([("foods", 100L), ("kills", 4L)], saved.Conditions.Select(condition => (condition.Stat, condition.Threshold)));
        Assert.Equal("Dobro", saved.Texts!["pt"].Name);
        var entry = Assert.Single(host.Services.GetRequiredService<McpChangeLog>().Page(0, 10).Items);
        Assert.Equal(("save_achievement", "applied", "admin-1"), (entry.Tool, entry.Outcome, entry.KeyLabel));
        Assert.Contains("double-up", entry.Summary);
        Assert.Null(entry.RevisionBefore);
        Assert.False(string.IsNullOrEmpty(entry.RevisionAfter));
    }

    [Fact]
    public async Task SaveAchievement_ChangingOne_SaysEachChangeFromOldToNew_AndAFieldLeftOutIsKept()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        await ConfirmAsync(client, DoubleUp());

        var change = Args(("id", "double-up"), ("tier", "legendary"), ("conditions", new[] { Condition("foods", 150), Condition("kills", 4), Condition("lightningHits", 2) }));
        var proposed = Json(await client.CallToolAsync("save_achievement", change));

        var summary = string.Join("\n", proposed.GetProperty("summary").EnumerateArray().Select(line => line.GetString()));
        Assert.Contains("asks for foods at least 100 and kills at least 4, all in the same life, from now on it asks for foods at least 150, kills at least 4 and lightningHits at least 2, all in the same life", summary);
        Assert.Contains("tier from epic to legendary", summary);
        Assert.DoesNotContain("icon", summary);
        await ConfirmAsync(client, change);
        var saved = Assert.Single(Made(host));
        Assert.Equal(("oneLife", AchievementTiers.Legendary, "Double up", "game-icons:trophy"), (saved.Scope, saved.EffectiveTier, saved.Texts!["en"].Name, saved.Icon));
        Assert.Equal(3, saved.Conditions.Count);
    }

    [Fact]
    public async Task SaveAchievement_WithNothingNew_SaysNothingWouldChange()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        await ConfirmAsync(client, DoubleUp());

        var answer = Json(await client.CallToolAsync("save_achievement", DoubleUp()));

        Assert.Equal("unchanged", answer.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("duplicate", "Two conditions ask for the same stat")]
    [InlineData("many", "at most 4 things")]
    [InlineData("games", "not games or deaths")]
    [InlineData("stat", "names a stat the game does not keep")]
    [InlineData("zero", "from 1 to")]
    [InlineData("scope", "The scope is lifetime")]
    [InlineData("unique", "A unique achievement is a record")]
    [InlineData("icon", "give at least its icon and its conditions")]
    public async Task SaveAchievement_RefusesWhatTheAdminPageRefuses_InPlainWords_AndChangesNothing(string what, string words)
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var arguments = what switch
        {
            "duplicate" => DoubleUp(("conditions", new[] { Condition("foods", 100), Condition("foods", 200) })),
            "many" => DoubleUp(("conditions", new[] { Condition("foods", 1), Condition("kills", 1), Condition("prizes", 1), Condition("bossKills", 1), Condition("bounties", 1) })),
            "games" => DoubleUp(("conditions", new[] { Condition("games", 2), Condition("kills", 1) })),
            "stat" => DoubleUp(("conditions", new[] { Condition("pizzas", 2) })),
            "zero" => DoubleUp(("conditions", new[] { Condition("foods", 0) })),
            "scope" => DoubleUp(("scope", "forever")),
            "unique" => DoubleUp(("tier", "unique")),
            _ => Args(("id", "double-up"), ("conditions", new[] { Condition("foods", 1) })),
        };

        var answer = await RefusedAsync(client, arguments);

        Assert.Contains(words, answer);
        Assert.EndsWith("Nothing was changed.", answer);
        Assert.Empty(Made(host));
        Assert.Equal(0, host.Services.GetRequiredService<McpChangeLog>().Page(0, 10).Total);
    }

    [Fact]
    public async Task SaveAchievement_AConfirmTokenOnlyAppliesTheChangeItWasGivenFor()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var proposed = Json(await client.CallToolAsync("save_achievement", DoubleUp()));

        var other = await client.CallToolAsync("save_achievement", DoubleUp(("tier", "legendary"), ("confirm", proposed.GetProperty("confirmToken").GetString())));

        Assert.True(other.IsError);
        Assert.Contains("another change", McpTestHost.TextOf(other));
        Assert.Empty(Made(host));
    }

    [Fact]
    public async Task SaveAchievement_WhenItChangedBetweenTheTwoCalls_NothingIsApplied()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var proposed = Json(await client.CallToolAsync("save_achievement", DoubleUp()));
        Catalog(host).Save(new AchievementEntry("double-up", "game-icons:trophy", StatKeys.Foods, 5));

        var applied = await client.CallToolAsync("save_achievement", DoubleUp(("confirm", proposed.GetProperty("confirmToken").GetString())));

        Assert.True(applied.IsError);
        Assert.Contains("changed since this change was proposed", McpTestHost.TextOf(applied));
        Assert.Equal(5, Assert.Single(Made(host)).Threshold);
        Assert.Equal("refused", host.Services.GetRequiredService<McpChangeLog>().Page(0, 10).Items.Single().Outcome);
    }

    [Fact]
    public async Task SaveAchievement_WhenTheDatabaseHasNoTableForConditionsYet_ATwoConditionOneIsRefusedInPlainWords_AndAOneConditionOneStillSaves()
    {
        using var database = new PersistenceTestHost();
        using (var context = database.Factory.CreateDbContext()) context.Database.ExecuteSqlRaw("DROP TABLE achievement_conditions");
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var proposed = Json(await client.CallToolAsync("save_achievement", DoubleUp()));
        var refused = await client.CallToolAsync("save_achievement", DoubleUp(("confirm", proposed.GetProperty("confirmToken").GetString())));
        await ConfirmAsync(client, Args(("id", "big-eater"), ("icon", "game-icons:sparkles"), ("conditions", new[] { Condition("foods", 100) })));

        Assert.True(refused.IsError);
        Assert.Contains("the migration AchievementConditions", McpTestHost.TextOf(refused));
        Assert.Equal("big-eater", Assert.Single(Made(host, "big-eater")).Id);
        Assert.Empty(Made(host));
    }

    [Fact]
    public async Task SaveAchievement_WithNoDatabase_SaysTheAchievementsAreTheGamesOwnList()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var answer = await RefusedAsync(client, DoubleUp());

        Assert.Contains("no database to change", answer);
    }

    private static Dictionary<string, object?> ScoreKing(params (string Name, object? Value)[] more)
    {
        var arguments = Args(("id", "score-king"), ("icon", "game-icons:crown"), ("tier", "unique"), ("nameEn", "Score king"), ("conditions", new[] { Condition("bestScore", 50_000) }));
        foreach (var (name, value) in more) arguments[name] = value;
        return arguments;
    }

    private static JsonElement Listed(JsonElement answer, string id) => answer.GetProperty("achievements").EnumerateArray().Single(achievement => achievement.GetProperty("id").GetString() == id);

    [Fact]
    public async Task SaveAchievement_SetsAndClearsTheTitle_OfAUniqueRecord_AndTheAchievementsToolShowsIt()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var made = Json(await client.CallToolAsync("save_achievement", ScoreKing(("title", true))));
        Assert.Contains("a title that passes on to whoever beats the record", string.Join("\n", made.GetProperty("summary").EnumerateArray().Select(line => line.GetString())));
        Assert.Empty(Made(host, "score-king"));
        await ConfirmAsync(client, ScoreKing(("title", true)));
        Assert.True(Assert.Single(Made(host, "score-king")).Title);
        Assert.True(Listed(Json(await client.CallToolAsync("achievements", Args(("pageSize", 100)))), "score-king").GetProperty("title").GetBoolean());

        var kept = Json(await client.CallToolAsync("save_achievement", Args(("id", "score-king"), ("nameEn", "Record holder"))));
        Assert.DoesNotContain("title", string.Join("\n", kept.GetProperty("summary").EnumerateArray().Select(line => line.GetString())));

        var cleared = Args(("id", "score-king"), ("title", false));
        var proposed = Json(await client.CallToolAsync("save_achievement", cleared));
        Assert.Contains("Achievement 'score-king': title from yes to no.", string.Join("\n", proposed.GetProperty("summary").EnumerateArray().Select(line => line.GetString())));
        Assert.True(Assert.Single(Made(host, "score-king")).Title);
        await ConfirmAsync(client, cleared);

        Assert.False(Assert.Single(Made(host, "score-king")).Title);
        Assert.False(Listed(Json(await client.CallToolAsync("achievements", Args(("pageSize", 100)))), "score-king").GetProperty("title").GetBoolean());
    }

    [Theory]
    [InlineData("epic", "bestScore")]
    [InlineData("unique", "kills")]
    public async Task SaveAchievement_ATitleThatIsNotOnAUniqueRecord_IsRefusedWithTheWordsOfTheAdminPage(string tier, string stat)
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var answer = await RefusedAsync(client, ScoreKing(("tier", tier), ("title", true), ("conditions", new[] { Condition(stat, 50) })));

        var request = new HttpRequestMessage(HttpMethod.Put, "/admin/achievements/score-king")
        {
            Content = JsonContent.Create(new { icon = "game-icons:crown", tier, title = true, conditions = new[] { new { stat, threshold = 50 } } }),
        };
        request.Headers.Add(AdminAuth.HeaderName, McpTestHost.SiteAdminKey);
        var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var page = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("message").GetString()!;
        Assert.Contains("a title is only for a unique one on a maximum", page);
        Assert.Contains(page, answer);
        Assert.Empty(Made(host, "score-king"));
    }

    [Fact]
    public async Task Achievements_ListsTheSwitchedOffOnesToo_AsTheAdminPageDoes_WithEnabledAndWritable()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var admin = await host.ClientAsync(McpTestHost.AdminKey);
        await ConfirmAsync(admin, DoubleUp(("enabled", false)));
        await ConfirmAsync(admin, ScoreKing());
        await using var reader = await host.ClientAsync(McpTestHost.ReadKey);

        var answer = Json(await reader.CallToolAsync("achievements", Args(("pageSize", 100))));

        Assert.True(answer.GetProperty("writable").GetBoolean());
        var off = Listed(answer, "double-up");
        Assert.False(off.GetProperty("enabled").GetBoolean());
        Assert.Equal(0, off.GetProperty("holders").GetInt32());
        Assert.True(Listed(answer, "score-king").GetProperty("enabled").GetBoolean());
        var request = new HttpRequestMessage(HttpMethod.Get, "/admin/achievements");
        request.Headers.Add(AdminAuth.HeaderName, McpTestHost.SiteAdminKey);
        var page = JsonDocument.Parse(await (await host.Http.SendAsync(request)).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(page.GetProperty("achievements").EnumerateArray().Select(entry => (entry.GetProperty("id").GetString(), entry.GetProperty("enabled").GetBoolean())),
            answer.GetProperty("achievements").EnumerateArray().Select(entry => (entry.GetProperty("id").GetString(), entry.GetProperty("enabled").GetBoolean())));
        Assert.Equal(page.GetProperty("achievements").GetArrayLength(), answer.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Achievements_WithNoDatabase_SaysTheyCannotBeChanged()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var answer = Json(await client.CallToolAsync("achievements", Args()));

        Assert.False(answer.GetProperty("writable").GetBoolean());
    }

    [Fact]
    public async Task AReadKey_CannotSaveAnAchievement_AndNothingChanges()
    {
        using var database = new PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory, achievements: new EfAchievementCatalog(database.Factory, TimeProvider.System));
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var answer = await client.CallToolAsync("save_achievement", DoubleUp());

        Assert.True(answer.IsError);
        Assert.Empty(Made(host));
    }
}
