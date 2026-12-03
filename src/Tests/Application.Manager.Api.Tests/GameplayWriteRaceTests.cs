using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SettingChange = Domain.Game.Settings.SettingChange;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The writes of the whole gameplay config are made on the revision they were worked out on, compared where the save happens
/// (<see cref="IGameplayConfigStore.UpdateIf"/>), so a change saved in between (a setting of the Rules tab, a rule mechanic) is never put back.
/// </summary>
public sealed class GameplayWriteRaceTests : IDisposable
{
    private static readonly GameSettingsActor Admin = new(GameSettingsChannels.Admin, "admin");

    private readonly PersistenceTestHost _database = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly RacingStore _store = new(new GameplayConfigStore());

    public void Dispose() => _database.Dispose();

    /// <summary>A store where another writer saves a change just before the next save, between the moment a writer read the config and its save.</summary>
    private sealed class RacingStore(GameplayConfigStore inner) : IGameplayConfigStore
    {
        public Action<GameplayConfigStore>? Before { get; set; }

        public GameplayConfigStore Inner => inner;

        public GameplayDocument Current => inner.Current;

        public GameplayDocument Update(GameplayConfig config)
        {
            Race();
            return inner.Update(config);
        }

        public GameplayDocument? UpdateIf(string expectedRevision, Func<GameplayConfig, GameplayConfig?> change)
        {
            Race();
            return inner.UpdateIf(expectedRevision, change);
        }

        private void Race()
        {
            var before = Before;
            Before = null;
            before?.Invoke(inner);
        }
    }

    /// <summary>The Rules tab saves snakeRules.shotCostMass 7 (through the settings service) on the store underneath.</summary>
    private static void RulesTabSaves(GameplayConfigStore store)
    {
        var outcome = new GameSettingsService(store).Change([new SettingChange("snakeRules.shotCostMass", JsonSerializer.SerializeToElement(7))],
            store.Current.Revision, Admin, isOwner: false);
        Assert.Equal(GameSettingsStatus.Saved, outcome.Status);
    }

