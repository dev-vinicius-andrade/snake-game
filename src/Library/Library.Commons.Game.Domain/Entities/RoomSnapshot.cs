using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Library.Commons.Game.Domain.Entities;

/// <param name="Players">The people in the room.</param>
/// <param name="Snakes">The people and the bot snakes a person that joins now plays with; null when not told.</param>
public sealed record RoomSnapshot(IRoom Room, int Players, int? Snakes = null);
