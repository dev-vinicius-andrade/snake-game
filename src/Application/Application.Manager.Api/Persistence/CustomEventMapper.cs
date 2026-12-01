using System.Text.Json;
using Domain.Game.Rules;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Persistence;

/// <summary>
/// Moves the custom events of a <see cref="GameplayConfig"/> to <c>custom_events</c> and back. A database without the table (the migration
/// <c>CustomEvents</c> not applied yet) reads as no custom events and saves the rest of the config as before; only a save that carries custom
/// events is refused there, with the reason.
/// </summary>
internal static class CustomEventMapper
{
    /// <summary>What the <c>definition</c> column holds: everything of a recipe that has no column of its own.</summary>
    private sealed record Body
    {
        public int Version { get; init; } = CustomEventDefinition.CurrentVersion;
        public bool Compass { get; init; } = true;
        public int MinIntervalSeconds { get; init; }
        public int MaxIntervalSeconds { get; init; }
        public int MinPlayers { get; init; }
        public int DurationSeconds { get; init; }
        public int WarningSeconds { get; init; }
        public CustomEventPlace Place { get; init; }
        public int Radius { get; init; }
        public List<CustomEventEffect> Effects { get; init; } = [];
    }

    private static readonly JsonSerializerOptions Json = new(GameplayConfig.Json) { WriteIndented = false };

    /// <summary>Whether the table is there. A query that fails outside a transaction leaves the connection usable.</summary>
    public static bool TableExists(SnakeDbContext context)
    {
        try
        {
            _ = context.CustomEvents.AsNoTracking().OrderBy(row => row.Id).Take(0).ToList();
            return true;
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            return false;
        }
    }

    /// <summary>The recipes in their saved order; none when the table is missing.</summary>
    public static List<CustomEventDefinition> Read(SnakeDbContext context)
    {
        if (!TableExists(context)) return [];
        return context.CustomEvents.AsNoTracking().OrderBy(row => row.SortOrder).ToList().Select(FromRow).ToList();
    }

    /// <summary>Replaces every row with these recipes, in a transaction the caller holds. Keeps when each was first made.</summary>
    public static void Replace(SnakeDbContext context, IReadOnlyList<CustomEventDefinition> events, DateTimeOffset now)
    {
        var created = context.CustomEvents.AsNoTracking().Select(row => new { row.Id, row.CreatedAt }).ToDictionary(row => row.Id, row => row.CreatedAt);
        context.CustomEvents.ExecuteDelete();
        for (var order = 0; order < events.Count; order++)
            context.CustomEvents.Add(ToRow(events[order], order, created.GetValueOrDefault(events[order].Id, now), now));
    }

    public static CustomEventRow ToRow(CustomEventDefinition definition, int order, DateTimeOffset createdAt, DateTimeOffset now)
    {
        var cost = CustomEventRules.CostOf(definition);
        var body = new Body
        {
            Version = definition.Version, Compass = definition.Compass, MinIntervalSeconds = definition.MinIntervalSeconds, MaxIntervalSeconds = definition.MaxIntervalSeconds,
            MinPlayers = definition.MinPlayers, DurationSeconds = definition.DurationSeconds, WarningSeconds = definition.WarningSeconds, Place = definition.Place,
            Radius = definition.Radius, Effects = definition.Effects,
        };
        return new CustomEventRow
        {
            Id = definition.Id, NameEn = definition.NameEn, NamePt = Blank(definition.NamePt), Status = (int)definition.Status, Icon = definition.Icon,
            Colour = definition.Colour, Sound = definition.Sound, TintColour = Blank(definition.TintColour), TintAlpha = definition.TintAlpha,
            TextEn = definition.TextEn ?? "", TextPt = Blank(definition.TextPt), Definition = JsonSerializer.Serialize(body, Json),
            DefinitionVersion = definition.Version, Danger = cost.Danger, CostBytes = cost.SnapshotBytes, SortOrder = order, CreatedAt = createdAt, UpdatedAt = now,
        };
    }

    public static CustomEventDefinition FromRow(CustomEventRow row)
    {
        var body = JsonSerializer.Deserialize<Body>(row.Definition, Json) ?? new Body();
        return new CustomEventDefinition
        {
            Id = row.Id, Status = (CustomEventStatus)row.Status, Version = row.DefinitionVersion, NameEn = row.NameEn, NamePt = row.NamePt,
            TextEn = Blank(row.TextEn), TextPt = row.TextPt, Icon = row.Icon, Colour = row.Colour, Sound = row.Sound, TintColour = row.TintColour,
            TintAlpha = row.TintAlpha, Compass = body.Compass, MinIntervalSeconds = body.MinIntervalSeconds, MaxIntervalSeconds = body.MaxIntervalSeconds,
            MinPlayers = body.MinPlayers, DurationSeconds = body.DurationSeconds, WarningSeconds = body.WarningSeconds, Place = body.Place, Radius = body.Radius,
            Effects = body.Effects ?? [],
        };
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
