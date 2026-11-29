namespace Library.Commons.Game.Domain.Interfaces.Services;

/// <summary>
/// Is told the best score of every life that ends, of people and bot snakes, with or without an account, for the score boards of the
/// lobby. Never blocks and never throws: called from the game loop.
/// </summary>
public interface IScoreReporter
{
    /// <param name="accountId">The account the snake played on; null for a snake without one.</param>
    void Report(string name, Guid? accountId, long score);
}
