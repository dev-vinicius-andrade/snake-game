using System.Diagnostics;
using Application.Manager.Api.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Application.Manager.Api.Gameplay;

/// <summary>
/// The revision of the gameplay config as it moves on (docs/research/CONFIG_ENGINE.md, 2.2): <see cref="WaitAsync"/> holds a game server's request until the
/// revision is another than the one it has, so a change reaches it in well under a second, and <see cref="Look"/> (called by
/// <see cref="GameplayRevisionWatcher"/> a few times a second) wakes every request held. Whatever changes the config (the Rules tab, MCP, the old whole-config
/// save, another manager) is seen, since the revision in force is what is looked at.
/// </summary>
public sealed class GameplayRevisions(IGameplayConfigStore store)
{
    /// <summary>How long a held request waits at most between two looks of its own, should nothing wake it (no watcher running).</summary>
    public static readonly TimeSpan LookAtLeastEvery = TimeSpan.FromSeconds(1);

    private readonly object _lock = new();
    private TaskCompletionSource _moved = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? _last;

    /// <summary>The revision in force.</summary>
    public string Current => store.Current.Revision;

    /// <summary>Looks at the revision in force and wakes every request held when it moved on. The new revision when it moved on since the last look; else null (the first look too).</summary>
    public string? Look()
    {
        var revision = store.Current.Revision;
        TaskCompletionSource moved;
        bool first;
        lock (_lock)
        {
            if (revision == _last) return null;
            first = _last is null;
            _last = revision;
            moved = _moved;
            _moved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        moved.TrySetResult();
        return first ? null : revision;
    }

    /// <summary>
    /// The revision in force as soon as it is not <paramref name="after"/> (at once when it is not already), or after <paramref name="wait"/> the one in force
    /// (then <paramref name="after"/> itself, when nothing changed).
    /// </summary>
    public async Task<string> WaitAsync(string? after, TimeSpan wait, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            Task moved;
            lock (_lock) moved = _moved.Task;
            var revision = store.Current.Revision;
            var left = wait - clock.Elapsed;
            if (revision != after || left <= TimeSpan.Zero) return revision;
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            await Task.WhenAny(moved, Task.Delay(left < LookAtLeastEvery ? left : LookAtLeastEvery, stop.Token)).ConfigureAwait(false);
            await stop.CancelAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}

/// <summary>
/// Looks at the revision of the gameplay config every <see cref="LookEvery"/>; when it moved on, wakes the game servers' held requests
/// (<see cref="GameplayRevisions"/>) and tells the admin pages watching (<see cref="ManagerHub.GameplayAdmins"/>) with <see cref="ManagerHub.GameplayRevisionChanged"/>
/// <c>{ revision }</c>, so an open Rules tab learns of a change made elsewhere. Without SignalR (a test host) only the first is done.
/// </summary>
public sealed class GameplayRevisionWatcher(GameplayRevisions revisions, IServiceProvider services, ILogger<GameplayRevisionWatcher>? logger = null) : BackgroundService
{
    public static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(100);

    private bool _warned;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(LookEvery);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await LookAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>One look: wakes the held requests and tells the admin pages when the revision moved on.</summary>
    public async Task LookAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (revisions.Look() is not { } revision) return;
            if (services.GetService<IHubContext<ManagerHub>>() is { } hub)
                await hub.Clients.Group(ManagerHub.GameplayAdmins).SendAsync(ManagerHub.GameplayRevisionChanged, new { revision }, cancellationToken);
            _warned = false;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The config could not be read (the database away a moment): the next look tries again.
            if (!_warned) logger?.LogWarning("The revision of the gameplay config could not be looked at or told ({Reason}); trying again", exception.GetType().Name);
            _warned = true;
        }
    }
}
