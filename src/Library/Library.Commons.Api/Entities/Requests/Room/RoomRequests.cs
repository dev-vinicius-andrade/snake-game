using System.Text.Json.Serialization;

namespace Library.Commons.Api.Entities.Requests.Room;

/// <summary>Sent by a game server when a private room was made for a player.</summary>
public class RoomCreatedRequest
{
    [JsonPropertyName("roomId")]
    public Guid RoomId { get; set; }
    [JsonPropertyName("code")]
    public string Code { get; set; } = null!;
    [JsonPropertyName("name")]
    public string? Name { get; set; }
    [JsonPropertyName("maxPlayers")]
    public int MaxPlayers { get; set; }
    [JsonPropertyName("gameServerUrl")]
    public string GameServerUrl { get; set; } = null!;
    [JsonPropertyName("baseUrl")]
    public string BaseUrl { get; set; } = null!;
    /// <summary>What the room does differently from the default gameplay: feature name to preset name. Null: nothing.</summary>
    [JsonPropertyName("gameplay")]
    public Dictionary<string, string>? Gameplay { get; set; }
}

/// <summary>Why a join or a room creation did not work, for the player.</summary>
public class FailureRequest
{
    [JsonPropertyName("reason")]
    public string Reason { get; set; } = null!;
}

public class RoomSummary
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; }
    [JsonPropertyName("code")]
    public string? Code { get; set; }
    [JsonPropertyName("name")]
    public string? Name { get; set; }
    [JsonPropertyName("isPrivate")]
    public bool IsPrivate { get; set; }
    [JsonPropertyName("players")]
    public int Players { get; set; }
    /// <summary>
    /// The snakes a person that joins now plays with: the people and the bot snakes. Null from a game server that does not tell
    /// (then the people are all there is to show). <see cref="Players"/> stays the people: it is what the capacity counts.
    /// </summary>
    [JsonPropertyName("snakes")]
    public int? Snakes { get; set; }
    [JsonPropertyName("maxPlayers")]
    public int MaxPlayers { get; set; }
    /// <summary>
    /// The most people the room takes: its own <see cref="MaxPlayers"/>, or the limit of its game server when it has none (a public
    /// room). Null from a game server that does not tell.
    /// </summary>
    [JsonPropertyName("capacity")]
    public int? Capacity { get; set; }
    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>What the room does differently from the default gameplay: feature name to preset name. Null: nothing.</summary>
    [JsonPropertyName("gameplay")]
    public Dictionary<string, string>? Gameplay { get; set; }
}

/// <summary>What a game server sends every few seconds: all of its rooms. Rooms missing from it are gone.</summary>
public class RoomHeartbeatRequest
{
    [JsonPropertyName("gameServerUrl")]
    public string GameServerUrl { get; set; } = null!;
    [JsonPropertyName("baseUrl")]
    public string BaseUrl { get; set; } = null!;
    [JsonPropertyName("rooms")]
    public List<RoomSummary> Rooms { get; set; } = new();
}
