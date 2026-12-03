using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// One MCP key made on the admin page (docs/MCP.md), kept in <c>mcp_keys</c>. Never the key: only its <see cref="Hash"/> (SHA-256 of the key text, lowercase
/// hex, as a device token's) and its <see cref="Prefix"/> (the marker and the first 6 random characters, to recognise it in the list). A row is never deleted:
/// revoking sets <see cref="RevokedAt"/>.
/// </summary>
public sealed class McpKeyRow
{
    public Guid Id { get; set; }

    /// <summary>What the owner typed, shown in the list, the logs and the history instead of the key.</summary>
    public string Label { get; set; } = "";

    /// <summary><c>read</c> or <c>admin</c>.</summary>
    public string Level { get; set; } = "";

    /// <summary>SHA-256 of the key, lowercase hex (64 characters).</summary>
    public string Hash { get; set; } = "";

    /// <summary>The start of the key, not secret: <c>snk_admin_</c> and 6 of its random characters.</summary>
    public string Prefix { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Who made it: <c>owner</c> (the holder of the site admin key or an account with the owner role, the only one the page lets make keys).</summary>
    public string CreatedBy { get; set; } = "";

    /// <summary>
    /// Whether the key acts as the owner (docs/research/CONFIG_ENGINE.md, decision 1): set only for an admin-level key the owner made. Read only together with an
    /// admin <see cref="Level"/>; false for every key made before the column existed (the migration <c>McpOwnerKeys</c> adds it as false).
    /// </summary>
    public bool SpeaksForOwner { get; set; }

    /// <summary>When it was last let in, written at most once a minute.</summary>
    public DateTimeOffset? LastUsedAt { get; set; }

    /// <summary>When it stops working by itself; null: never.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>When it was revoked; null while it is not.</summary>
    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>The table <c>mcp_keys</c>.</summary>
internal static class McpKeyModel
{
    public const int MaxLabel = 32;
    public const int HashLength = 64;
    public const int MaxPrefix = 24;

    public static void Configure(ModelBuilder model)
        => model.Entity<McpKeyRow>(key =>
        {
            key.ToTable("mcp_keys");
            key.HasKey(row => row.Id);
            key.Property(row => row.Id).ValueGeneratedNever();
            key.Property(row => row.Label).HasMaxLength(MaxLabel).IsRequired();
            key.Property(row => row.Level).HasMaxLength(16).IsRequired();
            key.Property(row => row.Hash).HasMaxLength(HashLength).IsRequired();
            key.Property(row => row.Prefix).HasMaxLength(MaxPrefix).IsRequired();
            key.Property(row => row.CreatedBy).HasMaxLength(64).IsRequired();
            key.HasIndex(row => row.Hash).IsUnique();
        });
}
