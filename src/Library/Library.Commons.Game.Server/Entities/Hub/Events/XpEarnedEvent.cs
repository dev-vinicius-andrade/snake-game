using System.Text.Json.Serialization;

namespace Library.Commons.Game.Server.Entities.Hub.Events;

/// <summary>
/// The experience the life that just ended gave the account of the player, and where it now stands (docs/PROGRESSION.md). Sent to its
/// connections only.
/// </summary>
public record XpEarnedEvent
{
    [JsonPropertyName("earned")]
    public long Earned { get; set; }

    /// <summary>All the experience the account ever earned.</summary>
    [JsonPropertyName("total")]
    public long Total { get; set; }

    [JsonPropertyName("level")]
    public int Level { get; set; }

    /// <summary>Experience earned since the level was reached; 0 at the highest level.</summary>
    [JsonPropertyName("intoLevel")]
    public long IntoLevel { get; set; }

    /// <summary>Experience the level takes, from reaching it to the next; 0 at the highest level.</summary>
    [JsonPropertyName("forNext")]
    public long ForNext { get; set; }

    /// <summary>Whether this life took the account to a new level.</summary>
    [JsonPropertyName("leveledUp")]
    public bool LeveledUp { get; set; }

    /// <summary>The part of <see cref="Earned"/> rule mechanics gave (docs/RULE_MECHANICS.md); left out when none.</summary>
    [JsonPropertyName("rules")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long Rules { get; set; }
}
