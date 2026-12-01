using System.Text.Json.Serialization;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Rules;

/// <summary>Whether a custom event runs: never (a draft), only in rooms an administrator switched it on in, or in every room by its schedule.</summary>
public enum CustomEventStatus
{
    Off = 0,
    Trial = 1,
    Live = 2
}

/// <summary>Where a custom event happens: the whole map, a circle at a random spot of the room, or a circle around a random snake (taken when it begins).</summary>
public enum CustomEventPlace
{
    Map = 0,
    Circle = 1,
    AroundSnake = 2
}

/// <summary>The building blocks an event is made of (docs/CUSTOM_EVENTS.md). Step 1 has three.</summary>
public enum CustomEventBlock
{
    /// <summary>Strikes marked inside the area, falling after their warning, through the same strike code as lightning and meteors.</summary>
    Strikes = 0,
    /// <summary>Food falls inside the area, ordinary or rich, through the food field as the fruit shower's does.</summary>
    FoodRain = 1,
    /// <summary>Every snake whose head is inside the area has a power-up effect while it is inside.</summary>
    AreaEffect = 2
}

/// <summary>
/// One effect of a custom event: a block and its numbers, on from <see cref="FromSecond"/> to <see cref="ToSecond"/> of the event (after its
/// warning). The fields of the other blocks are ignored. None of them is a damage number: a strike takes what lightning or a meteor takes.
/// </summary>
public sealed record CustomEventEffect
{
    public CustomEventBlock Block { get; init; }

    /// <summary>Second of the event (0 is when it begins, after the warning) from which the effect is on.</summary>
    public int FromSecond { get; init; }

    /// <summary>Second up to which it is on; null: to the end of the event.</summary>
    public int? ToSecond { get; init; }

    // Strikes

    /// <summary>Strikes marked over the time of the effect.</summary>
    public int Count { get; init; } = 8;

    /// <summary>World units a strike reaches.</summary>
    public int StrikeRadius { get; init; } = 90;

    /// <summary>How long each strike is marked before it falls.</summary>
    public int WarningMilliseconds { get; init; } = 1500;

    /// <summary>Share (0 to 1) of strikes aimed near the head of a random living snake inside the area.</summary>
    public double AimedShare { get; init; } = 0.25;

    /// <summary>How the strikes look and what they count as in the stats: lightning or meteors.</summary>
    public WorldStrikeKind Look { get; init; } = WorldStrikeKind.Lightning;

    /// <summary>Whether a strike on a head hits it (as lightning does); off, the default, a strike only takes body segments and never kills.</summary>
    public bool HeadsToo { get; init; }

    // Food rain

    /// <summary>Foods that fall every second.</summary>
    public double PerSecond { get; init; } = 8;

    /// <summary>The mass each food gives: 1 is ordinary food, more is rich food.</summary>
    public int ValueFactor { get; init; } = 1;

    // Area effect

    /// <summary>The power-up effect snakes inside have (a <see cref="PowerUpKind.Effect"/>).</summary>
    public string? Effect { get; init; }

    /// <summary>How strong it is, in the range of that power-up.</summary>
    public double Amount { get; init; }

    /// <summary>The second of the event the effect ends at, for an event of <paramref name="durationSeconds"/>.</summary>
    public int EndSecond(int durationSeconds) => Math.Min(ToSecond ?? durationSeconds, durationSeconds);
}

/// <summary>
/// A world event an administrator made on the admin page from building blocks (docs/CUSTOM_EVENTS.md): how it looks, when it comes, where it
/// happens and what happens. It has no damage number of its own. Checked by <see cref="CustomEventRules"/>.
/// </summary>
public sealed record CustomEventDefinition : IScheduledEvent
{
    /// <summary>The shape of a recipe this code reads; stored with it so a later shape can read an older one.</summary>
    public const int CurrentVersion = 1;

    /// <summary><c>[a-z0-9-]</c>, 2 to 40, never the key of a built-in event. A room switches it as <c>event:&lt;id&gt;</c>.</summary>
    public string Id { get; init; } = "";

    public CustomEventStatus Status { get; init; } = CustomEventStatus.Off;

    public int Version { get; init; } = CurrentVersion;

    /// <summary>The name players see, in English. Plain text.</summary>
    public string NameEn { get; init; } = "";

    /// <summary>The name in Portuguese; empty or missing: the English one.</summary>
    public string? NamePt { get; init; }

    /// <summary>The line of the banner while it is on, in English, with the placeholders <c>{n}</c> (name), <c>{s}</c> (seconds) and <c>{d}</c> (distance). Empty: the name.</summary>
    public string? TextEn { get; init; }

    public string? TextPt { get; init; }

    /// <summary>An icon the client ships: <c>game-icons:name</c> or <c>mdi-name</c>.</summary>
    public string Icon { get; init; } = "mdi-star-four-points";

    /// <summary>The colour of its banner, area and strikes, <c>#rrggbb</c>.</summary>
    public string Colour { get; init; } = "#ffd23f";

    /// <summary>A sound the client has (docs/SOUND.md), played when it begins.</summary>
    public string Sound { get; init; } = "shower";

    /// <summary>An optional tint over the screen while it is on, <c>#rrggbb</c>.</summary>
    public string? TintColour { get; init; }

    /// <summary>How strong the tint is, 0 to <see cref="CustomEventLimits.MaxTintAlpha"/>.</summary>
    public double? TintAlpha { get; init; }

    /// <summary>Whether the banner shows an arrow to the area.</summary>
    public bool Compass { get; init; } = true;

    public int MinIntervalSeconds { get; init; } = 300;

    public int MaxIntervalSeconds { get; init; } = 600;

    /// <summary>Snakes needed in the room, counted as for the built-in events.</summary>
    public int MinPlayers { get; init; } = 1;

    /// <summary>How long it is on, after the warning.</summary>
    public int DurationSeconds { get; init; } = 40;

    /// <summary>How long it is shown (area and banner) before anything happens.</summary>
    public int WarningSeconds { get; init; } = 5;

    public CustomEventPlace Place { get; init; } = CustomEventPlace.Circle;

    /// <summary>The radius of the circle; not read for the whole map.</summary>
    public int Radius { get; init; } = 400;

    public List<CustomEventEffect> Effects { get; init; } = [];

    /// <summary>Not "off": it may run somewhere.</summary>
    [JsonIgnore]
    public bool Enabled => Status != CustomEventStatus.Off;

    /// <summary>
    /// Whether it runs in the room by itself: a Live one unless the room switched it off, a Trial one only where it was switched on
    /// (<c>event:&lt;id&gt;</c>). Off: nowhere.
    /// </summary>
    public bool AppliesTo(IRoom? room)
        => Enabled && RoomNames.Allows("event", Id, [], [], room, offUntilNamed: Status == CustomEventStatus.Trial);

    /// <summary>Whether the event has an area smaller than the room.</summary>
    [JsonIgnore]
    public bool HasArea => Place != CustomEventPlace.Map;

    /// <summary>Seconds from the warning to the end.</summary>
    [JsonIgnore]
    public int TotalSeconds => WarningSeconds + DurationSeconds;

    /// <summary>The name in a language (<c>en</c>, <c>pt</c>); English when there is none in it.</summary>
    public string NameIn(string language)
        => language == "pt" && !string.IsNullOrWhiteSpace(NamePt) ? NamePt! : NameEn;
}
