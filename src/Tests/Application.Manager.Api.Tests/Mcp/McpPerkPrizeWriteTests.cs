using System.Net;
using System.Text;
using System.Text.Json;
using Application.Manager.Api.Rooms;
using Domain.Game.Rules;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// Adding, changing and removing perks and kinds of prize through MCP (docs/MCP.md), what the Gameplay tab does through the whole config: two calls, the same
/// validation as the page's save (the same words), the read key refused, and the result seen through <c>gameplay_config</c>.
/// </summary>
public sealed class McpPerkPrizeWriteTests
{
    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private static Dictionary<string, object?> Effect(string effect, double amount, string? target = null)
        => target is null ? new() { ["effect"] = effect, ["amount"] = amount } : new() { ["effect"] = effect, ["amount"] = amount, ["target"] = target };

    private static async Task<JsonElement> ProposeAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var proposed = await client.CallToolAsync(tool, arguments);
        Assert.True(proposed.IsError is not true, McpTestHost.TextOf(proposed));
        var answer = Json(proposed);
        Assert.Equal("needs_confirmation", answer.GetProperty("status").GetString());
        return answer;
    }

    private static async Task<JsonElement> ConfirmAsync(McpClient client, string tool, Dictionary<string, object?> arguments, JsonElement proposed)
    {
        var applied = await client.CallToolAsync(tool, new Dictionary<string, object?>(arguments) { ["confirm"] = proposed.GetProperty("confirmToken").GetString() });
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        var answer = Json(applied);
        Assert.Equal("applied", answer.GetProperty("status").GetString());
        return answer;
    }

    private static async Task<JsonElement> TwoCallsAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
        => await ConfirmAsync(client, tool, arguments, await ProposeAsync(client, tool, arguments));

    private static async Task<string> RefusedAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(tool, arguments);
        Assert.True(result.IsError, McpTestHost.TextOf(result));
        var text = McpTestHost.TextOf(result);
        Assert.EndsWith("Nothing was changed.", text);
        return text;
    }

    private static string Summary(JsonElement answer) => string.Join("\n", answer.GetProperty("summary").EnumerateArray().Select(line => line.GetString()));

    /// <summary>What the Gameplay tab's save (<c>PUT /admin/gameplay</c>) answers for the config in force with <paramref name="change"/> made: its error, cut where MCP cuts it.</summary>
    private static async Task<string> RouteRefusalAsync(McpTestHost host, Func<GameplayConfig, GameplayConfig> change)
    {
        var config = change(host.Store.Current.Config);
        var request = new HttpRequestMessage(HttpMethod.Put, "/admin/gameplay")
        {
            Content = new StringContent(JsonSerializer.Serialize(config, GameplayConfig.Json), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(AdminAuth.HeaderName, McpTestHost.SiteAdminKey);
        var before = host.Store.Current.Revision;
        var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, host.Store.Current.Revision);
        var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString()!;
        var cut = error.IndexOf(" (Parameter '", StringComparison.Ordinal);
        return cut >= 0 ? error[..cut] : error;
    }

    private static Dictionary<string, object?> Glow(params (string Name, object? Value)[] more)
    {
        var arguments = Args(("perkId", "mcp-glow"), ("name", "Glow"), ("icon", "game-icons:magnet"), ("description", "Pulls food from further away."),
            ("effects", new[] { Effect("Magnet", 50) }), ("settings", new Dictionary<string, object> { ["foodsRequired"] = 12 }));
        foreach (var (name, value) in more) arguments[name] = value;
        return arguments;
    }

    private static PerkDefinition? PerkOf(McpTestHost host, string id) => host.Store.Current.Config.Perks.Perks.SingleOrDefault(perk => perk.Id == id);

    private static PrizeDefinition? PrizeOf(McpTestHost host, string id) => host.Store.Current.Config.Prize.Definitions().SingleOrDefault(prize => prize.Id == id);

    // add_perk

    [Fact]
    public async Task AddPerk_TheFirstCallChangesNothing_TheSecondAddsIt_AndGameplayConfigShowsIt()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;

        var proposed = await ProposeAsync(client, "add_perk", Glow());

        Assert.Equal(before, host.Store.Current.Revision);
        Assert.Null(PerkOf(host, "mcp-glow"));
        var summary = Summary(proposed);
        Assert.Contains("A new perk 'mcp-glow' named \"Glow\"", summary);
        Assert.Contains("Magnet 50", summary);

        await ConfirmAsync(client, "add_perk", Glow(), proposed);

        var perk = PerkOf(host, "mcp-glow")!;
        Assert.Equal(("Glow", "game-icons:magnet", "Pulls food from further away.", 12, true), (perk.Name, perk.Icon, perk.Description, perk.FoodsRequired, perk.Enabled));
        Assert.Equal((PerkEffect.Magnet, 50d), (perk.AllEffects().Single().Effect, perk.AllEffects().Single().Amount));
        Assert.Null(perk.Script);
        var read = Json(await client.CallToolAsync("gameplay_config", Args(("part", "perk"), ("id", "mcp-glow"))));
        Assert.Equal("Glow", read.GetProperty("settings").GetProperty("name").GetString());
        Assert.Equal("Magnet", read.GetProperty("effects")[0].GetProperty("effect").GetString());
    }

    [Fact]
    public async Task AddPerk_WithoutFoodsRequired_TakesThePagesDefault()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        await TwoCallsAsync(client, "add_perk", Args(("perkId", "plain"), ("name", "Plain"), ("effects", new[] { Effect("ShotSpeed", 0.2) })));

        Assert.Equal(10, PerkOf(host, "plain")!.FoodsRequired);
    }

    [Fact]
    public async Task AddPerk_ThatTheValidationRefuses_IsRefusedWithTheWordsOfTheGameplayTabsSave_AndChangesNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;

        var answer = await RefusedAsync(client, "add_perk", Glow(("effects", new[] { Effect("Magnet", 0) })));

        var page = await RouteRefusalAsync(host, config => config with
        {
            Perks = config.Perks with { Perks = [.. config.Perks.Perks, new PerkDefinition { Id = "mcp-glow", Name = "Glow", FoodsRequired = 12, Effects = [new PerkEffectEntry { Effect = PerkEffect.Magnet, Amount = 0 }] }] },
        });
        Assert.Contains("needs an amount above zero", page);
        Assert.Contains(page, answer);
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Theory]
    [InlineData("magnet", "There is a perk 'magnet' already")]
    [InlineData("MAGNET", "There is a perk 'magnet' already")]
    [InlineData(" ", "A perk needs an id")]
    public async Task AddPerk_AnIdThatIsTaken_OrBlank_IsRefused(string id, string words)
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;

        var answer = await RefusedAsync(client, "add_perk", Glow(("perkId", id)));

        Assert.Contains(words, answer);
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Fact]
    public async Task AddPerk_RefusesAnUnknownEffect_ABlankName_AndAScriptInItsSettings()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;

        var effect = await RefusedAsync(client, "add_perk", Glow(("effects", new[] { Effect("Teleport", 1) })));
        var name = await RefusedAsync(client, "add_perk", Glow(("name", "  ")));
        var script = await RefusedAsync(client, "add_perk", Glow(("settings", new Dictionary<string, object> { ["script"] = "while(true){}" })));
        var noEffect = await RefusedAsync(client, "add_perk", Glow(("effects", Array.Empty<object>())));

        Assert.Contains("'Teleport' is not an effect", effect);
        Assert.Contains("Magnet", effect);
        Assert.Contains("needs a name", name);
        Assert.Contains("has no setting 'script'", script);
        Assert.Contains("needs at least one effect, or a script", noEffect);
        Assert.Equal(before, host.Store.Current.Revision);
    }

    // remove_perk

    [Fact]
    public async Task RemovePerk_TheFirstCallChangesNothing_TheSecondRemovesIt_EvenABuiltInOne_AsThePageDoes()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;
        var arguments = Args(("perkId", "magnet"));

        var proposed = await ProposeAsync(client, "remove_perk", arguments);

        Assert.Equal(before, host.Store.Current.Revision);
        Assert.NotNull(PerkOf(host, "magnet"));
        Assert.Contains("The perk 'magnet' (Magnet) is removed.", Summary(proposed));

        await ConfirmAsync(client, "remove_perk", arguments, proposed);

        Assert.Null(PerkOf(host, "magnet"));
        var read = Json(await client.CallToolAsync("gameplay_config", Args(("part", "perks"))));
        Assert.DoesNotContain(read.GetProperty("perks").EnumerateArray(), perk => perk.GetProperty("id").GetString() == "magnet");
    }

    [Fact]
    public async Task RemovePerk_ThatAPrizeGives_IsRefusedWithTheWordsOfTheGameplayTabsSave()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var prize = host.Store.Current.Config.Prize.Definitions()[0].Id;
        await TwoCallsAsync(client, "change_prize", Args(("prizeId", prize), ("changes", new Dictionary<string, object> { ["grantsPerk"] = "magnet" })));
        var before = host.Store.Current.Revision;

        var answer = await RefusedAsync(client, "remove_perk", Args(("perkId", "magnet")));

        var page = await RouteRefusalAsync(host, config => config with { Perks = config.Perks with { Perks = config.Perks.Perks.Where(perk => perk.Id != "magnet").ToList() } });
        Assert.Contains("which does not exist", page);
        Assert.Contains(page, answer);
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Fact]
    public async Task RemovePerk_AnUnknownOne_OrTheLastOne_IsRefused()
    {
        await using var host = await McpTestHost.StartAsync();
        var config = host.Store.Current.Config;
        host.Store.Update(config with { Perks = config.Perks with { Perks = [config.Perks.Perks.Single(perk => perk.Id == "magnet")] } });
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;

        var unknown = await RefusedAsync(client, "remove_perk", Args(("perkId", "nope")));
        var last = await RefusedAsync(client, "remove_perk", Args(("perkId", "magnet")));

        Assert.Contains("There is no perk 'nope'", unknown);
        Assert.Contains("last perk", last);
        Assert.Equal(before, host.Store.Current.Revision);
    }

    // change_perk: its texts and its effects

    [Fact]
    public async Task ChangePerk_ChangesItsNameIconAndDescription_AndItsWholeListOfEffects()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var arguments = Args(("perkId", "stormproof"),
            ("changes", new Dictionary<string, object> { ["name"] = "Storm coat", ["icon"] = "game-icons:lightning-shield", ["description"] = "Lightning hurts less." }),
            ("effects", new[] { Effect("EventResistance", 0.4, "lightning"), Effect("Armor", 0.1) }));

        var proposed = await ProposeAsync(client, "change_perk", arguments);

        var summary = Summary(proposed);
        Assert.Contains("Perk 'stormproof': name from \"Stormproof\" to \"Storm coat\".", summary);
        Assert.Contains("Perk 'stormproof': effects from EventResistance 0.3 to EventResistance:lightning 0.4, Armor 0.1.", summary);
        Assert.Equal("Stormproof", PerkOf(host, "stormproof")!.Name);

        await ConfirmAsync(client, "change_perk", arguments, proposed);

        var perk = PerkOf(host, "stormproof")!;
        Assert.Equal(("Storm coat", "game-icons:lightning-shield", "Lightning hurts less."), (perk.Name, perk.Icon, perk.Description));
        Assert.Equal([(PerkEffect.EventResistance, 0.4, "lightning"), (PerkEffect.Armor, 0.1, (string?)null)], perk.AllEffects().Select(effect => (effect.Effect, effect.Amount, effect.Target)));
        var read = Json(await client.CallToolAsync("gameplay_config", Args(("part", "perk"), ("id", "stormproof"))));
        Assert.Equal("Storm coat", read.GetProperty("settings").GetProperty("name").GetString());
        Assert.Equal(2, read.GetProperty("effects").GetArrayLength());
    }

    [Fact]
    public async Task ChangePerk_StillRefusesItsIdAndScript_AndEffectsWithEffectAmounts()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;

        var id = await RefusedAsync(client, "change_perk", Args(("perkId", "magnet"), ("changes", new Dictionary<string, object> { ["id"] = "other" })));
        var script = await RefusedAsync(client, "change_perk", Args(("perkId", "magnet"), ("changes", new Dictionary<string, object> { ["script"] = "while(true){}" })));
        var both = await RefusedAsync(client, "change_perk", Args(("perkId", "magnet"), ("effects", new[] { Effect("Magnet", 70) }),
            ("effectAmounts", new Dictionary<string, double> { ["Magnet"] = 80 })));

        Assert.Contains("has no setting 'id'", id);
        Assert.Contains("has no setting 'script'", script);
        Assert.Contains("effects or effectAmounts", both);
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Fact]
    public async Task ChangePerk_AnIconTheGameCannotDraw_IsRefusedWithTheWordsOfTheGameplayTabsSave()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;

        var answer = await RefusedAsync(client, "change_perk", Args(("perkId", "magnet"), ("changes", new Dictionary<string, object> { ["icon"] = "not an icon" })));

        var page = await RouteRefusalAsync(host, config => config with
        {
            Perks = config.Perks with { Perks = config.Perks.Perks.Select(perk => perk.Id == "magnet" ? perk with { Icon = "not an icon" } : perk).ToList() },
        });
        Assert.Contains("icon must be an icon name", page);
        Assert.Contains(page, answer);
        Assert.Equal(before, host.Store.Current.Revision);
    }

    // add_prize and remove_prize

    [Fact]
    public async Task AddPrize_TheFirstCallChangesNothing_TheSecondAddsIt_AndGameplayConfigShowsIt()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;
        var arguments = Args(("prizeId", "ruby"), ("name", "Ruby"), ("settings", new Dictionary<string, object> { ["color"] = "#e0115f", ["value"] = 40 }));

        var proposed = await ProposeAsync(client, "add_prize", arguments);

        Assert.Equal(before, host.Store.Current.Revision);
        Assert.Null(PrizeOf(host, "ruby"));
        Assert.Contains("A new kind of prize 'ruby' named \"Ruby\"", Summary(proposed));

        await ConfirmAsync(client, "add_prize", arguments, proposed);

        var prize = PrizeOf(host, "ruby")!;
        Assert.Equal(("Ruby", "#e0115f", 40L, 60, true), (prize.Name, prize.Color, prize.Value, prize.SpawnIntervalSeconds, prize.Enabled));
        var read = Json(await client.CallToolAsync("gameplay_config", Args(("part", "prizes"))));
        Assert.Contains(read.GetProperty("prizes").EnumerateArray(), item => item.GetProperty("id").GetString() == "ruby" && item.GetProperty("color").GetString() == "#e0115f");
    }

    [Fact]
    public async Task AddPrize_ThatTheValidationRefuses_IsRefusedWithTheWordsOfTheGameplayTabsSave()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var before = host.Store.Current.Revision;

        var colour = await RefusedAsync(client, "add_prize", Args(("prizeId", "ruby"), ("name", "Ruby"), ("settings", new Dictionary<string, object> { ["color"] = "red" })));
        var maze = await RefusedAsync(client, "add_prize", Args(("prizeId", MazeOptions.PrizeId), ("name", "Mine")));
        var taken = await RefusedAsync(client, "add_prize", Args(("prizeId", host.Store.Current.Config.Prize.Definitions()[0].Id.ToUpperInvariant()), ("name", "Again")));
        var rewards = await RefusedAsync(client, "add_prize", Args(("prizeId", "ruby"), ("name", "Ruby"), ("settings", new Dictionary<string, object> { ["rewardIds"] = new[] { "x" } })));

        var page = await RouteRefusalAsync(host, config => config with
        {
            Prize = config.Prize with { Prizes = [.. config.Prize.Definitions(), new PrizeDefinition { Id = "ruby", Name = "Ruby", Color = "red" }] },
        });
        Assert.Contains("the colour must be six hex digits", page);
        Assert.Contains(page, colour);
        Assert.Contains("is the maze's own", maze);
        Assert.Contains("already", taken);
        Assert.Contains("has no setting 'rewardIds'", rewards);
        Assert.Equal(before, host.Store.Current.Revision);
    }

    [Fact]
    public async Task AddPrize_PastTheMostKinds_IsRefusedWithTheWordsOfTheGameplayTabsSave()
    {
        await using var host = await McpTestHost.StartAsync();
        var config = host.Store.Current.Config;
        var most = Enumerable.Range(1, PrizeRules.MaxKinds).Select(number => new PrizeDefinition { Id = $"kind-{number}", Name = $"Kind {number}" }).ToList();
        host.Store.Update(config with { Prize = config.Prize with { Prizes = most } });
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var answer = await RefusedAsync(client, "add_prize", Args(("prizeId", "one-more"), ("name", "One more")));

        var page = await RouteRefusalAsync(host, current => current with { Prize = current.Prize with { Prizes = [.. current.Prize.Definitions(), new PrizeDefinition { Id = "one-more", Name = "One more" }] } });
        Assert.Contains(page, answer);
    }

    [Fact]
    public async Task RemovePrize_TheFirstCallChangesNothing_TheSecondRemovesIt_ButNeverTheLastKind()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        await TwoCallsAsync(client, "add_prize", Args(("prizeId", "ruby"), ("name", "Ruby")));
        var others = host.Store.Current.Config.Prize.Definitions().Where(prize => prize.Id != "ruby").Select(prize => prize.Id).ToList();
        var before = host.Store.Current.Revision;

        var proposed = await ProposeAsync(client, "remove_prize", Args(("prizeId", "ruby")));

        Assert.Equal(before, host.Store.Current.Revision);
        Assert.Contains("The kind of prize 'ruby' (Ruby) is removed.", Summary(proposed));
        await ConfirmAsync(client, "remove_prize", Args(("prizeId", "ruby")), proposed);
        Assert.Null(PrizeOf(host, "ruby"));
        var read = Json(await client.CallToolAsync("gameplay_config", Args(("part", "prizes"))));
        Assert.DoesNotContain(read.GetProperty("prizes").EnumerateArray(), item => item.GetProperty("id").GetString() == "ruby");

        foreach (var other in others.Skip(1)) await TwoCallsAsync(client, "remove_prize", Args(("prizeId", other)));
        var last = await RefusedAsync(client, "remove_prize", Args(("prizeId", others[0])));
        var unknown = await RefusedAsync(client, "remove_prize", Args(("prizeId", "nope")));

        Assert.Contains("last kind of prize", last);
        Assert.Contains("There is no prize 'nope'", unknown);
        Assert.NotNull(PrizeOf(host, others[0]));
    }

    // the read key

    [Fact]
    public async Task AReadKey_CannotAddChangeOrRemoveAPerkOrAPrize_AndNothingChanges()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);
        var before = host.Store.Current.Revision;
        var calls = new (string Tool, Dictionary<string, object?> Arguments)[]
        {
            ("add_perk", Glow()),
            ("remove_perk", Args(("perkId", "magnet"))),
            ("change_perk", Args(("perkId", "magnet"), ("changes", new Dictionary<string, object> { ["name"] = "Pull" }))),
            ("add_prize", Args(("prizeId", "ruby"), ("name", "Ruby"))),
            ("remove_prize", Args(("prizeId", "ruby"))),
        };

        foreach (var (tool, arguments) in calls)
        {
            var result = await client.CallToolAsync(tool, arguments);
            Assert.True(result.IsError, tool);
            Assert.Contains("MCP admin key", McpTestHost.TextOf(result));
        }

        Assert.Equal(before, host.Store.Current.Revision);
    }
}
