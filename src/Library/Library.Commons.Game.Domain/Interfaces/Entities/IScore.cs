namespace Library.Commons.Game.Domain.Interfaces.Entities;

public interface IScore
{
    long CurrentScore { get; set; }
    string Nickname { get; set; }
    /// <summary>The icon of the badge of the snake; null without one.</summary>
    string? Badge { get; set; }
    
}