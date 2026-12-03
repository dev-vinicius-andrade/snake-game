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
        => Write(caller.Level.ToString().ToLowerInvariant(), caller.KeyId, tool, lines, applied, reason, revisionBefore, revisionAfter);

    /// <summary>
    /// Records a change to the MCP server made on the admin page (a key made or revoked): <paramref name="who"/> is both the level and the label (<c>owner</c>),
    /// <paramref name="action"/> names what was done. Never a key or a hash: the lines carry the label, the level and the list prefix only. Never throws.
    /// </summary>
    public void RecordAdminPage(string who, string action, IReadOnlyList<string> lines) => Write(who, who, action, lines, true, null, null, null);

    /// <summary>
    /// Records a change of the game settings (docs/GAME_SETTINGS.md) from any channel: <paramref name="channel"/> (<c>admin</c> for the admin page, <c>mcp</c>)
    /// is kept as the level and <paramref name="actor"/> (a key's label, or <c>owner</c> / <c>admin</c> on the page; never a key or an account) as the label,
    /// with one line per key changed (old and new value). These are read by the MCP tool like its own changes. Never throws.
    /// </summary>
    public void RecordSettings(string channel, string actor, string tool, IReadOnlyList<string> lines, bool applied, string? reason, string? revisionBefore, string? revisionAfter)
        => Write(channel, actor, tool, lines, applied, reason, revisionBefore, revisionAfter);

    private void Write(string level, string label, string tool, IReadOnlyList<string> lines, bool applied, string? reason, string? revisionBefore, string? revisionAfter)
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
                KeyLevel = Cut(level, 16),
                KeyLabel = Cut(label, 32),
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

    /// <summary>What the tool of a change made on the admin page starts with (a key made or revoked: <see cref="RecordAdminPage"/>).</summary>
    public const string AdminPagePrefix = "admin_page.";

    /// <summary>
    /// The newest changes first. <paramref name="take"/> is at most <see cref="MaxPage"/>. Without <paramref name="withAdminPage"/> the changes made on the admin
    /// page (keys made or revoked) are left out: the MCP tool reads it so, as no MCP tool tells anything about the keys. <paramref name="view"/>, when given, is
    /// what a reader may see of each entry (null leaves it out), applied before paging: the game settings only the owner sees are taken out so for anyone else.
    /// </summary>
    public McpChangePage Page(int skip, int take, bool withAdminPage = true, Func<McpChangeEntry, McpChangeEntry?>? view = null)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, MaxPage);
        if (factory is null) return new McpChangePage(false, 0, skip, take, [], NoDatabase);
        try
        {
            using var context = factory.CreateDbContext();
            var rows = withAdminPage ? context.McpChanges : context.McpChanges.Where(row => !row.Tool.StartsWith(AdminPagePrefix));
            if (view is not null)
            {
                // At most MaxRows are kept, so every row can be looked at.
                var seen = rows.AsNoTracking().OrderByDescending(row => row.Id).ToList().Select(Entry).Select(view).OfType<McpChangeEntry>().ToList();
                return new McpChangePage(true, seen.Count, skip, take, seen.Skip(skip).Take(take).ToList(), null);
            }
            var total = rows.Count();
            var items = rows.AsNoTracking().OrderByDescending(row => row.Id).Skip(skip).Take(take).ToList().Select(Entry).ToList();
            return new McpChangePage(true, total, skip, take, items, null);
        }
        catch (Exception exception)
        {
            logger?.LogDebug("The history of MCP changes could not be read ({Reason})", exception.GetType().Name);
            return new McpChangePage(false, 0, skip, take, [], NoTable);
        }
    }

    private static McpChangeEntry Entry(McpChangeRow row)
        => new(row.Id, row.At, row.KeyLevel, row.KeyLabel, row.Tool, row.Summary, row.Outcome, row.Reason, row.RevisionBefore, row.RevisionAfter);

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
