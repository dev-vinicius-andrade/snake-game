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

    /// <summary>What the life gave by what it did: size, kills, foods, feats and time alive.</summary>
    [JsonPropertyName("life")]
    public long Life { get; set; }

    /// <summary>What the achievements the life unlocked gave.</summary>
    [JsonPropertyName("achievements")]
    public long Achievements { get; set; }

    /// <summary>The coins of the first life of the day that did something; 0 when it was not that.</summary>
    [JsonPropertyName("daily")]
    public long Daily { get; set; }
}
