using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Rooms;
using Domain.Game.Rules;
using Library.Commons.Api.Entities.Requests.Room;
using Library.Commons.Game.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using NSubstitute;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// The custom event tools of the MCP server (docs/MCP.md, docs/CUSTOM_EVENTS.md): what they read, the check, the two-call writes, and above all that the MCP admin
/// key is not the owner: it never puts an event Live nor changes a Live one, and the answer is the service's own <c>ownerOnly</c> in plain words.
/// </summary>
public sealed class McpCustomEventTests
{
    private const string OwnerOnly = "Only the owner can put an event live for every room: do it on the admin page with the site's admin key. Nothing was changed.";
    private const string BaseUrl = "http://game-1.internal:8080";
    private static readonly CustomEventActor Owner = new(IsOwner: true);

    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(ModelContextProtocol.Protocol.CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private static Dictionary<string, object?> Rush(string status = "Trial") => new()
    {
        ["id"] = "gold-rush", ["status"] = status, ["nameEn"] = "Gold rush", ["radius"] = 400, ["durationSeconds"] = 40,
        ["textEn"] = "{n}: gold falls on the circle, {s}s",
        ["effects"] = new[] { new Dictionary<string, object?> { ["block"] = "FoodRain", ["perSecond"] = 12, ["valueFactor"] = 4 } },
    };

    private static CustomEventDefinition RushRecipe(CustomEventStatus status) => new()
    {
        Id = "gold-rush", Status = status, NameEn = "Gold rush", Radius = 400, DurationSeconds = 40, TextEn = "{n}: gold falls on the circle, {s}s",
        Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 12, ValueFactor = 4 }],
    };

    private static CustomEventsAdmin Events(McpTestHost host) => host.Services.GetRequiredService<CustomEventsAdmin>();

    private static async Task<JsonElement> ConfirmAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var proposed = await client.CallToolAsync(tool, arguments);
        Assert.True(proposed.IsError is not true, McpTestHost.TextOf(proposed));
        Assert.Equal("needs_confirmation", Json(proposed).GetProperty("status").GetString());
        var applied = await client.CallToolAsync(tool, new Dictionary<string, object?>(arguments) { ["confirm"] = Json(proposed).GetProperty("confirmToken").GetString() });
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
        return Json(applied);
    }

    private sealed record Rooms(Guid Public, Guid Private);

    private static Rooms SeedRooms(McpTestHost host, string privateGameplayMode = "survival")
    {
        var rooms = new Rooms(Guid.NewGuid(), Guid.NewGuid());
        host.Services.GetRequiredService<RoomRegistry>().Update(new RoomHeartbeatRequest
        {
            GameServerUrl = BaseUrl + "/game", BaseUrl = BaseUrl,
            Rooms =
            [
                new RoomSummary { Id = rooms.Public, Name = "Main", Players = 1, Snakes = 6, MaxPlayers = 0, Capacity = 30, CreatedAt = host.Time.GetUtcNow() },
                new RoomSummary
                {
                    Id = rooms.Private, Code = "QWE234", Name = "Vini's room", IsPrivate = true, Players = 2, Snakes = 2, MaxPlayers = 4, CreatedAt = host.Time.GetUtcNow(),
                    Gameplay = new RoomGameplay { Mode = privateGameplayMode == "survival" ? GameMode.Survival : GameMode.Normal }.ToMap().ToDictionary(pair => pair.Key, pair => pair.Value),
                },
            ],
        });
        return rooms;
    }

    // Reading

    [Theory]
    [InlineData(McpTestHost.ReadKey)]
    [InlineData(McpTestHost.AdminKey)]
    public async Task CustomEvents_ListsEachWithItsNamesStatusAndCost_ForBothKeys(string key)
    {
        await using var host = await McpTestHost.StartAsync();
        Events(host).Save(RushRecipe(CustomEventStatus.Trial) with { NamePt = "Corrida do ouro" }, Owner);
        await using var client = await host.ClientAsync(key);

        var list = Json(await client.CallToolAsync("custom_events", Args()));

        Assert.Equal(1, list.GetProperty("total").GetInt32());
        var one = list.GetProperty("events")[0];
        Assert.Equal("gold-rush", one.GetProperty("id").GetString());
        Assert.Equal("Gold rush", one.GetProperty("nameEn").GetString());
        Assert.Equal("Corrida do ouro", one.GetProperty("namePt").GetString());
        Assert.Equal("Trial", one.GetProperty("status").GetString());
        Assert.True(one.GetProperty("danger").GetInt32() >= 0);
        Assert.True(one.TryGetProperty("cost", out _));
    }

    [Fact]
    public async Task CustomEvents_ArePaged()
    {
        await using var host = await McpTestHost.StartAsync();
        foreach (var id in new[] { "event-a", "event-b", "event-c" }) Events(host).Save(RushRecipe(CustomEventStatus.Off) with { Id = id }, Owner);
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var page = Json(await client.CallToolAsync("custom_events", Args(("skip", 1), ("take", 1))));

        Assert.Equal(3, page.GetProperty("total").GetInt32());
        Assert.Equal("event-b", Assert.Single(page.GetProperty("events").EnumerateArray()).GetProperty("id").GetString());
    }

    [Fact]
    public async Task CustomEvent_GivesOneInFull_AndAnUnknownIdListsTheIds()
    {
        await using var host = await McpTestHost.StartAsync();
        Events(host).Save(RushRecipe(CustomEventStatus.Trial), Owner);
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var found = Json(await client.CallToolAsync("custom_event", Args(("id", "GOLD-RUSH"))));
        var missing = await client.CallToolAsync("custom_event", Args(("id", "nope")));

        Assert.Equal(400, found.GetProperty("event").GetProperty("radius").GetInt32());
        Assert.Equal("FoodRain", found.GetProperty("event").GetProperty("effects")[0].GetProperty("block").GetString());
        Assert.True(missing.IsError);
        Assert.Contains("gold-rush", McpTestHost.TextOf(missing));
    }

    [Fact]
    public async Task CustomEventOptions_TeachAnAssistantWhatAValidRecipeIs_AndItsExampleIsValid()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var options = Json(await client.CallToolAsync("custom_event_options", Args()));

        Assert.Contains("shower", options.GetProperty("sounds").EnumerateArray().Select(sound => sound.GetString()));
        Assert.Contains("Armor", options.GetProperty("areaEffects").EnumerateArray().Select(effect => effect.GetProperty("effect").GetString()));
        Assert.Equal(new[] { "Off", "Trial", "Live" }, options.GetProperty("statuses").EnumerateArray().Select(status => status.GetString()));
        Assert.Equal(new[] { "Strikes", "FoodRain", "AreaEffect" }, options.GetProperty("blocks").EnumerateArray().Select(block => block.GetProperty("block").GetString()));
        Assert.Equal(CustomEventLimits.MaxDurationSeconds, options.GetProperty("limits").GetProperty("maxDurationSeconds").GetInt32());
        Assert.Equal(CustomEventLimits.MaxEffects, options.GetProperty("limits").GetProperty("maxEffects").GetInt32());
        Assert.Contains("Live", options.GetProperty("thisKey").GetProperty("mayNot").GetString());
        Assert.Empty(Events(host).Check(JsonSerializer.Deserialize<CustomEventDefinition>(options.GetProperty("exampleRecipe").GetRawText(), GameplayConfig.Json)!));
    }

    // The check

    [Fact]
    public async Task CheckCustomEvent_AnswersWithTheServersReasonsAndCost_AndChangesNothing()
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current.Revision;
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var bad = Rush();
        bad["durationSeconds"] = 1;
        bad["colour"] = "gold";

        var good = Json(await client.CallToolAsync("check_custom_event", Args(("recipe", Rush()))));
        var refused = Json(await client.CallToolAsync("check_custom_event", Args(("recipe", bad))));

        Assert.True(good.GetProperty("valid").GetBoolean());
        Assert.Empty(good.GetProperty("problems").EnumerateArray());
        Assert.True(good.GetProperty("cost").GetProperty("danger").GetInt32() >= 0);
        Assert.False(refused.GetProperty("valid").GetBoolean());
        var problems = refused.GetProperty("problems").EnumerateArray().Select(problem => problem.GetString()!).ToList();
        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, problem => problem.Contains("colour must be written #rrggbb"));
        Assert.Equal(before, host.Store.Current.Revision);
        Assert.Empty(host.Store.Current.Config.CustomEvents);
    }

    [Fact]
    public async Task CheckCustomEvent_RefusesAFieldItDoesNotKnow_InsteadOfIgnoringIt()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var typo = Rush();
        typo["durationSecond"] = 10;
        var effectTypo = Rush();
        effectTypo["effects"] = new[] { new Dictionary<string, object?> { ["block"] = "FoodRain", ["persecond"] = 2, ["speed"] = 3 } };

        var first = await client.CallToolAsync("check_custom_event", Args(("recipe", typo)));
        var second = await client.CallToolAsync("check_custom_event", Args(("recipe", effectTypo)));
        var notAnEvent = await client.CallToolAsync("check_custom_event", Args(("recipe", new Dictionary<string, object?> { ["status"] = "sideways" })));

        Assert.True(first.IsError);
        Assert.Contains("durationSecond", McpTestHost.TextOf(first));
        Assert.Contains("durationSeconds", McpTestHost.TextOf(first));
        Assert.True(second.IsError);
        Assert.Contains("speed", McpTestHost.TextOf(second));
        Assert.True(notAnEvent.IsError);
        Assert.Contains("could not be read", McpTestHost.TextOf(notAnEvent));
    }

    // Saving

    [Fact]
    public async Task SaveCustomEvent_NewEvent_ShowsNameWhereHowLongAndEachEffect_AndSavesItOnlyOnTheSecondCall()
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current.Revision;
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var proposed = Json(await client.CallToolAsync("save_custom_event", Args(("recipe", Rush()))));

        Assert.Equal("needs_confirmation", proposed.GetProperty("status").GetString());
        var summary = proposed.GetProperty("summary").EnumerateArray().Select(line => line.GetString()!).ToList();
        Assert.Contains("New custom event 'Gold rush' (id gold-rush), status Trial", summary[0]);
        Assert.Contains(summary, line => line.Contains("circle of radius 400"));
        Assert.Contains(summary, line => line.Contains("on for 40 seconds"));
        Assert.Contains(summary, line => line.StartsWith("Effect 1: food rain") && line.Contains("12 foods a second") && line.Contains("worth 4"));
        Assert.Contains(summary, line => line.StartsWith("Cost:"));
        Assert.Equal(before, host.Store.Current.Revision);
        Assert.Empty(host.Store.Current.Config.CustomEvents);

        var applied = Json(await client.CallToolAsync("save_custom_event", Args(("recipe", Rush()), ("confirm", proposed.GetProperty("confirmToken").GetString()))));

        Assert.Equal("applied", applied.GetProperty("status").GetString());
        var saved = Assert.Single(host.Store.Current.Config.CustomEvents);
        Assert.Equal("Gold rush", saved.NameEn);
        Assert.Equal(CustomEventStatus.Trial, saved.Status);
        Assert.Equal(host.Store.Current.Revision, applied.GetProperty("revision").GetString());
        var log = Assert.Single(host.Logs.Lines, line => line.StartsWith("MCP custom event change"));
        Assert.Contains("admin-1", log);
        Assert.Contains("save_custom_event", log);
        Assert.DoesNotContain(McpTestHost.AdminKey, string.Join("\n", host.Logs.Lines));
        Assert.DoesNotContain(proposed.GetProperty("confirmToken").GetString()!, string.Join("\n", host.Logs.Lines));
    }

    [Fact]
    public async Task SaveCustomEvent_ChangedEvent_ShowsOldToNewForEachChangedField()
    {
        await using var host = await McpTestHost.StartAsync();
        Events(host).Save(RushRecipe(CustomEventStatus.Trial), Owner);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var changed = Rush();
        changed["durationSeconds"] = 60;
        changed["nameEn"] = "Big gold rush";
        changed["effects"] = new[] { new Dictionary<string, object?> { ["block"] = "FoodRain", ["perSecond"] = 10, ["valueFactor"] = 4 } };

        var applied = await ConfirmAsync(client, "save_custom_event", Args(("recipe", changed)));

        var summary = applied.GetProperty("summary").EnumerateArray().Select(line => line.GetString()!).ToList();
        Assert.Contains("Event 'gold-rush': durationSeconds from 40 to 60.", summary);
        Assert.Contains("Event 'gold-rush': nameEn from \"Gold rush\" to \"Big gold rush\".", summary);
        Assert.Contains(summary, line => line.Contains("effect 1 changed from") && line.Contains("12 foods a second") && line.Contains("10 foods a second"));
        Assert.DoesNotContain(summary, line => line.Contains("radius"));
        Assert.Equal(60, Events(host).Get("gold-rush")!.DurationSeconds);
    }

    [Fact]
    public async Task SaveCustomEvent_SavingTheSameEvent_SaysNothingWouldChange_AndGivesNoToken()
    {
        await using var host = await McpTestHost.StartAsync();
        Events(host).Save(RushRecipe(CustomEventStatus.Trial), Owner);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var result = Json(await client.CallToolAsync("save_custom_event", Args(("recipe", Rush()))));

        Assert.Equal("unchanged", result.GetProperty("status").GetString());
        Assert.False(result.TryGetProperty("confirmToken", out _));
    }

    [Fact]
    public async Task SaveCustomEvent_ARecipeThatDoesNotHoldUp_IsRefusedWithTheServersReasons_AndGivesNoToken()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var bad = Rush();
        bad["durationSeconds"] = 1;

        var result = await client.CallToolAsync("save_custom_event", Args(("recipe", bad)));

        Assert.True(result.IsError);
        var text = McpTestHost.TextOf(result);
        Assert.Contains("Event 'gold-rush'", text);
        Assert.Contains("Nothing was changed", text);
        Assert.Empty(host.Store.Current.Config.CustomEvents);
    }

    // The owner is not the MCP key

    [Fact]
    public async Task SaveCustomEvent_LiveIsTheOwners_TheMcpAdminKeyIsNotTheOwner()
    {
        await using var host = await McpTestHost.StartAsync();
        var before = host.Store.Current.Revision;
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var result = await client.CallToolAsync("save_custom_event", Args(("recipe", Rush("Live"))));

        Assert.True(result.IsError);
        Assert.Equal(OwnerOnly, McpTestHost.TextOf(result));
        Assert.Equal(before, host.Store.Current.Revision);
        Assert.Empty(host.Store.Current.Config.CustomEvents);
        Assert.Equal(0, host.Services.GetRequiredService<McpConfirmTokens>().Live);
    }

    [Fact]
    public async Task SaveCustomEvent_ChangingALiveEvent_IsTheOwners()
    {
        await using var host = await McpTestHost.StartAsync();
        Events(host).Save(RushRecipe(CustomEventStatus.Live), Owner);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var changed = Rush("Live");
        changed["radius"] = 300;

        var result = await client.CallToolAsync("save_custom_event", Args(("recipe", changed)));
        var toTrial = await ConfirmAsync(client, "save_custom_event", Args(("recipe", Rush("Trial"))));

        Assert.True(result.IsError);
        Assert.Equal(OwnerOnly, McpTestHost.TextOf(result));
        Assert.Equal("applied", toTrial.GetProperty("status").GetString());
        Assert.Equal(CustomEventStatus.Trial, Events(host).Get("gold-rush")!.Status);
        Assert.Equal(400, Events(host).Get("gold-rush")!.Radius);
    }

    [Fact]
    public async Task SetCustomEventStatus_AnAdminKeyKeepsEventsOffOrTrial_AndTakesOneOffLive_ButNeverPutsOneLive()
    {
        await using var host = await McpTestHost.StartAsync();
        Events(host).Save(RushRecipe(CustomEventStatus.Off), Owner);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var trial = await ConfirmAsync(client, "set_custom_event_status", Args(("id", "gold-rush"), ("status", "trial")));
        var live = await client.CallToolAsync("set_custom_event_status", Args(("id", "gold-rush"), ("status", "Live")));

        Assert.Equal("Event 'gold-rush': status from Off to Trial.", trial.GetProperty("summary")[0].GetString());
        Assert.True(live.IsError);
        Assert.Equal(OwnerOnly, McpTestHost.TextOf(live));
        Assert.Equal(CustomEventStatus.Trial, Events(host).Get("gold-rush")!.Status);

        Events(host).SetStatus("gold-rush", CustomEventStatus.Live, Owner);
        var off = await ConfirmAsync(client, "set_custom_event_status", Args(("id", "gold-rush"), ("status", "off")));

        Assert.Equal("applied", off.GetProperty("status").GetString());
        Assert.Equal(CustomEventStatus.Off, Events(host).Get("gold-rush")!.Status);
    }

    [Fact]
    public async Task SetCustomEventStatus_UnknownIdOrStatus_IsRefusedInPlainWords()
    {
        await using var host = await McpTestHost.StartAsync();
        Events(host).Save(RushRecipe(CustomEventStatus.Off), Owner);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var noEvent = await client.CallToolAsync("set_custom_event_status", Args(("id", "nope"), ("status", "off")));
        var noStatus = await client.CallToolAsync("set_custom_event_status", Args(("id", "gold-rush"), ("status", "sideways")));
        var same = Json(await client.CallToolAsync("set_custom_event_status", Args(("id", "gold-rush"), ("status", "off"))));

        Assert.True(noEvent.IsError);
        Assert.Contains("gold-rush", McpTestHost.TextOf(noEvent));
        Assert.True(noStatus.IsError);
        Assert.Contains("off, trial or live", McpTestHost.TextOf(noStatus));
        Assert.Equal("unchanged", same.GetProperty("status").GetString());
    }

    [Fact]
    public async Task TheOwnerOnlyRule_AlsoHoldsAtTheSecondCall_BecauseTheServiceDecidesThere()
    {
        await using var host = await McpTestHost.StartAsync();
        var writes = host.Services.GetRequiredService<McpCustomEventWrites>();
        var caller = new McpAccess(McpLevel.Admin, "admin-1");
        var plan = new CustomEventPlan(["Put it live."], (events, _) => Task.FromResult(events.Save(RushRecipe(CustomEventStatus.Live), McpCustomEventWrites.Actor)));

        var proposed = await writes.RunAsync(caller, "save_custom_event", new { id = "x" }, null, _ => plan);
        var applied = await writes.RunAsync(caller, "save_custom_event", new { id = "x" }, Json(proposed).GetProperty("confirmToken").GetString(), _ => plan);

        Assert.True(applied.IsError);
        Assert.Equal(OwnerOnly, McpTestHost.TextOf(applied));
        Assert.Empty(host.Store.Current.Config.CustomEvents);
    }

    // Deleting

    [Fact]
    public async Task DeleteCustomEvent_ShowsWhatGoes_AndRemovesItOnTheSecondCall()
    {
        await using var host = await McpTestHost.StartAsync();
        Events(host).Save(RushRecipe(CustomEventStatus.Trial), Owner);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var proposed = Json(await client.CallToolAsync("delete_custom_event", Args(("id", "gold-rush"))));

        Assert.Contains("Delete custom event 'Gold rush' (id gold-rush)", proposed.GetProperty("summary")[0].GetString());
        Assert.NotNull(Events(host).Get("gold-rush"));

        var applied = await ConfirmAsync(client, "delete_custom_event", Args(("id", "gold-rush")));

        Assert.Equal("applied", applied.GetProperty("status").GetString());
        Assert.Null(Events(host).Get("gold-rush"));
        var missing = await client.CallToolAsync("delete_custom_event", Args(("id", "gold-rush")));
        Assert.True(missing.IsError);
    }

    // Starting now

    [Fact]
    public async Task StartCustomEvent_StartsInAPublicRoomByItsName_OrByTheIdTheRoomsToolGives()
    {
        await using var host = await McpTestHost.StartAsync();
        var rooms = SeedRooms(host);
        Events(host).Save(RushRecipe(CustomEventStatus.Trial), Owner);
        host.Servers.TriggerEventAsync(BaseUrl, rooms.Public, "custom:gold-rush", Arg.Any<CancellationToken>()).Returns(ServerCall.Done);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var listed = Json(await client.CallToolAsync("rooms", Args()));
        var id = listed.GetProperty("publicRooms")[0].GetProperty("id").GetString();

        var byName = await ConfirmAsync(client, "start_custom_event", Args(("id", "gold-rush"), ("room", "main")));
        var byId = await ConfirmAsync(client, "start_custom_event", Args(("id", "gold-rush"), ("room", id)));

        Assert.Equal(rooms.Public.ToString(), id);
        Assert.Contains("public room 'Main'", byName.GetProperty("summary")[0].GetString());
        Assert.Equal("applied", byId.GetProperty("status").GetString());
        await host.Servers.Received(2).TriggerEventAsync(BaseUrl, rooms.Public, "custom:gold-rush", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartCustomEvent_APrivateRoom_IsTakenByIdOnly_AndItsNameAndCodeNeverComeBack()
    {
        await using var host = await McpTestHost.StartAsync();
        var rooms = SeedRooms(host);
        Events(host).Save(RushRecipe(CustomEventStatus.Trial), Owner);
        host.Servers.TriggerEventAsync(BaseUrl, rooms.Private, "custom:gold-rush", Arg.Any<CancellationToken>()).Returns(ServerCall.Done);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var byName = await client.CallToolAsync("start_custom_event", Args(("id", "gold-rush"), ("room", "Vini's room")));
        var byCode = await client.CallToolAsync("start_custom_event", Args(("id", "gold-rush"), ("room", "QWE234")));
        var proposed = await client.CallToolAsync("start_custom_event", Args(("id", "gold-rush"), ("room", rooms.Private.ToString())));
        var applied = await client.CallToolAsync("start_custom_event", Args(("id", "gold-rush"), ("room", rooms.Private.ToString()),
            ("confirm", Json(proposed).GetProperty("confirmToken").GetString())));

        Assert.True(byName.IsError);
        Assert.True(byCode.IsError);
        Assert.DoesNotContain("Vini", McpTestHost.TextOf(byName) + McpTestHost.TextOf(byCode));
        Assert.DoesNotContain("QWE234", McpTestHost.TextOf(byName) + McpTestHost.TextOf(byCode));
        Assert.Contains("a private room", McpTestHost.TextOf(proposed));
        foreach (var text in new[] { McpTestHost.TextOf(proposed), McpTestHost.TextOf(applied), string.Join("\n", host.Logs.Lines) })
        {
            Assert.DoesNotContain("Vini", text);
            Assert.DoesNotContain("QWE234", text);
        }
        Assert.True(applied.IsError is not true, McpTestHost.TextOf(applied));
    }

    [Fact]
    public async Task StartCustomEvent_FirstCallStartsNothing_AndWhatTheServerRefusesIsSaidInPlainWords()
    {
        await using var host = await McpTestHost.StartAsync();
        var rooms = SeedRooms(host);
        Events(host).Save(RushRecipe(CustomEventStatus.Trial), Owner);
        host.Servers.TriggerEventAsync(BaseUrl, rooms.Public, "custom:gold-rush", Arg.Any<CancellationToken>()).Returns(ServerCall.Refused, ServerCall.Unreachable);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var arguments = Args(("id", "gold-rush"), ("room", "Main"));

        var proposed = await client.CallToolAsync("start_custom_event", arguments);
        await host.Servers.DidNotReceiveWithAnyArgs().TriggerEventAsync(default!, default, default!, default);
        var refused = await client.CallToolAsync("start_custom_event", new Dictionary<string, object?>(arguments) { ["confirm"] = Json(proposed).GetProperty("confirmToken").GetString() });
        var proposedAgain = await client.CallToolAsync("start_custom_event", arguments);
        var unreachable = await client.CallToolAsync("start_custom_event", new Dictionary<string, object?>(arguments) { ["confirm"] = Json(proposedAgain).GetProperty("confirmToken").GetString() });

        Assert.True(refused.IsError);
        Assert.Contains("cannot start in that room just now", McpTestHost.TextOf(refused));
        Assert.Contains("switched on", McpTestHost.TextOf(refused));
        Assert.True(unreachable.IsError);
        Assert.Contains("game server could not be reached", McpTestHost.TextOf(unreachable));
    }

    [Fact]
    public async Task StartCustomEvent_AnOffEvent_AnUnknownEventOrRoom_AreRefusedAtTheFirstCall()
    {
        await using var host = await McpTestHost.StartAsync();
        SeedRooms(host);
        Events(host).Save(RushRecipe(CustomEventStatus.Off), Owner);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var off = await client.CallToolAsync("start_custom_event", Args(("id", "gold-rush"), ("room", "Main")));
        var noEvent = await client.CallToolAsync("start_custom_event", Args(("id", "nope"), ("room", "Main")));
        var noRoom = await client.CallToolAsync("start_custom_event", Args(("id", "gold-rush"), ("room", Guid.NewGuid().ToString())));

        Assert.True(off.IsError);
        Assert.Contains("Off", McpTestHost.TextOf(off));
        Assert.True(noEvent.IsError);
        Assert.True(noRoom.IsError);
        Assert.Contains("rooms tool", McpTestHost.TextOf(noRoom));
    }

    // The two calls, as for every write

    [Fact]
    public async Task ATokenForOneCustomEventChange_CannotApplyAnother_AndNotAfterTheConfigChanged()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);
        var token = Json(await client.CallToolAsync("save_custom_event", Args(("recipe", Rush())))).GetProperty("confirmToken").GetString();
        var other = Rush();
        other["radius"] = 500;

        var otherChange = await client.CallToolAsync("save_custom_event", Args(("recipe", other), ("confirm", token)));

        Assert.True(otherChange.IsError);
        Assert.Contains("another change", McpTestHost.TextOf(otherChange));
        Assert.Empty(host.Store.Current.Config.CustomEvents);

        var second = Json(await client.CallToolAsync("save_custom_event", Args(("recipe", Rush())))).GetProperty("confirmToken").GetString();
        host.Store.Update(host.Store.Current.Config);
        var stale = await client.CallToolAsync("save_custom_event", Args(("recipe", Rush()), ("confirm", second)));

        Assert.True(stale.IsError);
        Assert.Contains("changed since", McpTestHost.TextOf(stale));
        Assert.Empty(host.Store.Current.Config.CustomEvents);
    }

    [Fact]
    public async Task AReadKey_CannotCallAnyCustomEventWriteTool_AndNothingChanges()
    {
        await using var host = await McpTestHost.StartAsync();
        var rooms = SeedRooms(host);
        Events(host).Save(RushRecipe(CustomEventStatus.Trial), Owner);
        var before = host.Store.Current.Revision;
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var calls = new[]
        {
            ("check_custom_event", Args(("recipe", Rush()))),
            ("save_custom_event", Args(("recipe", Rush("Off")))),
            ("set_custom_event_status", Args(("id", "gold-rush"), ("status", "off"))),
            ("delete_custom_event", Args(("id", "gold-rush"))),
            ("start_custom_event", Args(("id", "gold-rush"), ("room", rooms.Public.ToString()))),
        };
        foreach (var (tool, arguments) in calls)
        {
            var result = await client.CallToolAsync(tool, arguments);
            Assert.True(result.IsError, tool);
            Assert.Contains("MCP admin key", McpTestHost.TextOf(result));
        }

        Assert.Equal(before, host.Store.Current.Revision);
        Assert.Equal(CustomEventStatus.Trial, Events(host).Get("gold-rush")!.Status);
    }

    // The rooms tool and survival

    [Fact]
    public async Task Rooms_SaysWhetherARoomIsASurvivalRoom_WithoutRevealingAPrivateRoom()
    {
        await using var host = await McpTestHost.StartAsync();
        var rooms = SeedRooms(host);
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var text = McpTestHost.TextOf(await client.CallToolAsync("rooms", Args()));

        var listed = JsonDocument.Parse(text).RootElement;
        Assert.Equal("normal", listed.GetProperty("publicRooms")[0].GetProperty("mode").GetString());
        var survival = listed.GetProperty("privateRooms").GetProperty("listed")[0];
        Assert.Equal("survival", survival.GetProperty("mode").GetString());
        Assert.Equal(rooms.Private.ToString(), survival.GetProperty("id").GetString());
        Assert.False(survival.TryGetProperty("name", out _));
        Assert.DoesNotContain("Vini", text);
        Assert.DoesNotContain("QWE234", text);
    }

    [Theory]
    [InlineData(McpTestHost.ReadKey)]
    [InlineData(McpTestHost.AdminKey)]
    public async Task SurvivalSettings_GivesTheDefaultsOfTheModeClearlyLabelled_ForBothKeys(string key)
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(key);
        var defaults = new SurvivalOptions();

        var answer = Json(await client.CallToolAsync("survival_settings", Args()));

        Assert.Equal("defaults", answer.GetProperty("valuesAre").GetString());
        Assert.Contains("not a setting", answer.GetProperty("note").GetString());
        var settings = answer.GetProperty("settings");
        Assert.Equal(defaults.Cap, settings.GetProperty("cap").GetInt32());
        Assert.Equal(defaults.MiteSpeed, settings.GetProperty("miteSpeed").GetDouble());
        Assert.Equal(defaults.StartMass, settings.GetProperty("startMass").GetInt64());
        var onePerson = answer.GetProperty("enemiesAlive").GetProperty("onePerson").EnumerateArray().ToList();
        Assert.Equal(defaults.TargetStart, onePerson[0].GetProperty("alive").GetDouble());
        Assert.True(onePerson[^1].GetProperty("alive").GetInt32() > onePerson[0].GetProperty("alive").GetInt32());
    }
}
