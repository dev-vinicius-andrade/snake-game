using System;
using System.Text.Json.Serialization;

namespace Library.Commons.Game.Server.Entities.Hub.Requests;

public class  JoinRoomRequest
{
    [JsonPropertyName("roomId")]
    public Guid RoomId { get; set; }
    [JsonPropertyName("playerTrackableId")]
    public Guid? PlayerTrackableId { get; set; }
    [JsonPropertyName("nickname")]
    public string Nickname { get; set; } = null!;
    /// <summary>A random key the browser keeps (docs/GAME_DESIGN.md, 5c): only its hash is kept, to take the snake over again and to own a kept life as a guest. Older pages send none.</summary>
    [JsonPropertyName("keepKey")]
    public string? KeepKey { get; set; }
}