using System.Net;
using System.Text;
using System.Text.Json;
using Application.Game.Server.Hubs;
using Application.Game.Server.Services;
using Application.Game.Server.Stats;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>The experience of a life, from the manager to the player it is of (docs/PROGRESSION.md).</summary>
public sealed class ProgressionOnTheWireTests
{
    private static readonly XpGiven Given = new(Earned: 230, Total: 230, Level: 2, IntoLevel: 130, ForNext: 200, LeveledUp: true);

    private static LifeStatsReport Life() => new(Guid.NewGuid(), new Dictionary<string, long>(), new Dictionary<string, long>());

    private static ManagerAccountStatsClient With(string json)
    {
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient(ManagerAccountStatsClient.HttpClientName).Returns(_ => new HttpClient(new Answering(json)) { BaseAddress = new Uri("http://manager:5000/") });
        return new ManagerAccountStatsClient(clients);
    }

    private sealed class Answering(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }

    [Fact]
    public async Task TheAnswerOfTheManager_WithExperience_IsRead_AndOneWithoutHasNone()
    {
        var with = await With("""{ "unlocked": [], "coins": null, "xp": { "earned": 230, "total": 230, "level": 2, "intoLevel": 130, "forNext": 200, "leveledUp": true } }""")
            .SendAsync(Guid.NewGuid(), Life());
        var without = await With("""{ "unlocked": [], "coins": { "earned": 3, "balance": 9 } }""").SendAsync(Guid.NewGuid(), Life());
        var nulled = await With("""{ "unlocked": [], "xp": null }""").SendAsync(Guid.NewGuid(), Life());

        Assert.Equal(Given, with.Xp);
        Assert.Null(without.Xp);
        Assert.Equal(new CoinsGiven(3, 9), without.Coins);
        Assert.Null(nulled.Xp);
    }

    [Fact]
    public async Task AnAcceptedReport_TellsThePlayerTheExperienceItGave_AndNothingWhenItGaveNone()
    {
        var client = Substitute.For<IAccountStatsClient>();
        var notifier = Substitute.For<IAchievementsNotifier>();
        var answers = new Queue<StatsDelivery>([StatsDelivery.Accepted([], xp: Given), StatsDelivery.Accepted([], xp: Given with { Earned = 0 }), StatsDelivery.Accepted([])]);
        client.SendAsync(default, default!, default).ReturnsForAnyArgs(_ => answers.Dequeue());
        var reporter = new HttpStatsReporter(client, notifier, new StatsReporterOptions(), TimeProvider.System, Substitute.For<ILogger<HttpStatsReporter>>());
        var account = Guid.NewGuid();

        for (var life = 0; life < 3; life++)
            reporter.Report(account, Life());
        await reporter.DrainAsync();

        await notifier.Received(1).NotifyXpAsync(account, Given, Arg.Any<CancellationToken>());
        await notifier.Received(1).NotifyXpAsync(Arg.Any<Guid>(), Arg.Any<XpGiven>(), Arg.Any<CancellationToken>());
        await notifier.DidNotReceiveWithAnyArgs().NotifyCoinsAsync(default, default!, default);
    }

    [Fact]
    public async Task TheExperience_GoesToTheConnectionsOfTheAccount_AndToNobodyWhenItIsGone()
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

        await notifier.NotifyXpAsync(account, Given);
        await notifier.NotifyXpAsync(Guid.NewGuid(), Given);

        await targets.Received(1).XpEarned(Arg.Is<XpEarnedEvent>(sent =>
            sent.Earned == 230 && sent.Total == 230 && sent.Level == 2 && sent.IntoLevel == 130 && sent.ForNext == 200 && sent.LeveledUp));
        Assert.Equal(new[] { "c1" }, sentTo);
    }

    [Fact]
    public void TheEvent_IsWrittenWithTheNamesTheSiteReads()
    {
        var json = JsonSerializer.Serialize(new XpEarnedEvent { Earned = 65, Total = 365, Level = 3, IntoLevel = 65, ForNext = 300, LeveledUp = false });

        Assert.Equal("""{"earned":65,"total":365,"level":3,"intoLevel":65,"forNext":300,"leveledUp":false}""", json);
    }
}
