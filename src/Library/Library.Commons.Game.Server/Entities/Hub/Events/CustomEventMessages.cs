using System.Text.Json.Serialization;

namespace Library.Commons.Game.Server.Entities.Hub.Events;

/// <summary>
/// A custom event in the snapshot (<c>ev</c>, docs/CUSTOM_EVENTS.md): its instance, its phase, the milliseconds left in it, and its area when
/// it has one. How it looks was told once, by <see cref="EventBeginEvent"/>. The whole list is left out while no custom event runs.
/// </summary>
public record SnapshotCustomEvent
{
    /// <summary>The instance, unique in the room for now: the <see cref="EventBeginEvent.I"/> it was told with.</summary>
    [JsonPropertyName("i")]
    public int I { get; set; }

    /// <summary>0 warning (shown, nothing happens yet), 1 on.</summary>
    [JsonPropertyName("p")]
    public int P { get; set; }

    /// <summary>Milliseconds left of the phase.</summary>
    [JsonPropertyName("t")]
    public int T { get; set; }

    /// <summary>Its circle; left out for one on the whole map.</summary>
    [JsonPropertyName("a"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SnapshotEventArea? A { get; set; }
}

/// <summary>A circle: the middle and the radius, in whole world units.</summary>
public record SnapshotEventArea
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    [JsonPropertyName("r")]
    public int R { get; set; }
}

/// <summary>A text in English and, when there is one, Portuguese. Plain text an administrator typed: shown as text, never as markup.</summary>
public record EventText
{
    [JsonPropertyName("en")]
    public string En { get; set; } = string.Empty;

    [JsonPropertyName("pt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Pt { get; set; }
}

/// <summary>A tint over the screen: a colour and how strong it is.</summary>
public record EventTint
{
    [JsonPropertyName("c")]
    public string C { get; set; } = string.Empty;

    [JsonPropertyName("a")]
    public double A { get; set; }
}

/// <summary>
/// How a custom event looks, told once to each player: when it begins, or when the player comes into the room while it runs. A client keeps it
/// by <see cref="I"/> until <see cref="EventEndEvent"/>. A client that does not know the message ignores it; the event still happens.
/// </summary>
public record EventBeginEvent
{
    [JsonPropertyName("i")]
    public int I { get; set; }

    [JsonPropertyName("n")]
    public EventText N { get; set; } = new();

    /// <summary>An icon the client ships (<c>game-icons:name</c> or <c>mdi-name</c>).</summary>
    [JsonPropertyName("ic")]
    public string Ic { get; set; } = string.Empty;

    /// <summary>Its colour, <c>#rrggbb</c>.</summary>
    [JsonPropertyName("col")]
    public string Col { get; set; } = string.Empty;

    /// <summary>A sound id the client has.</summary>
    [JsonPropertyName("snd")]
    public string Snd { get; set; } = string.Empty;

    /// <summary>The banner line, with the placeholders <c>{n}</c>, <c>{s}</c>, <c>{d}</c>; left out: the name.</summary>
    [JsonPropertyName("tx"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EventText? Tx { get; set; }

    [JsonPropertyName("tint"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EventTint? Tint { get; set; }

    /// <summary>Whether to draw an arrow to its area.</summary>
    [JsonPropertyName("cmp")]
    public bool Cmp { get; set; }
}

/// <summary>A custom event is over: the client forgets its look.</summary>
public record EventEndEvent
{
    [JsonPropertyName("i")]
    public int I { get; set; }
}
