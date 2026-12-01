using System.ComponentModel;
using System.Reflection;
using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// The custom events an administrator made (docs/CUSTOM_EVENTS.md) and what a recipe is made of. Read only, and always through <see cref="CustomEventsAdmin"/>, as
/// the admin page reads them. The names and texts in a recipe were typed by an administrator.
/// </summary>
[McpServerToolType]
public sealed class CustomEventReadTools(CustomEventsAdmin events)
{
    /// <summary>The most events one listing gives; there are at most <see cref="CustomEventLimits.MaxEvents"/> in all.</summary>
    public const int MaxPage = 50;

    [McpServerTool(Name = "custom_events", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The custom world events administrators made (docs/CUSTOM_EVENTS.md), in the order they were made: each with its id, names, status (Off is a draft, Trial runs only in "
                 + "rooms where it is switched on, Live runs in every room), how often, how long, and what it costs (objects alive at once, snapshot bytes, danger). Paged: skip "
                 + "and take. Read one in full with custom_event. " + McpDescriptions.Data)]
    public CallToolResult CustomEvents(
        [Description("How many events to skip. Default 0.")] int skip = 0,
        [Description("How many events to give, 1 to 50. Default 25.")] int take = 25)
    {
        var all = events.List();
        var page = all.Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, MaxPage)).ToList();
        return McpResults.Ok(new
        {
            total = all.Count,
            skip = Math.Max(0, skip),
            events = page.Select(listing => new
            {
                id = listing.Event.Id,
                nameEn = listing.Event.NameEn,
                namePt = listing.Event.NamePt,
                status = listing.Event.Status,
                place = listing.Event.Place,
                minIntervalSeconds = listing.Event.MinIntervalSeconds,
                maxIntervalSeconds = listing.Event.MaxIntervalSeconds,
                durationSeconds = listing.Event.DurationSeconds,
                effects = listing.Event.Effects.Count,
                danger = listing.Cost.Danger,
                cost = listing.Cost,
            }),
        });
    }

    [McpServerTool(Name = "custom_event", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("One custom event in full by id: the whole recipe (look, when, where, effects) and what it costs. It is exactly the shape save_custom_event takes. " + McpDescriptions.Data)]
    public CallToolResult CustomEvent([Description("The id of the event, as custom_events lists it.")] string id)
    {
        if (events.Get(id ?? "") is not { } found)
            return McpResults.Error($"There is no custom event '{Shorten(id)}'. They are: {string.Join(", ", events.List().Select(listing => listing.Event.Id).DefaultIfEmpty("none made yet"))}.");
        return McpResults.Ok(new { @event = found, cost = CustomEventRules.CostOf(found) });
    }

    [McpServerTool(Name = "custom_event_options", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("What a custom event recipe is made of, so one can be written without guessing: the fields and their defaults, the sounds, power-up effects, statuses, places, "
                 + "blocks (what each reads) and strike looks that exist, every limit, the rules for ids, icons and colours, a valid example recipe, and what the calling key may "
                 + "and may not do with events. Check a recipe with check_custom_event before saving it.")]
    public CallToolResult CustomEventOptions()
    {
        var effectDefaults = new CustomEventEffect();
        return McpResults.Ok(new
        {
            recipeFields = CustomEventParts.RecipeFieldNames,
            recipeDefaults = new CustomEventDefinition(),
            effectFields = CustomEventParts.EffectFieldNames,
            blocks = new[]
            {
                Block(CustomEventBlock.Strikes, "Strikes marked inside the area, falling after their warning; they take what lightning or a meteor takes (no damage number of their own).",
                    ["count", "strikeRadius", "warningMilliseconds", "aimedShare", "look", "headsToo"], effectDefaults),
                Block(CustomEventBlock.FoodRain, "Food falls at random inside the area; a valueFactor above 1 is rich food.", ["perSecond", "valueFactor"], effectDefaults),
                Block(CustomEventBlock.AreaEffect, "Every living snake whose head is inside has a power-up effect (one of areaEffects) while it is inside.", ["effect", "amount"], effectDefaults),
            },
            effectTiming = "Every effect also has fromSecond and toSecond (seconds into the event, after its warning; toSecond left out means to the end). An event has 1 to "
                           + $"{CustomEventLimits.MaxEffects} effects.",
            statuses = Enum.GetNames<CustomEventStatus>(),
            statusMeaning = new
            {
                off = CustomEventParts.StatusMeaning(CustomEventStatus.Off),
                trial = CustomEventParts.StatusMeaning(CustomEventStatus.Trial) + " (a room's choices: event:<id>)",
                live = CustomEventParts.StatusMeaning(CustomEventStatus.Live),
            },
            places = Enum.GetNames<CustomEventPlace>(),
            looks = Enum.GetNames<WorldStrikeKind>(),
            sounds = CustomEventRules.Sounds,
            placeholders = CustomEventRules.Placeholders,
            placeholderMeaning = "{n} the event's name, {s} seconds left, {d} distance to the area. Text may hold no other {placeholder}, no < or >, no control characters.",
            areaEffects = PerkReward.PowerUpKinds.Select(kind => new { effect = kind.Effect, maxAmount = kind.MaxAmount, isShare = kind.IsShare, isSwitch = kind.IsSwitch }),
            ids = new
            {
                rule = $"{CustomEventLimits.MinIdLength} to {CustomEventLimits.MaxIdLength} small letters, digits or dashes; never the name of a built-in event; unique.",
                notAllowed = CustomEventRules.BuiltInIds.Order(StringComparer.Ordinal),
            },
            icon = $"{IconNames.Rule}: an icon the game's client draws. The names that ship are in the icons tool (game-icons: Game Icons, pixelarticons: Pixelarticons pixel art, ph: Phosphor); any mdi- name is drawn from the client's font; a name in a known set that does not ship is drawn as a star. Default mdi-star-four-points.",
            colour = "#rrggbb",
            limits = Limits(),
            exampleRecipe = Example,
            thisKey = new
            {
                level = "mcp admin (not the owner)",
                may = "make events, change them, keep them Off or Trial, start one now in a room, take one off Live (set it Off or Trial), delete one",
                mayNot = "put an event Live, or change an event that is Live: only the owner does that, on the admin page with the site's admin key",
            },
        });
    }

    /// <summary>The gold rush of docs/CUSTOM_EVENTS.md, as a Trial event: a valid recipe to start from.</summary>
    public static CustomEventDefinition Example { get; } = new()
    {
        Id = "gold-rush", Status = CustomEventStatus.Trial, NameEn = "Gold rush", NamePt = "Corrida do ouro", TextEn = "{n}: gold falls on the circle, {s}s",
        Icon = "mdi-star-four-points", Colour = "#ffd23f", Sound = "shower", MinIntervalSeconds = 300, MaxIntervalSeconds = 600, MinPlayers = 1,
        DurationSeconds = 40, WarningSeconds = 5, Place = CustomEventPlace.Circle, Radius = 400,
        Effects =
        [
            new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 12, ValueFactor = 4 },
            new CustomEventEffect { Block = CustomEventBlock.Strikes, Count = 8, StrikeRadius = 90, WarningMilliseconds = 1500, AimedShare = 0.25, Look = WorldStrikeKind.Lightning },
        ],
    };

    private static object Block(CustomEventBlock block, string what, string[] fields, CustomEventEffect defaults)
    {
        var read = typeof(CustomEventEffect).GetProperties().ToDictionary(property => CamelCase(property.Name), property => property.GetValue(defaults));
        return new { block = block.ToString(), what, fields, defaults = fields.ToDictionary(field => field, field => read[field]) };
    }

    private static string CamelCase(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>Every number limit of <see cref="CustomEventLimits"/>, by name, so a limit added later shows without an edit here.</summary>
    private static SortedDictionary<string, object?> Limits()
        => new(typeof(CustomEventLimits).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.GetRawConstantValue() is int or long or double)
            .ToDictionary(field => CamelCase(field.Name), field => field.GetRawConstantValue()), StringComparer.Ordinal);

    private static string Shorten(string? text) => text is null ? "" : text.Length > 64 ? text[..64] + "..." : text;
}
