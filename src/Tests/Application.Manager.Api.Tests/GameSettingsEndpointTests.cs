using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Mcp;
using Domain.Game.Rules;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The routes of the Rules tab (docs/research/CONFIG_ENGINE.md, 3a) over HTTP, with the admin auth: shapes and status codes exactly as
/// <c>useGameSettings.ts</c> reads them, and the old whole-config <c>PUT /admin/gameplay</c> keeping the groups it does not carry.
/// </summary>
public sealed class GameSettingsEndpointTests
{
    private static HttpRequestMessage Request(HttpMethod method, string path, object? body = null, string? adminKey = McpTestHost.SiteAdminKey, string? bearer = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body is not null) request.Content = JsonContent.Create(body);
        return request;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(McpTestHost host, HttpRequestMessage request)
    {
        var response = await host.Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        // The auth filter answers in plain words, not JSON.
        return (response.StatusCode, text.StartsWith('{') ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    private static async Task<string> RevisionAsync(McpTestHost host)
        => (await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/settings"))).Body.GetProperty("revision").GetString()!;

    private static string Token(McpTestHost host, string role)
    {
        var accounts = host.Services.GetRequiredService<AccountService>();
        var registered = accounts.Register(role == Roles.Owner ? "Owner" : "Vini", role == Roles.Owner ? 1111 : 9291, null, role == Roles.Owner ? "203.0.113.2" : "203.0.113.1").Value!;
        if (role != "") Assert.True(host.Services.GetRequiredService<IRoleStore>().Grant(registered.Account.Id, role));
        return registered.Token;
    }

    [Fact]
    public async Task Schema_HasTheCategoriesAndEverySetting_InTheContractShape()
    {
        await using var host = await McpTestHost.StartAsync();

        var (status, body) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/schema"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Shots", body.GetProperty("categories").EnumerateArray().Select(entry => entry.GetString()));
        var cost = body.GetProperty("settings").EnumerateArray().Single(entry => entry.GetProperty("key").GetString() == "snakeRules.shotCostMass");
        Assert.Equal("Shots", cost.GetProperty("category").GetString());
        Assert.Equal("integer", cost.GetProperty("type").GetString());
        Assert.Equal("live", cost.GetProperty("applies").GetString());
        Assert.Equal(1, cost.GetProperty("default").GetDouble());
        Assert.Equal(1000, cost.GetProperty("max").GetDouble());
        Assert.Equal("mass", cost.GetProperty("unit").GetString());
        Assert.False(cost.GetProperty("advanced").GetBoolean());
        Assert.False(cost.TryGetProperty("ownerOnly", out _));
        var exponent = body.GetProperty("settings").EnumerateArray().Single(entry => entry.GetProperty("key").GetString() == "massDamage.sizeRatioExponent");
        Assert.Equal("number", exponent.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Settings_HasTheRevision_TheValues_AndTheDefaults_ByKey()
    {
        await using var host = await McpTestHost.StartAsync();

        var (status, body) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/settings"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(host.Store.Current.Revision, body.GetProperty("revision").GetString());
        Assert.Equal(0.08, body.GetProperty("values").GetProperty("massDamage.bodyShare").GetDouble());
        Assert.Equal(250, body.GetProperty("defaults").GetProperty("snakeRules.shotCooldownMilliseconds").GetDouble());
    }

    [Fact]
    public async Task Patch_Saves_AndAnswersAsGet_400WithErrorsByKey_409WhenTheRevisionMovedOn()
    {
        await using var host = await McpTestHost.StartAsync();
        var revision = await RevisionAsync(host);

        var (saved, savedBody) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.shotCostMass", value = 2 } } }));
        var (invalid, invalidBody) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = savedBody.GetProperty("revision").GetString(), changes = new object[] { new { key = "snakeRules.shotCostMass", value = 2.5 } } }));
        var (stale, staleBody) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.shotCostMass", value = 3 } } }));

        Assert.Equal(HttpStatusCode.OK, saved);
        Assert.NotEqual(revision, savedBody.GetProperty("revision").GetString());
        Assert.Equal(2, savedBody.GetProperty("values").GetProperty("snakeRules.shotCostMass").GetDouble());
        Assert.True(savedBody.TryGetProperty("defaults", out _));
        Assert.Equal(HttpStatusCode.BadRequest, invalid);
        var error = invalidBody.GetProperty("errors").EnumerateArray().Single();
        Assert.Equal("snakeRules.shotCostMass", error.GetProperty("key").GetString());
        Assert.False(string.IsNullOrEmpty(error.GetProperty("message").GetString()));
        Assert.Equal(HttpStatusCode.Conflict, stale);
        Assert.Equal("revisionChanged", staleBody.GetProperty("error").GetString());
        Assert.Equal(host.Store.Current.Revision, staleBody.GetProperty("revision").GetString());
        Assert.Equal(2, host.Store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public async Task Check_Is200WithTheErrors_EmptyWhenFine_AndSavesNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current.Revision;

        var (badStatus, bad) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/check",
            new { changes = new object[] { new { key = "massDamage.headShare", value = 5 }, new { key = "nope.nothing", value = 1 } } }));
        var (fineStatus, fine) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/check",
            new { changes = new object[] { new { key = "massDamage.headShare", value = 0.3 } } }));

        Assert.Equal(HttpStatusCode.OK, badStatus);
        Assert.Equal(["massDamage.headShare", "nope.nothing"], bad.GetProperty("errors").EnumerateArray().Select(entry => entry.GetProperty("key").GetString()).Order());
        Assert.Equal(HttpStatusCode.OK, fineStatus);
        Assert.Empty(fine.GetProperty("errors").EnumerateArray());
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Fact]
    public async Task Reset_PutsACategoryBack_AndAnswersAsPatch_409OnAStaleRevision()
    {
        await using var host = await McpTestHost.StartAsync();
        var first = await RevisionAsync(host);
        var (_, changed) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = first, changes = new object[] { new { key = "massDamage.bodyShare", value = 0.2 } } }));

        var (stale, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/reset", new { expectedRevision = first, category = "Damage" }));
        var (status, body) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/reset",
            new { expectedRevision = changed.GetProperty("revision").GetString(), category = "Damage" }));
        var (nothing, nothingBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/reset", new { expectedRevision = body.GetProperty("revision").GetString() }));

        Assert.Equal(HttpStatusCode.Conflict, stale);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(0.08, body.GetProperty("values").GetProperty("massDamage.bodyShare").GetDouble());
        Assert.Equal(HttpStatusCode.BadRequest, nothing);
        Assert.Single(nothingBody.GetProperty("errors").EnumerateArray());
    }

    [Fact]
    public async Task AChangeOnThePage_IsInTheChangeLog_ByChannelAndRole_NeverAnAccount()
    {
        using var database = new Persistence.PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);
        var admin = Token(host, Roles.Admin);
        var revision = await RevisionAsync(host);

        var (status, _) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.turnRateDegreesPerSecond", value = 300 } } }, adminKey: null, bearer: admin));

        Assert.Equal(HttpStatusCode.OK, status);
        var entry = host.Services.GetRequiredService<Application.Manager.Api.Mcp.McpChangeLog>().Page(0, 10, withAdminPage: false).Items.Single();
        Assert.Equal(("admin", "admin", "change_game_settings"), (entry.KeyLevel, entry.KeyLabel, entry.Tool));
        Assert.Contains("snakeRules.turnRateDegreesPerSecond: from 360 to 300.", entry.Summary);
        Assert.DoesNotContain("Vini", JsonSerializer.Serialize(entry));
    }

    [Theory]
    [InlineData("GET", "/admin/gameplay/schema")]
    [InlineData("GET", "/admin/gameplay/settings")]
    [InlineData("PATCH", "/admin/gameplay/settings")]
    [InlineData("POST", "/admin/gameplay/settings/check")]
    [InlineData("POST", "/admin/gameplay/settings/reset")]
    [InlineData("POST", "/admin/gameplay/settings/evaluate")]
    public async Task EveryRoute_NeedsAnAdmin_401WithoutOne_403ForAPlayer_401ForAnMcpKey(string method, string path)
    {
        await using var host = await McpTestHost.StartAsync();
        var player = Token(host, "");
        var body = new { expectedRevision = "x", changes = Array.Empty<object>() };

        var (nobody, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: null));
        var (wrongKey, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: "not-the-key"));
        var (mcpKey, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: McpTestHost.AdminKey));
        var (plain, _) = await SendAsync(host, Request(new HttpMethod(method), path, body, adminKey: null, bearer: player));

        Assert.Equal(HttpStatusCode.Unauthorized, nobody);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKey);
        Assert.Equal(HttpStatusCode.Unauthorized, mcpKey);
        Assert.Equal(HttpStatusCode.Forbidden, plain);
    }

    [Fact]
    public async Task ASignedInAdmin_AndAnOwner_GetIn()
    {
        await using var host = await McpTestHost.StartAsync();

        var (admin, _) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/settings", adminKey: null, bearer: Token(host, Roles.Admin)));
        var (owner, _) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/schema", adminKey: null, bearer: Token(host, Roles.Owner)));

        Assert.Equal(HttpStatusCode.OK, admin);
        Assert.Equal(HttpStatusCode.OK, owner);
    }

    // Formulas (3b)

    private const string ShotCost = "snakeRules.shotCostFormula";

    private const string NewShotCost = "max(shotCostMass, floor(mass * 0.01))";

    private static object Evaluate(string key, object? inputs = null, string? expression = null, object? sweep = null)
        => new { key, expression, inputs = inputs ?? new Dictionary<string, double>(), sweep };

    [Fact]
    public async Task Schema_AFormula_HasItsType_TextDefault_Inputs_Names_Integer_AndOutputRange()
    {
        await using var host = await McpTestHost.StartAsync();

        var (_, body) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/schema"));
        var (_, state) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/settings"));

        var formula = body.GetProperty("settings").EnumerateArray().Single(entry => entry.GetProperty("key").GetString() == ShotCost);
        Assert.Equal("formula", formula.GetProperty("type").GetString());
        Assert.Equal("max(shotCostMass, floor(mass * shotCostShare + 1e-9))", formula.GetProperty("default").GetString());
        Assert.True(formula.GetProperty("integer").GetBoolean());
        Assert.Equal((0, 1e6), (formula.GetProperty("min").GetDouble(), formula.GetProperty("max").GetDouble()));
        var mass = formula.GetProperty("inputs").EnumerateArray().Single();
        Assert.Equal(("mass", 0, 1_000_000, 100), (mass.GetProperty("name").GetString(), mass.GetProperty("min").GetDouble(), mass.GetProperty("max").GetDouble(), mass.GetProperty("example").GetDouble()));
        Assert.False(string.IsNullOrEmpty(mass.GetProperty("label").GetString()));
        Assert.Contains("shotCostMass", formula.GetProperty("names").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal(JsonValueKind.String, state.GetProperty("values").GetProperty(ShotCost).ValueKind);
        Assert.Equal(JsonValueKind.String, state.GetProperty("defaults").GetProperty(ShotCost).ValueKind);
        var cost = body.GetProperty("settings").EnumerateArray().Single(entry => entry.GetProperty("key").GetString() == "snakeRules.shotCostMass");
        Assert.False(cost.TryGetProperty("inputs", out _));
    }

    [Fact]
    public async Task Patch_AFormulaText_IsSavedAndReadBack_AStringForANumber_AndANumberForAFormula_AreRefusedByKey()
    {
        await using var host = await McpTestHost.StartAsync();
        var revision = await RevisionAsync(host);

        var (wrong, wrongBody) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.shotCostMass", value = "2" }, new { key = ShotCost, value = 5 } } }));
        var (saved, savedBody) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = ShotCost, value = NewShotCost } } }));

        Assert.Equal(HttpStatusCode.BadRequest, wrong);
        Assert.Equal(["snakeRules.shotCostFormula", "snakeRules.shotCostMass"], wrongBody.GetProperty("errors").EnumerateArray().Select(entry => entry.GetProperty("key").GetString()).Order());
        Assert.All(wrongBody.GetProperty("errors").EnumerateArray(), entry => Assert.False(entry.TryGetProperty("position", out _)));
        Assert.Equal(HttpStatusCode.OK, saved);
        Assert.Equal(NewShotCost, savedBody.GetProperty("values").GetProperty(ShotCost).GetString());
        Assert.Equal(NewShotCost, host.Store.Current.Config.SnakeRules.ShotCostFormula);
    }

    [Fact]
    public async Task Patch_AFormulaThatDoesNotParse_IsRefused_WithItsKeyAndPosition()
    {
        await using var host = await McpTestHost.StartAsync();
        var revision = await RevisionAsync(host);

        var (status, body) = await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = ShotCost, value = "mass * nope" } } }));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        var error = body.GetProperty("errors").EnumerateArray().Single();
        Assert.Equal(ShotCost, error.GetProperty("key").GetString());
        Assert.Equal(7, error.GetProperty("position").GetInt32());
        Assert.Equal(revision, host.Store.Current.Revision);
    }

    [Fact]
    public async Task Check_AFormula_HasSamples_AtTheExampleAndTheEnds_AndAParseErrorHasAPosition()
    {
        await using var host = await McpTestHost.StartAsync();

        var (status, fine) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/check",
            new { changes = new object[] { new { key = ShotCost, value = NewShotCost }, new { key = "massDamage.bodyShare", value = 0.1 } } }));
        var (_, bad) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/check",
            new { changes = new object[] { new { key = ShotCost, value = "mass * nope" } } }));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Empty(fine.GetProperty("errors").EnumerateArray());
        var sample = fine.GetProperty("samples").EnumerateArray().Single();
        Assert.Equal(ShotCost, sample.GetProperty("key").GetString());
        Assert.Equal([(100.0, 1.0), (0.0, 1.0), (1_000_000.0, 10_000.0)],
            sample.GetProperty("points").EnumerateArray().Select(point => (point.GetProperty("inputs").GetProperty("mass").GetDouble(), point.GetProperty("output").GetDouble())));
        Assert.Equal(7, bad.GetProperty("errors").EnumerateArray().Single().GetProperty("position").GetInt32());
        Assert.Empty(bad.GetProperty("samples").EnumerateArray());
    }

    [Fact]
    public async Task Evaluate_TheSavedFormula_ATextToTry_AndASweep_ChangeNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current.Revision;

        var (status, saved) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate", Evaluate(ShotCost, new { mass = 2000 })));
        var (_, tried) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate", Evaluate(ShotCost, new { mass = 2000 }, NewShotCost)));
        var (_, swept) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate",
            Evaluate(ShotCost, expression: NewShotCost, sweep: new { input = "mass", from = 0, to = 4000, points = 41 })));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Empty(saved.GetProperty("errors").EnumerateArray());
        Assert.Equal(10, saved.GetProperty("outputs").EnumerateArray().Single().GetProperty("output").GetDouble());
        Assert.Equal(20, tried.GetProperty("outputs").EnumerateArray().Single().GetProperty("output").GetDouble());
        var points = swept.GetProperty("outputs").EnumerateArray().ToList();
        Assert.Equal(41, points.Count);
        Assert.Equal((4000.0, 40.0), (points[^1].GetProperty("inputs").GetProperty("mass").GetDouble(), points[^1].GetProperty("output").GetDouble()));
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Theory]
    [InlineData("snakeRules.nope", null, null, 0)]
    [InlineData("snakeRules.shotCostMass", null, null, 0)]
    [InlineData(ShotCost, "speed", null, 0)]
    [InlineData(ShotCost, null, "mass", 1)]
    [InlineData(ShotCost, null, "mass", 102)]
    [InlineData(ShotCost, null, "speed", 10)]
    public async Task Evaluate_WhatIsWrong_IsAnErrorWithTheKey_NeverAFailure(string key, string? input, string? sweepInput, int points)
    {
        await using var host = await McpTestHost.StartAsync();
        var inputs = input is null ? new Dictionary<string, object>() : new Dictionary<string, object> { [input] = 1 };
        var sweep = sweepInput is null ? null : new { input = sweepInput, from = 0, to = 10, points };

        var (status, body) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate", Evaluate(key, inputs, sweep: sweep)));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(key, body.GetProperty("errors").EnumerateArray().First().GetProperty("key").GetString());
        Assert.Empty(body.GetProperty("outputs").EnumerateArray());
    }

    [Fact]
    public async Task Evaluate_ARequestTooBig_IsOneErrorBeforeAnythingIsWorkedOut()
    {
        await using var host = await McpTestHost.StartAsync();
        var manyInputs = Enumerable.Range(0, 5000).ToDictionary(index => $"x{index}", index => (object)index);

        var (_, many) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate", Evaluate(ShotCost, manyInputs)));
        var (_, longName) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate", Evaluate(ShotCost, new Dictionary<string, object> { [new string('m', 65)] = 1 })));
        var (_, longKey) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate", Evaluate(new string('k', 129))));
        var (_, longText) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate", Evaluate(ShotCost, expression: new string('1', 100_000))));

        foreach (var body in new[] { many, longName, longKey, longText })
        {
            Assert.Single(body.GetProperty("errors").EnumerateArray());
            Assert.Empty(body.GetProperty("outputs").EnumerateArray());
        }
        Assert.Equal("inputs", many.GetProperty("errors")[0].GetProperty("key").GetString());
        Assert.Equal("expression", longText.GetProperty("errors")[0].GetProperty("key").GetString());
    }

    [Fact]
    public async Task Evaluate_AnInputThatIsNotANumber_AndABadExpression_AreErrors_TheBadExpressionWithAPosition()
    {
        await using var host = await McpTestHost.StartAsync();

        var (notNumber, notNumberBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate", Evaluate(ShotCost, new { mass = "lots" })));
        var (_, badBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/settings/evaluate", Evaluate(ShotCost, expression: "mass * nope")));

        Assert.Equal(HttpStatusCode.OK, notNumber);
        Assert.Contains("mass", notNumberBody.GetProperty("errors").EnumerateArray().Single().GetProperty("message").GetString());
        Assert.Equal(7, badBody.GetProperty("errors").EnumerateArray().Single().GetProperty("position").GetInt32());
    }

    // The old whole-config save

    [Fact]
    public async Task Put_WithTheGroupsAsTheyWereLoaded_DoesNotRevertAChangeMadeOnTheRulesTabSince()
    {
        await using var host = await McpTestHost.StartAsync();
        // The Gameplay tab loads the whole config...
        var (_, loaded) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay"));
        var whole = JsonNode.Parse(loaded.GetProperty("current").GetProperty("config").GetRawText())!.AsObject();
        // ...the Rules tab changes a setting...
        var revision = await RevisionAsync(host);
        await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.shotCostMass", value = 7 }, new { key = "survival.cap", value = 400 } } }));
        // ...then the Gameplay tab saves what it loaded, every group as it was then.
        whole["rooms"]!["emptyPrivateRoomMinutes"] = 12;

        var (status, _) = await SendAsync(host, new HttpRequestMessage(HttpMethod.Put, "/admin/gameplay")
        {
            Headers = { { AdminAuth.HeaderName, McpTestHost.SiteAdminKey } },
            Content = new StringContent(whole.ToJsonString(), System.Text.Encoding.UTF8, "application/json"),
        });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(12, host.Store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
        Assert.Equal(7, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(400, host.Store.Current.Config.Survival.Cap);
    }

    [Fact]
    public async Task Get_NamesTheStoredSections_ThePutNeverChanges()
    {
        await using var host = await McpTestHost.StartAsync();

        var (_, body) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay"));

        var names = body.GetProperty("storedSections").EnumerateArray().Select(entry => entry.GetString()).ToList();
        Assert.Equal(GameplaySections.Stored.Select(section => section.Name), names);
        Assert.Contains("snakeRules", names);
        Assert.Contains("ruleMechanics", names);
    }

    [Fact]
    public async Task Put_WithoutTheGroups_KeepsTheStoredOnes_AndWithThemKeepsTheStoredOnesToo()
    {
        await using var host = await McpTestHost.StartAsync();
        var revision = await RevisionAsync(host);
        await SendAsync(host, Request(HttpMethod.Patch, "/admin/gameplay/settings",
            new { expectedRevision = revision, changes = new object[] { new { key = "snakeRules.shotCostMass", value = 7 }, new { key = "massDamage.headMinimum", value = 15 } } }));
        var whole = JsonSerializer.SerializeToNode(host.Store.Current.Config, GameplayConfig.Json)!.AsObject();
        whole.Remove("snakeRules");
        whole.Remove("massDamage");
        whole["rooms"]!["emptyPrivateRoomMinutes"] = 12;

        var (kept, _) = await SendAsync(host, new HttpRequestMessage(HttpMethod.Put, "/admin/gameplay")
        {
            Headers = { { AdminAuth.HeaderName, McpTestHost.SiteAdminKey } },
            Content = new StringContent(whole.ToJsonString(), System.Text.Encoding.UTF8, "application/json"),
        });

        Assert.Equal(HttpStatusCode.OK, kept);
        Assert.Equal(12, host.Store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
        Assert.Equal(7, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(15, host.Store.Current.Config.MassDamage.HeadMinimum);

        whole["snakeRules"] = JsonSerializer.SerializeToNode(new SnakeRulesOptions { ShotCostMass = 9 }, GameplayConfig.Json);
        var (sent, _) = await SendAsync(host, new HttpRequestMessage(HttpMethod.Put, "/admin/gameplay")
        {
            Headers = { { AdminAuth.HeaderName, McpTestHost.SiteAdminKey } },
            Content = new StringContent(whole.ToJsonString(), System.Text.Encoding.UTF8, "application/json"),
        });

        Assert.Equal(HttpStatusCode.OK, sent);
        Assert.Equal(7, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(15, host.Store.Current.Config.MassDamage.HeadMinimum);
    }
}
