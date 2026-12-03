using System.Diagnostics;
using System.Text.Json;
using Application.Game.Server.Services;
using Application.Game.Server.Workers;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>
/// The gameplay config kept the manager's (docs/research/CONFIG_ENGINE.md 2.2): a new revision pushed through the held request lands well under a second, and
/// the poll still brings it when the manager does not hold requests.
/// </summary>
public sealed class GameplaySyncWorkerServiceTests
{
    private readonly GameplayApplier _applier = new(new PerkRules(new PerkOptions()), new PrizeRules(new PrizeOptions()), new RoomLifetimeSettings(),
        new WorldEventRules(new WorldEventOptions()));

    private readonly IManagementApiService _management = Substitute.For<IManagementApiService>();

    private volatile string _served = Document("r1");

    private static string Document(string revision)
        => JsonSerializer.Serialize(new GameplayDocument(revision, new GameplayConfig()), GameplayConfig.Json);

    public GameplaySyncWorkerServiceTests() => _management.GetGameplayJsonAsync().Returns(_ => Task.FromResult<string?>(_served));

    private async Task WaitForAsync(string revision, TimeSpan within)
    {
        var clock = Stopwatch.StartNew();
        while (_applier.Revision != revision)
        {
            Assert.True(clock.Elapsed < within, $"revision {revision} not applied within {within.TotalMilliseconds} ms (has {_applier.Revision})");
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task ARevisionPushed_IsAppliedLongBeforeThePoll_ThoughThePollIsSlow()
    {
        // The manager holds the request until the revision is not the one asked about; the test says when it moves on.
        var moved = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _management.WaitForGameplayRevisionAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var after = call.ArgAt<string?>(0);
            if (after is null) return Task.FromResult<string?>("r1");
            return after == "r1" ? moved.Task.WaitAsync(call.ArgAt<CancellationToken>(1)).ContinueWith(task => (string?)task.Result, TaskContinuationOptions.OnlyOnRanToCompletion)
                : Task.Delay(Timeout.Infinite, call.ArgAt<CancellationToken>(1)).ContinueWith(_ => (string?)null);
        });
        using var worker = new GameplaySyncWorkerService(_management, _applier, Substitute.For<Serilog.ILogger>(), interval: TimeSpan.FromMinutes(10));
        await worker.StartAsync(CancellationToken.None);
        await WaitForAsync("r1", TimeSpan.FromSeconds(5));

        var clock = Stopwatch.StartNew();
        _served = Document("r2");
        moved.SetResult("r2");
        // Generous bounds for busy CI runners: the poll is 10 minutes away, so anything within seconds came from the held request.
        await WaitForAsync("r2", TimeSpan.FromSeconds(30));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed.TotalMilliseconds} ms");
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task WithoutHeldRequests_ThePollStillBringsANewRevision()
    {
        // The substitute's default answer: the manager does not hold such requests (null).
        using var worker = new GameplaySyncWorkerService(_management, _applier, Substitute.For<Serilog.ILogger>(), interval: TimeSpan.FromMilliseconds(50),
            retryAfter: TimeSpan.FromMilliseconds(50));
        await worker.StartAsync(CancellationToken.None);
        await WaitForAsync("r1", TimeSpan.FromSeconds(5));

        _served = Document("r2");

        await WaitForAsync("r2", TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ARevisionThatCannotBeApplied_IsNotFetchedInALoop()
    {
        _served = "not a gameplay document";
        var asked = 0;
        _management.WaitForGameplayRevisionAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Interlocked.Increment(ref asked);
            return call.ArgAt<string?>(0) == "bad"
                ? Task.Delay(Timeout.Infinite, call.ArgAt<CancellationToken>(1)).ContinueWith(_ => (string?)null)
                : Task.FromResult<string?>("bad");
        });
        using var worker = new GameplaySyncWorkerService(_management, _applier, Substitute.For<Serilog.ILogger>(), interval: TimeSpan.FromMinutes(10));
        await worker.StartAsync(CancellationToken.None);

        await Task.Delay(300);

        Assert.Equal(2, Volatile.Read(ref asked));
        await worker.StopAsync(CancellationToken.None);
    }
}
