namespace Library.Commons.Game.Domain.Interfaces.Entities;

public interface IScore
{
    long CurrentScore { get; set; }
    string Nickname { get; set; }
    /// <summary>The icon of the badge of the snake; null without one.</summary>
    string? Badge { get; set; }
    /// <summary>The id of the achievement the badge is, which the site names it by; null without a badge.</summary>
    string? BadgeId { get; set; }
    /// <summary>The place of the snake in its room, 1 for the biggest; 0 when not said.</summary>
    int Rank { get; set; }
    /// <summary>True on the row of the player the ranking is sent to.</summary>
    bool Me { get; set; }
    
}