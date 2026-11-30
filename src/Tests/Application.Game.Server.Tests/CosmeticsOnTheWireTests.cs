using System.Net;
using System.Text;
using System.Text.Json;
using Application.Game.Server.Hubs;
using Application.Game.Server.Services;
using Application.Game.Server.Stats;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Eventbus.Payloads;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>What a snake wears and the coins of a life, from the manager to the players of a room (docs/COSMETICS.md).</summary>
public sealed class CosmeticsOnTheWireTests
{
    private const string Connection = "c1";

    private static SnapshotSnake Snake(Guid guid, string? skin = null, string? glow = null, long score = 0, string? wears = null)
        => new() { Guid = guid, Id = "connection", Name = "Ana", Color = "#aa5500", Direction = "angular", Skin = skin, Glow = glow, Wears = wears, Score = score, Path = [10, 20] };

    [Fact]
    public void ALook_TakesTheOtherThingsWorn_AndDropsAListTooLong()
    {
        Assert.Equal(new PlayerLook(null, null, "eyes-one,trail-fire"), PlayerLook.Of(null, null, "eyes-one,trail-fire"));
        Assert.Null(PlayerLook.Of(null, null, new string('x', PlayerLook.MaxWearsLength + 1)));
    }

    [Fact]
    public void ASnapshot_SaysTheOtherThingsASnakeWears_Once_AndAgainWhenTheyChange()
    {
        var told = new SnakesTold();
        var guid = Guid.NewGuid();
        var json = GameJsonOptions.Create();

        var first = Tell(told, Snake(guid, wears: "eyes-one")).Single();
        var same = Tell(told, Snake(guid, wears: "eyes-one", score: 2)).Single();
        var changed = Tell(told, Snake(guid, wears: "eyes-one,trail-fire", score: 2)).Single();

        Assert.Equal("eyes-one", JsonSerializer.SerializeToElement(first, json).GetProperty("wears").GetString());
        Assert.True(SnakesTold.IsLean(same));
        Assert.False(JsonSerializer.SerializeToElement(same, json).TryGetProperty("wears", out _));
        Assert.Equal("eyes-one,trail-fire", changed.Wears);
        Assert.False(JsonSerializer.SerializeToElement(Snake(Guid.NewGuid()), json).TryGetProperty("wears", out _));
    }

    [Fact]
    public void ASnapshotThatIsSkipped_DoesNotTakeTheOtherThingsWornWithIt()
    {
        var guid = Guid.NewGuid();
        var waiting = new SnapshotEvent { Snakes = [Snake(guid, wears: "trail-fire")] };
        var next = new SnapshotEvent { Snakes = [SnakesTold.Lean(Snake(guid, wears: "trail-fire", score: 9))] };

        Assert.Equal("trail-fire", SnakesTold.Merged(waiting, next).Snakes.Single().Wears);
    }

    private static List<SnapshotSnake> Tell(SnakesTold told, params SnapshotSnake[] snakes)
        => told.For(Connection, [.. snakes], new Dictionary<Guid, SnapshotSnake>(), owned: true);

    [Fact]
    public void ALook_LeavesOutWhatIsNotAnId_AndIsNothingWhenNothingIsLeft()
    {
        Assert.Equal(new PlayerLook("skin-red", null), PlayerLook.Of("skin-red", " "));
        Assert.Equal(new PlayerLook(null, "glow-fire"), PlayerLook.Of(new string('x', PlayerLook.MaxIdLength + 1), "glow-fire"));
        Assert.Null(PlayerLook.Of(null, ""));
    }

    [Fact]
    public void ASnapshot_SaysWhatASnakeWears_AndNothingOfASnakeThatWearsNothing()
    {
        var json = GameJsonOptions.Create();

        var worn = JsonSerializer.SerializeToElement(Snake(Guid.NewGuid(), "skin-red", "glow-fire"), json);
        var plain = JsonSerializer.SerializeToElement(Snake(Guid.NewGuid()), json);

        Assert.Equal(("skin-red", "glow-fire"), (worn.GetProperty("skin").GetString(), worn.GetProperty("glow").GetString()));
        Assert.False(plain.TryGetProperty("skin", out _));
        Assert.False(plain.TryGetProperty("glow", out _));
    }

