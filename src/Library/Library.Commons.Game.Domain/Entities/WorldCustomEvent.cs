namespace Library.Commons.Game.Domain.Entities;

/// <summary>
/// How a custom event looks (docs/CUSTOM_EVENTS.md): told to a player once, when it begins or when the player comes in while it runs. The
/// texts are plain text an administrator typed: a client shows them as text, never as markup.
/// </summary>
public sealed record CustomEventLook(
    string NameEn, string? NamePt, string? TextEn, string? TextPt, string Icon, string Colour, string Sound, string? TintColour, double? TintAlpha,
    bool Compass);

/// <summary>
/// A custom event going on in a room: its instance id (small, unique in the room for now), its look, when its warning ends and it is on, when
/// it ends, and its area (radius 0: the whole map). Which recipe it is, and anything about who is in the room, stays on the server.
/// </summary>
public sealed record WorldCustomEvent(int Id, CustomEventLook Look, DateTimeOffset OnAt, DateTimeOffset EndsAt, double X, double Y, double Radius)
{
    public bool HasArea => Radius > 0;
}
