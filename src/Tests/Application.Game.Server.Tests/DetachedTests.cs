using Application.Game.Server.Services;

namespace Application.Game.Server.Tests;

public sealed class DetachedTests
{
    /// <summary>How long a test waits for the detached work: a shared CI runner with the other tests in parallel can take seconds to get to it.
    /// A test that passes waits only as long as the work takes.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Run_ASendThatNeverFinishes_ReturnsAtOnce()
    {
        var gate = new TaskCompletionSource();
        var started = new TaskCompletionSource();

        Detached.Run(() => { started.SetResult(); return gate.Task; }, _ => { });

        await started.Task.WaitAsync(Patience);
        gate.SetResult();
    }

    [Fact]
    public async Task Run_ASendThatFails_ReportsTheFailure()
    {
        var reported = new TaskCompletionSource<Exception>();

        Detached.Run(() => Task.FromException(new InvalidOperationException("link broke")), reported.SetResult);

        var failure = await reported.Task.WaitAsync(Patience);
        Assert.Equal("link broke", failure.Message);
    }

    [Fact]
    public async Task Run_ASendThatThrowsBeforeReturningATask_ReportsTheFailure()
    {
        var reported = new TaskCompletionSource<Exception>();

        Detached.Run(() => throw new InvalidOperationException("no connection"), reported.SetResult);

        var failure = await reported.Task.WaitAsync(Patience);
        Assert.Equal("no connection", failure.Message);
    }
}
