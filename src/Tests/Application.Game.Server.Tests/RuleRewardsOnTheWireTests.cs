using System.Net;
using System.Text;
using System.Text.Json;
using Application.Game.Server.Hubs;
using Application.Game.Server.Keeping;
using Application.Game.Server.Services;
using Application.Game.Server.Stats;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Interfaces;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>The part of the rule mechanics in a life's coins and experience, from the manager to the player it is of (docs/RULE_MECHANICS.md).</summary>
public sealed class RuleRewardsOnTheWireTests
{
    private static LifeStatsReport Life() => new(Guid.NewGuid(), new Dictionary<string, long>(), new Dictionary<string, long>()) { RuleCoins = 40, RuleXp = 90 };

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
    public async Task TheAnswerOfTheManager_WithThePartOfTheRules_IsRead_AndOneWithoutHasNone()
    {
        var with = await With("""{ "unlocked": [], "coins": { "earned": 52, "balance": 90, "life": 12, "rules": 40 }, "xp": { "earned": 190, "total": 190, "level": 2, "intoLevel": 90, "forNext": 200, "leveledUp": true, "rules": 90 } }""")
            .SendAsync(Guid.NewGuid(), Life());
        var without = await With("""{ "unlocked": [], "coins": { "earned": 3, "balance": 9 }, "xp": { "earned": 5, "total": 5, "level": 1, "intoLevel": 5, "forNext": 100 } }""")
            .SendAsync(Guid.NewGuid(), Life());

        Assert.Equal(new CoinsGiven(52, 90, 12, Rules: 40), with.Coins);
        Assert.Equal(90, with.Xp!.Rules);
        Assert.Equal(0, without.Coins!.Rules);
        Assert.Equal(0, without.Xp!.Rules);
    }

    [Fact]
    public async Task ThePlayer_IsToldThePartOfTheRules()
    {
        var hub = Substitute.For<IHubContext<GameHub, IGameHubSendEvents>>();
        var targets = Substitute.For<IGameHubSendEvents>();
        hub.Clients.Clients(Arg.Any<IReadOnlyList<string>>()).Returns(targets);
        var connections = new AccountConnections();
        var account = Guid.NewGuid();
        connections.Add("c1", account);
        var notifier = new HubAchievementsNotifier(hub, connections);

        await notifier.NotifyCoinsAsync(account, new CoinsGiven(52, 90, 12, Rules: 40));
        await notifier.NotifyXpAsync(account, new XpGiven(190, 190, 2, 90, 200, true, 90));

        await targets.Received(1).CoinsEarned(Arg.Is<CoinsEarnedEvent>(sent => sent.Earned == 52 && sent.Life == 12 && sent.Rules == 40));
        await targets.Received(1).XpEarned(Arg.Is<XpEarnedEvent>(sent => sent.Earned == 190 && sent.Rules == 90));
    }

    [Fact]
    public void TheEvents_WriteThePartOfTheRulesAsRules_AndLeaveItOutWhenNone()
    {
        Assert.Equal(40, JsonSerializer.SerializeToElement(new CoinsEarnedEvent { Earned = 52, Rules = 40 }).GetProperty("rules").GetInt64());
        Assert.Equal(90, JsonSerializer.SerializeToElement(new XpEarnedEvent { Earned = 190, Level = 2, Rules = 90 }).GetProperty("rules").GetInt64());
        Assert.False(JsonSerializer.SerializeToElement(new CoinsEarnedEvent { Earned = 3 }).TryGetProperty("rules", out _));
        Assert.False(JsonSerializer.SerializeToElement(new XpEarnedEvent { Earned = 3, Level = 1 }).TryGetProperty("rules", out _));
    }

    /// <summary>A kept life that never comes back reports for its account: what rule mechanics gave in it goes with it, to be paid by the same rule.</summary>
    [Fact]
    public void TheReportOfAKeptLife_CarriesTheCoinsAndExperienceOfTheRules_AndLeavesThemOutWhenNone()
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var with = JsonSerializer.SerializeToElement(KeptLifeReportBody.Of(Life()), json);
        var without = JsonSerializer.SerializeToElement(KeptLifeReportBody.Of(Life() with { RuleCoins = 0, RuleXp = 0 }), json);

        Assert.Equal((40L, 90L), (with.GetProperty("ruleCoins").GetInt64(), with.GetProperty("ruleXp").GetInt64()));
        Assert.False(without.TryGetProperty("ruleCoins", out _));
        Assert.False(without.TryGetProperty("ruleXp", out _));
    }
}