    private static AdminGameplayController Controller(IGameplayConfigStore store, string body)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        return new AdminGameplayController(store) { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    private JsonObject Whole(int emptyMinutes)
    {
        var whole = JsonSerializer.SerializeToNode(_store.Current.Config, GameplayConfig.Json)!.AsObject();
        whole["rooms"]!["emptyPrivateRoomMinutes"] = emptyMinutes;
        return whole;
    }

    // PUT /admin/gameplay

    [Fact]
    public async Task Put_OnAStaleExpectedRevision_InTheQuery_Is409_AndSavesNothing()
    {
        var stale = _store.Current.Revision;
        RulesTabSaves(_store.Inner);
        var before = _store.Current.Revision;

        var result = await Controller(_store, Whole(12).ToJsonString()).Put(expectedRevision: stale);

        var conflict = Assert.IsType<ConflictObjectResult>(result);
        Assert.Contains("revisionChanged", JsonSerializer.Serialize(conflict.Value));
        Assert.Contains(before, JsonSerializer.Serialize(conflict.Value));
        Assert.Equal(before, _store.Current.Revision);
        Assert.NotEqual(12, _store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
    }

    [Fact]
    public async Task Put_OnAStaleExpectedRevision_InTheBody_Is409()
    {
        var whole = Whole(12);
        whole["expectedRevision"] = _store.Current.Revision;
        RulesTabSaves(_store.Inner);

        var result = await Controller(_store, whole.ToJsonString()).Put();

        Assert.IsType<ConflictObjectResult>(result);
        Assert.NotEqual(12, _store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
    }

    [Fact]
    public async Task Put_OnTheRevisionInForce_Saves()
    {
        var whole = Whole(12);
        whole["expectedRevision"] = _store.Current.Revision;

        var result = await Controller(_store, whole.ToJsonString()).Put();

        Assert.IsType<JsonResult>(result);
        Assert.Equal(12, _store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
    }

    [Fact]
    public async Task Put_WithAnExpectedRevision_ThatASaveOvertakes_Is409_AndTheOtherSaveStays()
    {
        var whole = Whole(12);
        _store.Before = RulesTabSaves;

        var result = await Controller(_store, whole.ToJsonString()).Put(expectedRevision: _store.Current.Revision);

        Assert.IsType<ConflictObjectResult>(result);
        Assert.Equal(7, _store.Current.Config.SnakeRules.ShotCostMass);
        Assert.NotEqual(12, _store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
    }

    [Fact]
    public async Task Put_WithoutARevision_ThatASaveOvertakes_IsMadeOnTheNewOne_AndKeepsWhatThatSaved()
    {
        var whole = Whole(12);
        _store.Before = RulesTabSaves;

        var result = await Controller(_store, whole.ToJsonString()).Put();

        Assert.IsType<JsonResult>(result);
        Assert.Equal(12, _store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
        Assert.Equal(7, _store.Current.Config.SnakeRules.ShotCostMass);
    }

    // The MCP gameplay writes (change_perk, change_prize, change_world_event, ...)

    private McpGameplayWrites Writes() => new(_store, new McpConfirmTokens(_time), new McpChangeLog(_database.Factory, _time), NullLogger<McpGameplayWrites>.Instance);

    private static GameplayPlan EmptyRoomsAfter(GameplayConfig config, int minutes)
        => GameplayPlan.Of(config with { Rooms = config.Rooms with { EmptyPrivateRoomMinutes = minutes } }, [$"Empty private rooms close after {minutes} minutes."]);

    [Fact]
    public void McpWrite_ThatASaveOvertakesBetweenTheCheckAndTheSave_IsRefused_AndTheOtherSaveStays()
    {
        var writes = Writes();
        var caller = new McpAccess(McpLevel.Admin, "admin-1");
        var proposed = writes.Run(caller, "change_rooms", new { minutes = 12 }, null, config => EmptyRoomsAfter(config, 12));
        var token = Text(proposed, "confirmToken");
        _store.Before = RulesTabSaves;

        var applied = writes.Run(caller, "change_rooms", new { minutes = 12 }, token, config => EmptyRoomsAfter(config, 12));

        Assert.True(applied.IsError);
        Assert.Equal(7, _store.Current.Config.SnakeRules.ShotCostMass);
        Assert.NotEqual(12, _store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
    }

    [Fact]
    public void McpWrite_NeverChangesTheStoredSections_EvenWhenItsPlanDoes()
    {
        var writes = Writes();
        var caller = new McpAccess(McpLevel.Admin, "admin-1");
        GameplayPlan Plan(GameplayConfig config)
            => GameplayPlan.Of(config with { Rooms = config.Rooms with { EmptyPrivateRoomMinutes = 12 }, SnakeRules = config.SnakeRules with { ShotCostMass = 9 } }, ["rooms"]);
        var token = Text(writes.Run(caller, "change_rooms", new { minutes = 12 }, null, Plan), "confirmToken");

        var applied = writes.Run(caller, "change_rooms", new { minutes = 12 }, token, Plan);

        Assert.NotEqual(true, applied.IsError);
        Assert.Equal(12, _store.Current.Config.Rooms.EmptyPrivateRoomMinutes);
        Assert.Equal(new SnakeRulesOptions().ShotCostMass, _store.Current.Config.SnakeRules.ShotCostMass);
    }

    private static string Text(ModelContextProtocol.Protocol.CallToolResult result, string property)
    {
        var text = string.Concat(result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(block => block.Text));
        return JsonDocument.Parse(text).RootElement.GetProperty(property).GetString()!;
    }

    // The custom events service

    private static CustomEventDefinition Rush() => new()
    {
        Id = "gold-rush", Status = CustomEventStatus.Trial, NameEn = "Gold rush", Radius = 400, DurationSeconds = 40,
        Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 12, ValueFactor = 4 }],
    };

    [Fact]
    public void CustomEventSave_ThatASaveOvertakes_KeepsWhatThatSaved()
    {
        var admin = new CustomEventsAdmin(_store);
        _store.Before = RulesTabSaves;

        var result = admin.Save(Rush(), new CustomEventActor(IsOwner: false));

        Assert.Equal(CustomEventOutcome.Done, result.Outcome);
        Assert.Single(_store.Current.Config.CustomEvents);
        Assert.Equal(7, _store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public void CustomEventDelete_ThatASaveOvertakes_KeepsWhatThatSaved()
    {
        var admin = new CustomEventsAdmin(_store);
        admin.Save(Rush(), new CustomEventActor(IsOwner: false));
        _store.Before = RulesTabSaves;

        var result = admin.Delete("gold-rush");

        Assert.Equal(CustomEventOutcome.Done, result.Outcome);
        Assert.Empty(_store.Current.Config.CustomEvents);
        Assert.Equal(7, _store.Current.Config.SnakeRules.ShotCostMass);
    }
}
