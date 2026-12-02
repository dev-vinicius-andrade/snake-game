using System.Text.Json.Serialization;

namespace Library.Commons.Game.Server.Entities.Hub.Events;

/// <summary>
/// The game server is going away (a deploy, maintenance): sent to each player before it stops (docs/GAME_DESIGN.md, 5c). <see cref="Kept"/> says whether
/// the player's life was put into keeping, so the page can join again and be put back with what it had.
/// </summary>
public record ServerRestartingEvent
{
    [JsonPropertyName("kept")]
    public bool Kept { get; set; }
}

/// <summary>The life that was kept came back into the snake just born: its mass and how many perks it has, for the notice on the page.</summary>
public record LifeResumedEvent
{
    [JsonPropertyName("score")]
    public long Score { get; set; }

    [JsonPropertyName("perks")]
    public int Perks { get; set; }
}

/// <summary>A page asked to take its snake over again, and there is none to take (it left, died, or the key did not match): it joins afresh through the manager.</summary>
public record NotInRoomEvent
{
}
