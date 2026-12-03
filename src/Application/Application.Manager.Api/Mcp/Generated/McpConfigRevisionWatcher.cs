using Application.Manager.Api.Gameplay;

namespace Application.Manager.Api.Mcp.Generated;

/// <summary>
/// Looks at the revision of the gameplay config every <see cref="Every"/> and raises <see cref="RevisionChanged"/> when it moved, whatever moved it (the
/// Rules tab, an MCP write, another manager through the database): the generated tool sources listen, so the tools they make follow the config. Reading the
/// revision costs nothing (the store keeps the config in memory and looks at the database every few seconds).
/// </summary>
public sealed class McpConfigRevisionWatcher(IGameplayConfigStore store, TimeProvider time, ILogger<McpConfigRevisionWatcher>? logger = null) : BackgroundService
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    private string? _seen;

    /// <summary>Raised with the new revision when it differs from the one seen before.</summary>
    public event EventHandler<string>? RevisionChanged;

    /// <summary>Looks at the revision now: true, after raising <see cref="RevisionChanged"/>, when it moved since the last look. The first look only notes it.</summary>
    public bool Check()
    {
        var revision = store.Current.Revision;
        var before = Interlocked.Exchange(ref _seen, revision);
        if (before is null || before == revision) return false;
        RevisionChanged?.Invoke(this, revision);
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Look();
        using var timer = new PeriodicTimer(Every, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken)) Look();
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private void Look()
    {
        try
        {
            Check();
        }
        catch (Exception exception)
        {
            logger?.LogWarning(exception, "The MCP server could not look at the revision of the gameplay config; it tries again in {Seconds} s", Every.TotalSeconds);
        }
    }
}