    [Fact]
    public void WhatASnakeWears_IsToldOnce_AndNotWithEverySnapshot()
    {
        var told = new SnakesTold();
        var guid = Guid.NewGuid();

        var first = Tell(told, Snake(guid, "skin-red", "glow-fire")).Single();
        var next = Tell(told, Snake(guid, "skin-red", "glow-fire", score: 3)).Single();

        Assert.Equal(("skin-red", "glow-fire"), (first.Skin, first.Glow));
        Assert.True(SnakesTold.IsLean(next));
        Assert.Equal(((string?)null, (string?)null), (next.Skin, next.Glow));
    }

    [Theory]
    [InlineData("skin-gold", "glow-fire")]
    [InlineData("skin-red", null)]
    public void ASnakeThatWearsSomethingElse_IsToldInFullAgain(string? skin, string? glow)
    {
        var told = new SnakesTold();
        var guid = Guid.NewGuid();
        Tell(told, Snake(guid, "skin-red", "glow-fire"));

        var next = Tell(told, Snake(guid, skin, glow)).Single();

        Assert.False(SnakesTold.IsLean(next));
        Assert.Equal((skin, glow), (next.Skin, next.Glow));
    }

    [Fact]
    public void ASnapshotThatIsSkipped_DoesNotTakeWhatASnakeWearsWithIt()
    {
        var guid = Guid.NewGuid();
        var waiting = new SnapshotEvent { Snakes = [Snake(guid, "skin-red", "glow-fire")] };
        var next = new SnapshotEvent { Snakes = [SnakesTold.Lean(Snake(guid, "skin-red", "glow-fire", score: 9))] };

        var merged = SnakesTold.Merged(waiting, next).Snakes.Single();

        Assert.Equal(("skin-red", "glow-fire", 9L), (merged.Skin, merged.Glow, merged.Score));
    }

    [Fact]
    public async Task AJoin_CarriesWhatTheAccountWears_ToItsTicket()
    {
        var tickets = new JoinTickets(TimeProvider.System);
        var router = Substitute.For<IRoomJoinRouter>();
        var management = Substitute.For<IManagementApiService>();
        var room = Substitute.For<IRoom>();
        var roomId = Guid.NewGuid();
        room.Guid.Returns(roomId);
        router.Resolve(null).Returns(new JoinRoute(JoinRouteOutcome.Joined, room));
        var account = Guid.NewGuid();

        await new JoinRequestHandler(router, management, tickets).HandleAsync(
            new PlayerJoinPayload { Id = "c1", Nickname = "Vini", AccountId = account, Skin = "skin-red", Glow = "glow-fire" });

        var call = Assert.Single(management.ReceivedCalls(), received => received.GetMethodInfo().Name == nameof(IManagementApiService.PlayerJoinRoomAsync));
        var ticket = Assert.IsType<string>(call.GetArguments()[3]);
        Assert.Equal(new PendingAccount(account, "Vini", roomId, new PlayerLook("skin-red", "glow-fire")), tickets.Redeem(ticket, roomId));
    }

    [Fact]
    public async Task APlayerThatJoins_WearsItsLook_AndOneWithoutALookWearsNothing()
    {
        var gameStates = Substitute.For<IGameStateService>();
        var player = Substitute.For<IPlayer>();
        gameStates.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs(player);
        var context = new CommandContext(Substitute.For<IGameState>(), gameStates);

        var worn = new JoinNewPlayerCommand("c1", "Vini", Guid.NewGuid(), Guid.NewGuid(), new PlayerLook("skin-red", null));
        await worn.ExecuteAsync(context, CancellationToken.None);

        Assert.Equal("skin-red", player.Skin);
        Assert.Null(player.Glow);
    }

