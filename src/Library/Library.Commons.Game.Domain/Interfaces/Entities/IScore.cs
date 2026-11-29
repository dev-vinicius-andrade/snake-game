namespace Library.Commons.Game.Domain.Interfaces.Entities;

public interface IScore
{
    long CurrentScore { get; set; }
    string Nickname { get; set; }
    /// <summary>The icon of the badge of the snake; null without one.</summary>
    string? Badge { get; set; }
    /// <summary>The id of the achievement the badge is, which the site names it by; null without a badge.</summary>
    string? BadgeId { get; set; }
    
}