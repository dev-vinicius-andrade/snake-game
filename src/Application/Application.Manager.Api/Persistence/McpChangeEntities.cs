using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// One change made through the MCP server that reached its second call (docs/MCP.md): applied, or refused when it was to be applied. Kept in
/// <c>mcp_changes</c>, only the newest <see cref="Mcp.McpChangeLog.MaxRows"/>. Never holds a key, a token, a hash of either, or the name or code of a private room.
/// </summary>
public sealed class McpChangeRow
{
    public long Id { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary><c>read</c> or <c>admin</c>.</summary>
    public string KeyLevel { get; set; } = "";

    /// <summary>Which key of its list (<c>admin-1</c>), never the key.</summary>
    public string KeyLabel { get; set; } = "";

    public string Tool { get; set; } = "";

    /// <summary>The plain-words summary that was shown for confirmation, one line per change, cut at <see cref="Mcp.McpChangeLog.MaxSummary"/>.</summary>
    public string Summary { get; set; } = "";

    /// <summary><c>applied</c> or <c>refused</c>.</summary>
    public string Outcome { get; set; } = "";

    /// <summary>Why it was refused, in plain words; empty when it was applied.</summary>
    public string? Reason { get; set; }

    public string? RevisionBefore { get; set; }

    public string? RevisionAfter { get; set; }
}

/// <summary>The table <c>mcp_changes</c>.</summary>
internal static class McpChangeModel
{
    public static void Configure(ModelBuilder model)
        => model.Entity<McpChangeRow>(change =>
        {
            change.ToTable("mcp_changes");
            change.HasKey(row => row.Id);
            change.Property(row => row.KeyLevel).HasMaxLength(16).IsRequired();
            change.Property(row => row.KeyLabel).HasMaxLength(32).IsRequired();
            change.Property(row => row.Tool).HasMaxLength(64).IsRequired();
            change.Property(row => row.Summary).HasMaxLength(Mcp.McpChangeLog.MaxSummary).IsRequired();
            change.Property(row => row.Outcome).HasMaxLength(16).IsRequired();
            change.Property(row => row.Reason).HasMaxLength(Mcp.McpChangeLog.MaxReason);
            change.Property(row => row.RevisionBefore).HasMaxLength(64);
            change.Property(row => row.RevisionAfter).HasMaxLength(64);
        });
}