    [Fact]
    public async Task TheAnswerOfTheManager_WithCoins_IsRead_AndOneWithoutHasNone()
    {
        static ManagerAccountStatsClient With(string json)
        {
            var clients = Substitute.For<IHttpClientFactory>();
            clients.CreateClient(ManagerAccountStatsClient.HttpClientName).Returns(_ => new HttpClient(new Answering(json)) { BaseAddress = new Uri("http://manager:5000/") });
            return new ManagerAccountStatsClient(clients);
        }
        var report = new LifeStatsReport(Guid.NewGuid(), new Dictionary<string, long>(), new Dictionary<string, long>());

        var withCoins = await With("""{ "unlocked": ["hunter"], "coins": { "earned": 32, "balance": 480 } }""").SendAsync(Guid.NewGuid(), report);
        var without = await With("""{ "unlocked": [] }""").SendAsync(Guid.NewGuid(), report);
        var nulled = await With("""{ "unlocked": [], "coins": null }""").SendAsync(Guid.NewGuid(), report);

        Assert.Equal(new CoinsGiven(32, 480), withCoins.Coins);
        Assert.Equal(new[] { "hunter" }, withCoins.Unlocked);
        Assert.Null(without.Coins);
        Assert.Null(nulled.Coins);
    }

    private sealed class Answering(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }

    [Fact]
    public async Task AnAcceptedReport_TellsThePlayerTheCoinsItGave_AndNothingWhenItGaveNone()
    {
        var client = Substitute.For<IAccountStatsClient>();
        var notifier = Substitute.For<IAchievementsNotifier>();
        var answers = new Queue<StatsDelivery>([StatsDelivery.Accepted([], new CoinsGiven(12, 40)), StatsDelivery.Accepted([], new CoinsGiven(0, 40)), StatsDelivery.Accepted([])]);
        client.SendAsync(default, default!, default).ReturnsForAnyArgs(_ => answers.Dequeue());
        var reporter = new HttpStatsReporter(client, notifier, new StatsReporterOptions(), TimeProvider.System, Substitute.For<ILogger<HttpStatsReporter>>());
        var account = Guid.NewGuid();

        for (var life = 0; life < 3; life++)
            reporter.Report(account, new LifeStatsReport(Guid.NewGuid(), new Dictionary<string, long>(), new Dictionary<string, long>()));
        await reporter.DrainAsync();

        await notifier.Received(1).NotifyCoinsAsync(account, new CoinsGiven(12, 40), Arg.Any<CancellationToken>());
        await notifier.Received(1).NotifyCoinsAsync(Arg.Any<Guid>(), Arg.Any<CoinsGiven>(), Arg.Any<CancellationToken>());
        await notifier.DidNotReceiveWithAnyArgs().NotifyAsync(default, default!, default);
    }

    [Fact]
    public async Task TheCoins_GoToTheConnectionsOfTheAccount_AndToNobodyWhenItIsGone()
    {
        var hub = Substitute.For<IHubContext<GameHub, IGameHubSendEvents>>();
        var targets = Substitute.For<IGameHubSendEvents>();
        IReadOnlyList<string>? sentTo = null;
        hub.Clients.Clients(Arg.Any<IReadOnlyList<string>>()).Returns(call =>
        {
            sentTo = call.ArgAt<IReadOnlyList<string>>(0);
            return targets;
        });
        var connections = new AccountConnections();
        var account = Guid.NewGuid();
        connections.Add("c1", account);
        var notifier = new HubAchievementsNotifier(hub, connections);

        await notifier.NotifyCoinsAsync(account, new CoinsGiven(12, 40));
        await notifier.NotifyCoinsAsync(Guid.NewGuid(), new CoinsGiven(5, 5));

        await targets.Received(1).CoinsEarned(Arg.Is<CoinsEarnedEvent>(sent => sent.Earned == 12 && sent.Balance == 40));
        Assert.Equal(new[] { "c1" }, sentTo);
    }
}
