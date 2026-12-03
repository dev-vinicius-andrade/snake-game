using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Hubs;
using Domain.Game.Rules;
using Library.Commons.Api.Entities.Configurations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The revision pushed (docs/research/CONFIG_ENGINE.md 2.2): held requests woken when it moves on, and the admin pages that asked told over the manager's hub,
/// never anyone else.
/// </summary>
public sealed class GameplayRevisionPushTests
{
    private const string SiteAdminKey = "test-site-admin-key-0123456789abcdefghijklmnopqrstuvwxyz";

    private static GameplayConfig Changed(GameplayConfig config, int minutes) => config with { Rooms = new RoomLifetimeOptions { EmptyPrivateRoomMinutes = minutes, MaxPrivateRoomMinutes = 90 } };

    [Fact]
    public async Task AWaiter_IsWokenByTheLookAfterAChange_NotByItsOwnSecond()
    {
        var store = new GameplayConfigStore();
        var revisions = new GameplayRevisions(store);
        revisions.Look();
        var before = store.Current.Revision;
        var waiting = revisions.WaitAsync(before, TimeSpan.FromSeconds(20), CancellationToken.None);
        await Task.Delay(50);
        Assert.False(waiting.IsCompleted);

        var saved = store.Update(Changed(store.Current.Config, 9));
        var told = revisions.Look();
        var answer = await waiting.WaitAsync(TimeSpan.FromMilliseconds(500));

        Assert.Equal(saved.Revision, told);
        Assert.Equal(saved.Revision, answer);
        Assert.Null(revisions.Look());
    }

    [Fact]
    public async Task AWaiter_AnswersAtOnceForAnotherRevision_AndWithTheSameAfterTheWait()
    {
        var store = new GameplayConfigStore();
        var revisions = new GameplayRevisions(store);

        Assert.Equal(store.Current.Revision, await revisions.WaitAsync("another", TimeSpan.FromSeconds(20), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(1)));
        Assert.Equal(store.Current.Revision, await revisions.WaitAsync(store.Current.Revision, TimeSpan.FromMilliseconds(100), CancellationToken.None));
    }

    [Fact]
    public async Task TheWatcher_TellsTheAdminGroup_TheNewRevision_OnlyWhenItMovedOn()
    {
        var store = new GameplayConfigStore();
        var hub = Substitute.For<IHubContext<ManagerHub>>();
        var group = Substitute.For<IClientProxy>();
        hub.Clients.Group(ManagerHub.GameplayAdmins).Returns(group);
        var services = new ServiceCollection().AddSingleton(hub).BuildServiceProvider();
        var watcher = new GameplayRevisionWatcher(new GameplayRevisions(store), services);

        await watcher.LookAsync(CancellationToken.None);
        await watcher.LookAsync(CancellationToken.None);
        var saved = store.Update(Changed(store.Current.Config, 8));
        await watcher.LookAsync(CancellationToken.None);
        await watcher.LookAsync(CancellationToken.None);

        var calls = group.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IClientProxy.SendCoreAsync)).ToList();
        var call = Assert.Single(calls);
        Assert.Equal(ManagerHub.GameplayRevisionChanged, call.GetArguments()[0]);
        var payload = Assert.Single((object?[])call.GetArguments()[1]!);
        Assert.Equal(saved.Revision, payload!.GetType().GetProperty("revision")!.GetValue(payload));
    }

    private static (ManagerHub Hub, IGroupManager Groups) Hub(string? headerKey = null, string? query = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<IOptions<AuthConfiguration>>(Options.Create(new AuthConfiguration { AdminApiKeys = [SiteAdminKey] }))
            .BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        if (headerKey is not null) http.Request.Headers[Application.Manager.Api.Rooms.AdminAuth.HeaderName] = headerKey;
        if (query is not null) http.Request.QueryString = new QueryString(query);
        var features = new FeatureCollection();
        features.Set<IHttpContextFeature>(new HttpContextFeature { HttpContext = http });
        var context = Substitute.For<HubCallerContext>();
        context.Features.Returns(features);
        context.ConnectionId.Returns("connection-1");
        var groups = Substitute.For<IGroupManager>();
        return (new ManagerHub { Context = context, Groups = groups }, groups);
    }

    [Theory]
    [InlineData(SiteAdminKey, null)]
    [InlineData(null, SiteAdminKey)]
    public async Task AnAdmin_JoinsTheGroup(string? argument, string? header)
    {
        var (hub, groups) = Hub(headerKey: header);

        Assert.True(await hub.WatchGameplay(argument));
        await groups.Received(1).AddToGroupAsync("connection-1", ManagerHub.GameplayAdmins, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("not-the-key", null, null)]
    [InlineData(null, "not-the-key", null)]
    [InlineData(null, null, "?access_token=not-a-token")]
    public async Task AnyoneElse_DoesNotJoin(string? argument, string? header, string? query)
    {
        var (hub, groups) = Hub(header, query);

        Assert.False(await hub.WatchGameplay(argument));
        await groups.DidNotReceiveWithAnyArgs().AddToGroupAsync(default!, default!, default);
    }

    private sealed class HttpContextFeature : IHttpContextFeature
    {
        public HttpContext? HttpContext { get; set; }
    }
}
