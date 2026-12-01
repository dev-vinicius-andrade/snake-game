using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// One custom world event an administrator made (docs/CUSTOM_EVENTS.md, section 6): its look in columns, the rest (timing, area, effects) in
/// <see cref="Definition"/> as JSON. Part of the gameplay config: a save replaces every row with the rest. The columns of the later steps (a date
/// window, stats, a script) are in the table already and stay empty until those steps read them.
/// </summary>
public sealed class CustomEventRow
{
    public string Id { get; set; } = "";

    public string NameEn { get; set; } = "";

    public string? NamePt { get; set; }

    /// <summary>0 off, 1 trial, 2 live.</summary>
    public int Status { get; set; }

    public string Icon { get; set; } = "";

    public string Colour { get; set; } = "";

    public string Sound { get; set; } = "";

    public string? TintColour { get; set; }

    public double? TintAlpha { get; set; }

    /// <summary>The line of the lobby banner (step 2); empty until then.</summary>
    public string BannerEn { get; set; } = "";

    public string? BannerPt { get; set; }

    /// <summary>The line of the in-game banner, with its placeholders.</summary>
    public string TextEn { get; set; } = "";

    public string? TextPt { get; set; }

    /// <summary>The timing, the area and the effects, as JSON (jsonb on Postgres).</summary>
    public string Definition { get; set; } = "{}";

    public int DefinitionVersion { get; set; }

    /// <summary>A script (step 5); never set yet.</summary>
    public string? Script { get; set; }

    /// <summary>Worked out on save: the mass its worst second can take, and the bytes it adds to a snapshot.</summary>
    public int Danger { get; set; }

    public int CostBytes { get; set; }

    public string? StatKeyWins { get; set; }

    public string? StatKeyPlays { get; set; }

    public DateTimeOffset? StartsAt { get; set; }

    public DateTimeOffset? EndsAt { get; set; }

    /// <summary>A bitmask of the days of the week, Sunday the lowest bit.</summary>
    public int? DaysOfWeek { get; set; }

    public TimeOnly? TimeFrom { get; set; }

    public TimeOnly? TimeTo { get; set; }

    public string? TimeZone { get; set; }

    public bool StopAtEnd { get; set; }

    public double? IntervalScale { get; set; }

    public string? CopiedFrom { get; set; }

    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>The table <c>custom_events</c>.</summary>
internal static class CustomEventModel
{
    public static void Configure(ModelBuilder model)
        => model.Entity<CustomEventRow>(custom =>
        {
            custom.ToTable("custom_events");
            custom.HasKey(row => row.Id);
            custom.Property(row => row.Id).HasMaxLength(Domain.Game.Rules.CustomEventLimits.MaxIdLength);
            custom.Property(row => row.NameEn).HasMaxLength(Domain.Game.Rules.CustomEventLimits.MaxNameLength).IsRequired();
            custom.Property(row => row.NamePt).HasMaxLength(Domain.Game.Rules.CustomEventLimits.MaxNameLength);
            custom.Property(row => row.Icon).HasMaxLength(Domain.Game.Rules.CustomEventLimits.MaxIconLength).IsRequired();
            custom.Property(row => row.Colour).HasMaxLength(7).IsRequired();
            custom.Property(row => row.Sound).HasMaxLength(32).IsRequired();
            custom.Property(row => row.TintColour).HasMaxLength(7);
            custom.Property(row => row.BannerEn).HasMaxLength(Domain.Game.Rules.CustomEventLimits.MaxTextLength).IsRequired();
            custom.Property(row => row.BannerPt).HasMaxLength(Domain.Game.Rules.CustomEventLimits.MaxTextLength);
            custom.Property(row => row.TextEn).HasMaxLength(Domain.Game.Rules.CustomEventLimits.MaxTextLength).IsRequired();
            custom.Property(row => row.TextPt).HasMaxLength(Domain.Game.Rules.CustomEventLimits.MaxTextLength);
            custom.Property(row => row.Definition).HasColumnType("jsonb").IsRequired();
            custom.Property(row => row.StatKeyWins).HasMaxLength(64);
            custom.Property(row => row.StatKeyPlays).HasMaxLength(64);
            custom.Property(row => row.TimeZone).HasMaxLength(64);
            custom.Property(row => row.CopiedFrom).HasMaxLength(64);
        });
}
