using System.Reflection;
using System.Text.Json;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Rooms;
using Library.Commons.Api.Attributes.Filters;
using Library.Commons.Api.Entities.Requests.Room;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Application.Manager.Api.Tests;

public sealed class OpenRoomsSummaryTests
{
    private const string Server = "http://a:5000";
    private const string SecretName = "Secret friends";
    private const string SecretCode = "QWERTY";

    private readonly TestTime _time = new();
    private readonly RoomRegistry _registry;

    public OpenRoomsSummaryTests() => _registry = new RoomRegistry(_time);

    private static RoomSummary Public(string? name, int players, int max = 20, int createdAfterSeconds = 0)
        => new() { Id = Guid.NewGuid(), Name = name, Players = players, MaxPlayers = max, CreatedAt = DateTimeOffset.UnixEpoch.AddSeconds(createdAfterSeconds) };

    private static RoomSummary Private(int players)
        => new() { Id = Guid.NewGuid(), Code = SecretCode, Name = SecretName, IsPrivate = true, Players = players, MaxPlayers = 4, CreatedAt = DateTimeOffset.UnixEpoch };

    private void Heartbeat(params RoomSummary[] rooms)
        => _registry.Update(new RoomHeartbeatRequest { BaseUrl = Server, GameServerUrl = Server + "/game", Rooms = rooms.ToList() });

    private OpenRoomsSummary Summary() => OpenRoomsSummary.From(_registry.List());

    private JsonElement Answer()
    {
        var controller = new RoomsController(null!, _registry, null!);
        var result = Assert.IsType<OkObjectResult>(controller.Summary());
        return JsonSerializer.SerializeToElement(result.Value, result.Value!.GetType());
    }

    [Fact]
    public void From_NoRooms_IsZeroAndAnEmptyList()
    {
        var summary = Summary();

        Assert.Equal((0, 0), (summary.Rooms, summary.Players));
        Assert.Empty(summary.List);
    }

    [Fact]
    public void From_PublicRooms_CountsThemAndTheirPlayers_AndListsTheFullestFirst()
    {
        Heartbeat(Public("One", 2), Public("Two", 7), Public("Three", 0));

        var summary = Summary();

        Assert.Equal((3, 9), (summary.Rooms, summary.Players));
        Assert.Equal(new[] { new OpenRoom("Two", 7, 20), new OpenRoom("One", 2, 20), new OpenRoom("Three", 0, 20) }, summary.List);
    }

    [Fact]
    public void From_RoomsWithTheSamePlayers_ListsTheOldestFirst()
    {
        Heartbeat(Public("Newer", 3, createdAfterSeconds: 60), Public("Older", 3));

        Assert.Equal(new[] { "Older", "Newer" }, Summary().List.Select(room => room.Name));
    }

    [Fact]
    public void From_APrivateRoom_IsInTheTotalsButNotInTheList()
    {
        Heartbeat(Public("One", 2), Private(3));

        var summary = Summary();

        Assert.Equal((2, 5), (summary.Rooms, summary.Players));
        Assert.Equal(new[] { new OpenRoom("One", 2, 20) }, summary.List);
    }

    [Fact]
    public void From_APrivateRoomJustAnnounced_IsNotListedEither()
    {
        _registry.Register(new RoomCreatedRequest { RoomId = Guid.NewGuid(), Code = SecretCode, Name = SecretName, MaxPlayers = 4, BaseUrl = Server, GameServerUrl = Server + "/game" });

        var summary = Summary();

        Assert.Equal(1, summary.Rooms);
        Assert.Empty(summary.List);
    }

    [Fact]
    public void From_MoreRoomsThanTheListHolds_ListsOnlyTheFullestButCountsAll()
    {
        Heartbeat(Enumerable.Range(1, OpenRoomsSummary.MaxListed + 5).Select(players => Public($"Room {players}", players)).ToArray());

        var summary = Summary();

        Assert.Equal(OpenRoomsSummary.MaxListed + 5, summary.Rooms);
        Assert.Equal(Enumerable.Range(1, OpenRoomsSummary.MaxListed + 5).Sum(), summary.Players);
        Assert.Equal(OpenRoomsSummary.MaxListed, summary.List.Count);
        Assert.Equal(OpenRoomsSummary.MaxListed + 5, summary.List[0].Players);
        Assert.Equal(6, summary.List[^1].Players);
    }

    [Fact]
    public void From_ANegativePlayerCount_CountsAsNobody()
    {
        Heartbeat(Public("Odd", -2), Public("One", 1));

        var summary = Summary();

        Assert.Equal(1, summary.Players);
        Assert.Contains(new OpenRoom("Odd", 0, 20), summary.List);
    }

    [Fact]
    public void Summary_AnswersTheTotalsAndThePublicRooms()
    {
        Heartbeat(Public("One", 2, max: 30), Public(null, 1));

        var body = Answer();

        Assert.Equal(new[] { "rooms", "players", "list" }, body.EnumerateObject().Select(property => property.Name));
        Assert.Equal((2, 3), (body.GetProperty("rooms").GetInt32(), body.GetProperty("players").GetInt32()));
        var first = body.GetProperty("list")[0];
        Assert.Equal(("One", 2, 30), (first.GetProperty("name").GetString(), first.GetProperty("players").GetInt32(), first.GetProperty("maxPlayers").GetInt32()));
        Assert.Equal(JsonValueKind.Null, body.GetProperty("list")[1].GetProperty("name").ValueKind);
    }

    [Fact]
    public void Summary_GivesNothingToJoinWith_AndNothingOfAPrivateRoom()
    {
        var open = Public("One", 2);
        var secret = Private(3);
        Heartbeat(open, secret);

        var body = Answer();
        var text = body.GetRawText();

        Assert.Equal(new[] { "name", "players", "maxPlayers" }, body.GetProperty("list")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(1, body.GetProperty("list").GetArrayLength());
        Assert.DoesNotContain(SecretName, text);
        Assert.DoesNotContain(SecretCode, text);
        Assert.DoesNotContain(open.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Server, text);
    }

    [Fact]
    public void Summary_IsAPublicGetOnRoomsSummary()
    {
        var method = typeof(RoomsController).GetMethod(nameof(RoomsController.Summary))!;

        Assert.Equal("summary", method.GetCustomAttribute<HttpGetAttribute>()!.Template);
        Assert.NotNull(method.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Null(method.GetCustomAttribute<ApiKeyAuth>());
        Assert.Single(method.GetCustomAttributes<HttpMethodAttribute>());
    }
}
