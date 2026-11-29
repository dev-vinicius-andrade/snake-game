namespace Library.Commons.Game.Domain.Entities;

/// <summary>The badge a player wears next to its name: an achievement of its account (docs/ACHIEVEMENTS.md).</summary>
/// <param name="Id">The id of the achievement, which is what its name and description are looked up by.</param>
/// <param name="Icon">Its icon, such as <c>game-icons:crown</c>.</param>
public sealed record PlayerBadge(string Id, string Icon);
