namespace Library.Commons.Game.Server.Entities.Hub.Requests;

/// <summary>How much of the world the screen of the player shows, in world units. The server sends what is in it and a little around.</summary>
/// <param name="FoodChanges">The client takes the foods as changes (what appeared, what went) instead of the whole list each time.</param>
/// <param name="SnakeChanges">
/// The client keeps what seldom changes of each snake (see SnapshotSnake) and takes it only when a snake is new to it or one of them changes.
/// </param>
public record SetViewRequest(double Width, double Height, bool FoodChanges = false, bool SnakeChanges = false);
