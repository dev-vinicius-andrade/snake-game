using System.Text;
using System.Text.Json;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Rules;
using Library.Commons.Api.Entities.Requests.Room;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Application.Manager.Api.Tests;

public sealed class CustomEventsAdminTests
{
    private readonly GameplayConfigStore _store = new();
    private readonly IGameServerClient _servers = Substitute.For<IGameServerClient>();
    private readonly RoomRegistry _registry = new(new FakeTimeProvider());
    private readonly CustomEventsAdmin _admin;
    private static readonly CustomEventActor Admin = new(IsOwner: false);
    private static readonly CustomEventActor Owner = new(IsOwner: true);

    public CustomEventsAdminTests() => _admin = new CustomEventsAdmin(_store, new RoomAdminService(_registry, _servers));

    private static CustomEventDefinition Rush(CustomEventStatus status = CustomEventStatus.Trial) => new()
    {
        Id = "gold-rush", Status = status, NameEn = "Gold rush", Radius = 400, DurationSeconds = 40,
        Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 12, ValueFactor = 4 }],
    };

    [Fact]
    public void Save_ATrialEvent_ByAnyAdmin_IsInTheConfigUnderANewRevision()
    {
        var before = _store.Current.Revision;

        var result = _admin.Save(Rush(), Admin);

        Assert.Equal(CustomEventOutcome.Done, result.Outcome);
        Assert.Equal("gold-rush", Assert.Single(_store.Current.Config.CustomEvents).Id);
        Assert.NotEqual(before, _store.Current.Revision);
        Assert.Equal("gold-rush", Assert.Single(_admin.List()).Event.Id);
        Assert.NotNull(_admin.Get("GOLD-RUSH"));
    }

    [Fact]
    public void Save_AnEventThatDoesNotHoldUp_IsRefusedWithEveryReason_AndNothingChanges()
    {
        var result = _admin.Save(Rush() with { DurationSeconds = 1, Colour = "gold" }, Admin);

        Assert.Equal(CustomEventOutcome.Invalid, result.Outcome);
        Assert.Equal(2, result.Reasons.Count);
        Assert.Empty(_store.Current.Config.CustomEvents);
    }

    [Fact]
    public void Save_Live_IsTheOwners_AndSoIsChangingALiveOne()
    {
        Assert.Equal(CustomEventOutcome.OwnerOnly, _admin.Save(Rush(CustomEventStatus.Live), Admin).Outcome);
        Assert.Empty(_store.Current.Config.CustomEvents);

        Assert.Equal(CustomEventOutcome.Done, _admin.Save(Rush(CustomEventStatus.Live), Owner).Outcome);
        Assert.Equal(CustomEventOutcome.OwnerOnly, _admin.Save(Rush(CustomEventStatus.Live) with { Radius = 300 }, Admin).Outcome);
        Assert.Equal(400, _admin.Get("gold-rush")!.Radius);
    }

    [Fact]
    public void SetStatus_TakingAnEventOffLive_IsForAnyAdmin_PuttingItBack_ForTheOwner()
    {
        _admin.Save(Rush(CustomEventStatus.Live), Owner);

        Assert.Equal(CustomEventOutcome.Done, _admin.SetStatus("gold-rush", CustomEventStatus.Off, Admin).Outcome);
        Assert.Equal(CustomEventStatus.Off, _admin.Get("gold-rush")!.Status);
        Assert.Equal(CustomEventOutcome.OwnerOnly, _admin.SetStatus("gold-rush", CustomEventStatus.Live, Admin).Outcome);
        Assert.Equal(CustomEventOutcome.Done, _admin.SetStatus("gold-rush", CustomEventStatus.Live, Owner).Outcome);
        Assert.Equal(CustomEventOutcome.NotFound, _admin.SetStatus("nope", CustomEventStatus.Off, Admin).Outcome);
    }

    [Fact]
    public void Delete_RemovesIt()
    {
        _admin.Save(Rush(), Admin);

        Assert.Equal(CustomEventOutcome.Done, _admin.Delete("gold-rush").Outcome);
        Assert.Empty(_store.Current.Config.CustomEvents);
        Assert.Equal(CustomEventOutcome.NotFound, _admin.Delete("gold-rush").Outcome);
    }

    [Fact]
    public void Check_SaysWhatWouldBeRefused_AndSavesNothing()
    {
        Assert.Empty(_admin.Check(Rush()));
        Assert.Contains(_admin.Check(Rush() with { Id = "lightning" }), problem => problem.Contains("built-in"));
        Assert.Empty(_store.Current.Config.CustomEvents);
    }

    [Fact]
    public async Task StartNow_AsksTheGameServerOfTheRoomForTheCustomKind()
    {
        _admin.Save(Rush(), Admin);
        var room = Guid.NewGuid();
        _registry.Register(new RoomCreatedRequest { RoomId = room, Code = "AB12", Name = "Try", MaxPlayers = 4, BaseUrl = "http://server", GameServerUrl = "http://server/game" });
        _servers.TriggerEventAsync("http://server", room, "custom:gold-rush", Arg.Any<CancellationToken>()).Returns(ServerCall.Done, ServerCall.Refused);

        Assert.Equal(CustomEventOutcome.Done, (await _admin.StartNowAsync("gold-rush", room)).Outcome);
        Assert.Equal(CustomEventOutcome.NotNow, (await _admin.StartNowAsync("gold-rush", room)).Outcome);
        Assert.Equal(CustomEventOutcome.NotFound, (await _admin.StartNowAsync("nope", room)).Outcome);
        Assert.Equal(CustomEventOutcome.NotFound, (await _admin.StartNowAsync("gold-rush", Guid.NewGuid())).Outcome);
    }

    // The gameplay tab and the toggles

    private static AdminGameplayController Controller(IGameplayConfigStore store, CustomEventsAdmin admin, string body, bool signedIn)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        if (signedIn) context.Items[AdminAuth.AccountItem] = Guid.NewGuid();
        return new AdminGameplayController(store, admin) { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    [Fact]
    public async Task GameplaySave_ThatSaysNothingOfCustomEvents_KeepsThem()
    {
        _admin.Save(Rush(), Admin);
        var config = JsonSerializer.SerializeToNode(_store.Current.Config, GameplayConfig.Json)!.AsObject();
        config.Remove("customEvents");

        var result = await Controller(_store, _admin, config.ToJsonString(), signedIn: true).Put();

        Assert.IsType<JsonResult>(result);
        Assert.Single(_store.Current.Config.CustomEvents);
    }

    [Fact]
    public async Task GameplaySave_ThatPutsAnEventLive_IsTheOwners()
    {
        var config = _store.Current.Config with { CustomEvents = [Rush(CustomEventStatus.Live)] };
        var body = JsonSerializer.Serialize(config, GameplayConfig.Json);

        var refused = Assert.IsType<ObjectResult>(await Controller(_store, _admin, body, signedIn: true).Put());
        Assert.Equal(StatusCodes.Status403Forbidden, refused.StatusCode);
        Assert.Empty(_store.Current.Config.CustomEvents);

        Assert.IsType<JsonResult>(await Controller(_store, _admin, body, signedIn: false).Put());
        Assert.Single(_store.Current.Config.CustomEvents);
    }

    [Fact]
    public void Toggles_OfferOnlyTheLiveCustomEvents()
    {
        _admin.Save(Rush(CustomEventStatus.Live), Owner);
        _admin.Save(Rush() with { Id = "secret-trial", NameEn = "Secret trial" }, Admin);

        var result = Assert.IsType<JsonResult>(new GameplayController(_store).Toggles());
        var text = JsonSerializer.Serialize(result.Value, GameplayConfig.Json);
        var events = JsonDocument.Parse(text).RootElement.GetProperty("events").EnumerateArray().ToList();

        var custom = Assert.Single(events, entry => entry.TryGetProperty("custom", out _));
        Assert.Equal("gold-rush", custom.GetProperty("id").GetString());
        Assert.Equal("Gold rush", custom.GetProperty("name").GetString());
        Assert.DoesNotContain("secret", text);
    }

    // The endpoints

    private AdminCustomEventsController Endpoints(bool signedIn)
    {
        var context = new DefaultHttpContext();
        if (signedIn) context.Items[AdminAuth.AccountItem] = Guid.NewGuid();
        return new AdminCustomEventsController(_admin) { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    private static JsonElement Body(object value) => JsonSerializer.SerializeToElement(value, GameplayConfig.Json);

    [Fact]
    public void Endpoints_PutCheckStatusDelete_AnswerInPlainWords()
    {
        var api = Endpoints(signedIn: true);

        Assert.IsType<JsonResult>(api.Put("gold-rush", Body(Rush())));
        var refused = Assert.IsType<BadRequestObjectResult>(api.Put("gold-rush", Body(Rush() with { DurationSeconds = 1 })));
        Assert.Contains("must last", JsonSerializer.Serialize(refused.Value));
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(api.SetStatus("gold-rush", Body(new { status = "Live" }))).StatusCode);
        Assert.IsType<JsonResult>(Endpoints(signedIn: false).SetStatus("gold-rush", Body(new { status = "live" })));
        var check = JsonSerializer.Serialize(Assert.IsType<JsonResult>(api.Check(Body(Rush() with { Colour = "x" }))).Value, GameplayConfig.Json);
        Assert.Contains("#rrggbb", check);
        Assert.IsType<NoContentResult>(api.Delete("gold-rush"));
        Assert.IsType<NotFoundResult>(api.Get("gold-rush"));
        Assert.IsType<BadRequestObjectResult>(api.Put("x", Body(new[] { 1 })));
    }
}
