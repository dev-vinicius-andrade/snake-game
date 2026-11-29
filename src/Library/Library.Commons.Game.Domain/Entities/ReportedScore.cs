namespace Library.Commons.Game.Domain.Entities;

/// <summary>The best score of a life that ended, for the score boards of the lobby.</summary>
/// <param name="Name">The name the snake played under.</param>
/// <param name="AccountId">The account it played on; null for a snake without one.</param>
public sealed record ReportedScore(string Name, Guid? AccountId, long Score);
