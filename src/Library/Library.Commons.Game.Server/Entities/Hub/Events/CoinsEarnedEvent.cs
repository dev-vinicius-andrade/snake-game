using System.Text.Json.Serialization;

namespace Library.Commons.Game.Server.Entities.Hub.Events;

/// <summary>The coins the life that just ended gave the account of the player (docs/COSMETICS.md). Sent to its connections only.</summary>
public record CoinsEarnedEvent
{
    [JsonPropertyName("earned")]
    public long Earned { get; set; }

    /// <summary>What the account has now.</summary>
    [JsonPropertyName("balance")]
    public long Balance { get; set; }
}
