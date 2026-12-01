using Application.Manager.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Mcp;

/// <summary>One line of the history of MCP changes, as the admin page and the <c>mcp_changes</c> tool show it.</summary>
public sealed record McpChangeEntry(long Id, DateTimeOffset At, string KeyLevel, string KeyLabel, string Tool, string Summary, string Outcome, string? Reason,
    string? RevisionBefore, string? RevisionAfter);

/// <summary>A page of the history, newest first. <see cref="Stored"/> is false when nothing is kept (no database, or no table yet), with <see cref="Note"/> saying why.</summary>
public sealed record McpChangePage(bool Stored, int Total, int Skip, int Take, IReadOnlyList<McpChangeEntry> Items, string? Note);

/// <summary>
/// The history of the changes made through the MCP server (docs/MCP.md), kept in <c>mcp_changes</c> so it survives a restart. Both write helpers
/// (<see cref="McpGameplayWrites"/>, <see cref="McpCustomEventWrites"/>) record into it, so every write tool is recorded without doing anything itself.
/// Recording never fails a write: without a database, or without the table (the migration not applied yet), it says so once in the log and carries on.
/// Only the newest <see cref="MaxRows"/> rows are kept (trimmed on every insert). Never a key, a token or a hash of either: it is given the key's label only.
/// </summary>
public sealed class McpChangeLog(IDbContextFactory<SnakeDbContext>? factory, TimeProvider time, ILogger<McpChangeLog>? logger = null)
{
    public const int MaxRows = 2000;
    public const int MaxSummary = 1000;
    public const int MaxReason = 500;
    public const int MaxPage = 100;
    public const int DefaultPage = 25;

    public const string Applied = "applied";
    public const string Refused = "refused";

    private const string NoDatabase = "No database is configured, so changes made through MCP are not kept.";
    private const string NoTable = "The history table is not there yet (the McpChanges migration is not applied), so changes made through MCP are not kept.";

    private int _warned;

    /// <summary>Records one change that reached its second call. Never throws.</summary>
    public void Record(McpAccess caller, string tool, IReadOnlyList<string> lines, bool applied, string? reason, string? revisionBefore, string? revisionAfter)
    {
        try
        {
            if (factory is null)
            {
                WarnOnce("no database is configured");
                return;
            }
            using var context = factory.CreateDbContext();
            context.McpChanges.Add(new McpChangeRow
            {
                At = time.GetUtcNow(),
                KeyLevel = Cut(caller.Level.ToString().ToLowerInvariant(), 16),
                KeyLabel = Cut(caller.KeyId, 32),
                Tool = Cut(tool, 64),
                Summary = Cut(string.Join("\n", lines), MaxSummary),
                Outcome = applied ? Applied : Refused,
                Reason = applied || string.IsNullOrWhiteSpace(reason) ? null : Cut(reason, MaxReason),
                RevisionBefore = revisionBefore is null ? null : Cut(revisionBefore, 64),
                RevisionAfter = revisionAfter is null ? null : Cut(revisionAfter, 64),
            });
            context.SaveChanges();
            Trim(context);
            Interlocked.Exchange(ref _warned, 0);
        }
        catch (Exception exception)
        {
            WarnOnce(exception.GetType().Name);
        }
    }

    /// <summary>The newest changes first. <paramref name="take"/> is at most <see cref="MaxPage"/>.</summary>
    public McpChangePage Page(int skip, int take)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, MaxPage);
        if (factory is null) return new McpChangePage(false, 0, skip, take, [], NoDatabase);
        try
        {
            using var context = factory.CreateDbContext();
            var total = context.McpChanges.Count();
            var items = context.McpChanges.AsNoTracking().OrderByDescending(row => row.Id).Skip(skip).Take(take).ToList()
                .Select(row => new McpChangeEntry(row.Id, row.At, row.KeyLevel, row.KeyLabel, row.Tool, row.Summary, row.Outcome, row.Reason, row.RevisionBefore, row.RevisionAfter))
                .ToList();
            return new McpChangePage(true, total, skip, take, items, null);
        }
        catch (Exception exception)
        {
            logger?.LogDebug("The history of MCP changes could not be read ({Reason})", exception.GetType().Name);
            return new McpChangePage(false, 0, skip, take, [], NoTable);
        }
    }

    /// <summary>Keeps the newest <see cref="MaxRows"/>: deletes every row older than the last one to keep.</summary>
    private static void Trim(SnakeDbContext context)
    {
        var firstToDrop = context.McpChanges.OrderByDescending(row => row.Id).Skip(MaxRows).Select(row => (long?)row.Id).FirstOrDefault();
        if (firstToDrop is { } id) context.McpChanges.Where(row => row.Id <= id).ExecuteDelete();
    }

    private void WarnOnce(string why)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0)
            logger?.LogWarning("A change made through MCP was not recorded in its history ({Reason}); the change itself was not affected. This is said once until recording works again", why);
    }

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
