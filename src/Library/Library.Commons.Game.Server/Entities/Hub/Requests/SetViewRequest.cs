namespace Library.Commons.Game.Server.Entities.Hub.Requests;

/// <summary>How much of the world the screen of the player shows, in world units. The server sends what is in it and a little around.</summary>
public record SetViewRequest(double Width, double Height);
