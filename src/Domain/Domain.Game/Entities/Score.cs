using System.Text.Json.Serialization;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Entities;

[Serializable]
internal record Score():IScore
{

    [JsonPropertyName("currentScore")]
    public long CurrentScore { get; set; }=0;
    [JsonPropertyName("nickname")]
    public string Nickname { get; set; } = null!;
    [JsonPropertyName("badge")]
    public string? Badge { get; set; }
    [JsonPropertyName("badgeId")]
    public string? BadgeId { get; set; }
    [JsonPropertyName("rank")]
    public int Rank { get; set; }
    [JsonPropertyName("me")]
    public bool Me { get; set; }
}