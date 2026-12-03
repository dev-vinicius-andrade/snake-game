using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Mcp;
using Domain.Game.Rules;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The routes of the Mechanics tab (docs/RULE_MECHANICS.md) over HTTP with the admin auth, in the contract's shapes, and the whole-config saves (the old
/// Gameplay tab, an import) keeping the stored rule mechanics when they do not carry them.
/// </summary>
public sealed class RuleMechanicsEndpointTests
{
    private static HttpRequestMessage Request(HttpMethod method, string path, object? body = null, string? adminKey = McpTestHost.SiteAdminKey)
    {
        var request = new HttpRequestMessage(method, path);
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        if (body is not null) request.Content = new StringContent(body as string ?? JsonSerializer.Serialize(body, GameplayConfig.Json), System.Text.Encoding.UTF8, "application/json");
        return request;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(McpTestHost host, HttpRequestMessage request)
    {
        var response = await host.Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.StartsWith('{') || text.StartsWith('[') ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    private static void Store(McpTestHost host, params RuleMechanicDefinition[] rules)
        => host.Store.Update(host.Store.Current.Config with { RuleMechanics = rules.ToList() });

    private static string[] Problems(JsonElement body) => body.GetProperty("problems").EnumerateArray().Select(problem => problem.GetString()!).ToArray();

    // The routes

    [Fact]
    public async Task List_HasTheRulesInTheOrderTheyWereMade_AndTheOptions()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.ZoneTax(), RuleMechanicSamples.GiantSlayer());

        var (status, body) = await SendAsync(host, Request(HttpMethod.Get, "/admin/rule-mechanics"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["zone-tax", "giant-slayer"], body.GetProperty("rules").EnumerateArray().Select(rule => rule.GetProperty("id").GetString()));
        var slayer = body.GetProperty("rules")[1];
        Assert.Equal(("Trial", "Kill", 1), (slayer.GetProperty("status").GetString(), slayer.GetProperty("trigger").GetString(), slayer.GetProperty("version").GetInt32()));
        Assert.Equal("PowerUp", slayer.GetProperty("effects")[0].GetProperty("effect").GetString());
        Assert.True(body.GetProperty("options").TryGetProperty("triggers", out _));
    }

    [Fact]
    public async Task Options_AreInTheContractShape()
    {
        await using var host = await McpTestHost.StartAsync();

        var (status, options) = await SendAsync(host, Request(HttpMethod.Get, "/admin/rule-mechanics/options"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["triggers", "commonInputs", "effects", "targets", "statuses", "powerUpKinds", "settingInputs", "limits"], options.EnumerateObject().Select(property => property.Name));
        var triggers = options.GetProperty("triggers").EnumerateArray().ToDictionary(trigger => trigger.GetProperty("name").GetString()!);
        Assert.Equal(Enum.GetNames<RuleTrigger>(), triggers.Keys);
        var otherMass = triggers["Kill"].GetProperty("inputs").EnumerateArray().First();
        Assert.Equal(["name", "min", "max"], otherMass.EnumerateObject().Select(property => property.Name));
        Assert.Equal(("otherMass", 0.0, 100_000.0), (otherMass.GetProperty("name").GetString(), otherMass.GetProperty("min").GetDouble(), otherMass.GetProperty("max").GetDouble()));
        Assert.Equal(["mass", "length", "aliveSeconds", "boosting"], options.GetProperty("commonInputs").EnumerateArray().Select(input => input.GetProperty("name").GetString()));
        var effects = options.GetProperty("effects").EnumerateArray().ToDictionary(effect => effect.GetProperty("name").GetString()!,
            effect => effect.GetProperty("fields").EnumerateArray().Select(field => field.GetString()!).ToArray());
        Assert.Equal(["kind", "seconds", "amount"], effects["PowerUp"]);
        Assert.Equal(["amount", "canKill"], effects["TakeMass"]);
        Assert.Equal(["radius", "warningMilliseconds", "headsToo"], effects["Strike"]);
        Assert.Equal(["Self", "Other"], options.GetProperty("targets").EnumerateArray().Select(target => target.GetString()));
        Assert.Equal(["Off", "Trial", "Live"], options.GetProperty("statuses").EnumerateArray().Select(value => value.GetString()));
        Assert.Contains("BoostSpeed", options.GetProperty("powerUpKinds").EnumerateArray().Select(kind => kind.GetString()));
        Assert.Contains("shotCostMass", options.GetProperty("settingInputs").EnumerateArray().Select(name => name.GetString()));
        var limits = options.GetProperty("limits");
        Assert.Equal((RuleMechanicLimits.MaxRules, RuleMechanicLimits.MaxEffects, RuleMechanicLimits.MaxGiveMass),
            (limits.GetProperty("maxRules").GetInt32(), limits.GetProperty("maxEffects").GetInt32(), limits.GetProperty("maxGiveMass").GetDouble()));
    }

    [Fact]
    public async Task Get_IsTheRule_Or404()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());

        var (found, rule) = await SendAsync(host, Request(HttpMethod.Get, "/admin/rule-mechanics/giant-slayer"));
        var (missing, _) = await SendAsync(host, Request(HttpMethod.Get, "/admin/rule-mechanics/nope"));

        Assert.Equal(HttpStatusCode.OK, found);
        Assert.Equal(("giant-slayer", "otherMass >= 2 * mass"), (rule.GetProperty("id").GetString(), rule.GetProperty("when").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, missing);
    }

    [Fact]
    public async Task Check_IsTheProblemsByPath_EmptyWhenFine_AndSavesNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        var revision = host.Store.Current.Revision;
        var bad = RuleMechanicSamples.ZoneTax() with
        {
            When = "nope > 1",
            Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.TakeMass, Amount = "2" }, new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Amount = "5000" }],
        };

        var (fine, fineBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/rule-mechanics/check", RuleMechanicSamples.GiantSlayer()));
        var (refused, refusedBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/rule-mechanics/check", bad));
        var (unreadable, unreadableBody) = await SendAsync(host, Request(HttpMethod.Post, "/admin/rule-mechanics/check", "{\"effects\": 3}"));

        Assert.Equal(HttpStatusCode.OK, fine);
        Assert.Empty(Problems(fineBody));
        Assert.Equal(HttpStatusCode.OK, refused);
        Assert.Contains(Problems(refusedBody), problem => problem.StartsWith("when: ", StringComparison.Ordinal));
        Assert.Contains(Problems(refusedBody), problem => problem.StartsWith("effects[1].amount: ", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, unreadable);
        Assert.Single(Problems(unreadableBody));
        Assert.Equal(revision, host.Store.Current.Revision);
    }

    [Fact]
    public async Task Evaluate_IsTheValue_InputsDefaultedAndClamped_Or400WithTheProblems()
    {
        await using var host = await McpTestHost.StartAsync();
        host.Store.Update(host.Store.Current.Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 6 } });
        var revision = host.Store.Current.Revision;

        async Task<(HttpStatusCode, JsonElement)> EvaluateAsync(object body) => await SendAsync(host, Request(HttpMethod.Post, "/admin/rule-mechanics/evaluate", body));

        var (fires, firesBody) = await EvaluateAsync(new { trigger = "Kill", expression = "otherMass >= 2 * mass", inputs = new { otherMass = 400, mass = 150 } });
        var (example, exampleBody) = await EvaluateAsync(new { trigger = "Kill", expression = "mass" });
        var (clamped, clampedBody) = await EvaluateAsync(new { trigger = "Eat", expression = "foodValue + shotCostMass", inputs = new { foodValue = 1e9 } });
        var (unknownTrigger, unknownTriggerBody) = await EvaluateAsync(new { trigger = "Dance", expression = "1" });
        var (parse, parseBody) = await EvaluateAsync(new { trigger = "Eat", expression = "mass +" });
        var (input, inputBody) = await EvaluateAsync(new { trigger = "Eat", expression = "mass", inputs = new { otherMass = 3 } });

        Assert.Equal((HttpStatusCode.OK, 1.0), (fires, firesBody.GetProperty("value").GetDouble()));
        Assert.Equal((HttpStatusCode.OK, 200.0), (example, exampleBody.GetProperty("value").GetDouble()));
        Assert.Equal((HttpStatusCode.OK, 1006.0), (clamped, clampedBody.GetProperty("value").GetDouble()));
        Assert.Equal(HttpStatusCode.BadRequest, unknownTrigger);
        Assert.StartsWith("trigger: ", Assert.Single(Problems(unknownTriggerBody)));
        Assert.Equal(HttpStatusCode.BadRequest, parse);
        Assert.StartsWith("expression: ", Assert.Single(Problems(parseBody)));
        Assert.Equal(HttpStatusCode.BadRequest, input);
        Assert.StartsWith("inputs.otherMass: ", Assert.Single(Problems(inputBody)));
        Assert.Equal(revision, host.Store.Current.Revision);
    }

    [Fact]
    public async Task Put_Creates_ThenReplacesOneVersionUp_400WhenItDoesNotHoldUp_409WhenTheVersionIsStale()
    {
        await using var host = await McpTestHost.StartAsync();

        var (created, createdBody) = await SendAsync(host, Request(HttpMethod.Put, "/admin/rule-mechanics/giant-slayer", RuleMechanicSamples.GiantSlayer() with { Id = "ignored" }));
        var (replaced, replacedBody) = await SendAsync(host, Request(HttpMethod.Put, "/admin/rule-mechanics/giant-slayer",
            RuleMechanicSamples.GiantSlayer() with { CooldownSeconds = 20, Version = 1 }));
        var (invalid, invalidBody) = await SendAsync(host, Request(HttpMethod.Put, "/admin/rule-mechanics/giant-slayer",
            RuleMechanicSamples.GiantSlayer() with { Chance = 3, Version = 2 }));
        var (stale, staleBody) = await SendAsync(host, Request(HttpMethod.Put, "/admin/rule-mechanics/giant-slayer",
            RuleMechanicSamples.GiantSlayer() with { CooldownSeconds = 30, Version = 1 }));

        Assert.Equal(HttpStatusCode.OK, created);
        Assert.Equal(("giant-slayer", 1), (createdBody.GetProperty("rule").GetProperty("id").GetString(), createdBody.GetProperty("rule").GetProperty("version").GetInt32()));
        Assert.Equal(HttpStatusCode.OK, replaced);
        Assert.Equal((2, 20.0), (replacedBody.GetProperty("rule").GetProperty("version").GetInt32(), replacedBody.GetProperty("rule").GetProperty("cooldownSeconds").GetDouble()));
        Assert.Equal(HttpStatusCode.BadRequest, invalid);
        Assert.StartsWith("chance: ", Assert.Single(Problems(invalidBody)));
        Assert.Equal(HttpStatusCode.Conflict, stale);
        Assert.StartsWith("version: ", Assert.Single(Problems(staleBody)));
        var stored = Assert.Single(host.Store.Current.Config.RuleMechanics);
        Assert.Equal((2, 20.0), (stored.Version, stored.CooldownSeconds));
    }

    [Fact]
    public async Task PutStatus_AnyAdminPutsARuleLive_404ForNoRule_400ForNoStatus()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());

        var (live, liveBody) = await SendAsync(host, Request(HttpMethod.Put, "/admin/rule-mechanics/giant-slayer/status", new { status = "Live" }));
        var (missing, _) = await SendAsync(host, Request(HttpMethod.Put, "/admin/rule-mechanics/nope/status", new { status = "Off" }));
        var (bad, badBody) = await SendAsync(host, Request(HttpMethod.Put, "/admin/rule-mechanics/giant-slayer/status", new { status = "Sometimes" }));

        Assert.Equal(HttpStatusCode.OK, live);
        Assert.Equal(("Live", 2), (liveBody.GetProperty("rule").GetProperty("status").GetString(), liveBody.GetProperty("rule").GetProperty("version").GetInt32()));
        Assert.Equal(RuleMechanicStatus.Live, host.Store.Current.Config.RuleMechanics[0].Status);
        Assert.Equal(HttpStatusCode.NotFound, missing);
        Assert.Equal(HttpStatusCode.BadRequest, bad);
        Assert.StartsWith("status: ", Assert.Single(Problems(badBody)));
    }

    [Fact]
    public async Task Delete_Is204_Then404()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());

        var (deleted, _) = await SendAsync(host, Request(HttpMethod.Delete, "/admin/rule-mechanics/giant-slayer"));
        var (again, _) = await SendAsync(host, Request(HttpMethod.Delete, "/admin/rule-mechanics/giant-slayer"));

        Assert.Equal(HttpStatusCode.NoContent, deleted);
        Assert.Equal(HttpStatusCode.NotFound, again);
        Assert.Empty(host.Store.Current.Config.RuleMechanics);
    }

    [Fact]
    public async Task EveryChange_IsInTheChangeLog_WithWhoMadeIt()
    {
        using var database = new Persistence.PersistenceTestHost();
        await using var host = await McpTestHost.StartAsync(database: database.Factory);

        await SendAsync(host, Request(HttpMethod.Put, "/admin/rule-mechanics/giant-slayer", RuleMechanicSamples.GiantSlayer()));
        await SendAsync(host, Request(HttpMethod.Put, "/admin/rule-mechanics/giant-slayer/status", new { status = "Live" }));
        await SendAsync(host, Request(HttpMethod.Delete, "/admin/rule-mechanics/giant-slayer"));

        var entries = host.Services.GetRequiredService<Api.Mcp.McpChangeLog>().Page(0, 10).Items;
        Assert.Equal(["delete_rule_mechanic", "set_rule_mechanic_status", "save_rule_mechanic"], entries.Select(entry => entry.Tool));
        Assert.All(entries, entry => Assert.Equal(("admin", "owner", "applied"), (entry.KeyLevel, entry.KeyLabel, entry.Outcome)));
    }

    [Theory]
    [InlineData("GET", "/admin/rule-mechanics")]
    [InlineData("GET", "/admin/rule-mechanics/options")]
    [InlineData("GET", "/admin/rule-mechanics/giant-slayer")]
    [InlineData("POST", "/admin/rule-mechanics/check")]
    [InlineData("POST", "/admin/rule-mechanics/evaluate")]
    [InlineData("PUT", "/admin/rule-mechanics/giant-slayer")]
    [InlineData("PUT", "/admin/rule-mechanics/giant-slayer/status")]
    [InlineData("DELETE", "/admin/rule-mechanics/giant-slayer")]
    public async Task EveryRoute_NeedsAnAdmin(string method, string path)
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());

        var (status, _) = await SendAsync(host, Request(new HttpMethod(method), path, method is "POST" or "PUT" ? new { status = "Off" } : null, adminKey: null));

        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Equal(RuleMechanicStatus.Trial, Assert.Single(host.Store.Current.Config.RuleMechanics).Status);
    }

    // The whole-config saves keep the rule mechanics

    [Fact]
    public async Task GameplayPut_WithoutRuleMechanics_KeepsTheStoredOnes_WithThemSavesThem()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer());
        var whole = JsonSerializer.SerializeToNode(host.Store.Current.Config, GameplayConfig.Json)!.AsObject();
        whole.Remove("ruleMechanics");
        whole["rooms"]!["emptyPrivateRoomMinutes"] = 12;

        var (kept, _) = await SendAsync(host, Request(HttpMethod.Put, "/admin/gameplay", whole.ToJsonString()));

        Assert.Equal(HttpStatusCode.OK, kept);
        Assert.Equal(12, host.Store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
        Assert.Equal("giant-slayer", Assert.Single(host.Store.Current.Config.RuleMechanics).Id);

        whole["ruleMechanics"] = JsonSerializer.SerializeToNode(new[] { RuleMechanicSamples.ZoneTax() }, GameplayConfig.Json);
        var (sent, _) = await SendAsync(host, Request(HttpMethod.Put, "/admin/gameplay", whole.ToJsonString()));

        Assert.Equal(HttpStatusCode.OK, sent);
        Assert.Equal("zone-tax", Assert.Single(host.Store.Current.Config.RuleMechanics).Id);
    }

    [Fact]
    public async Task AnImportOfTheGameSettings_KeepsTheRuleMechanics()
    {
        await using var host = await McpTestHost.StartAsync();
        Store(host, RuleMechanicSamples.GiantSlayer(), RuleMechanicSamples.ZoneTax());
        var (_, file) = await SendAsync(host, Request(HttpMethod.Get, "/admin/gameplay/export"));
        var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(file.GetProperty("values").GetRawText())!;
        values["snakeRules.shotCostMass"] = JsonSerializer.SerializeToElement(3);

        var (status, _) = await SendAsync(host, Request(HttpMethod.Post, "/admin/gameplay/import",
            new { expectedRevision = host.Store.Current.Revision, format = file.GetProperty("format").GetString(), version = file.GetProperty("version").GetInt32(), values }));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(3, host.Store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(["giant-slayer", "zone-tax"], host.Store.Current.Config.RuleMechanics.Select(rule => rule.Id));
    }
}
