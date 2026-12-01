namespace Library.Commons.Game.Domain.Entities;

/// <summary>What a shot (or a strike, or the zone) did to a snake, kept for a moment so the players involved can be told.</summary>
/// <param name="Damage">The mass the hit took; for a kill, all the snake had.</param>
/// <param name="Kind">How it ended for the target.</param>
public readonly record struct DamageDealt(
    Guid ShooterGuid, Guid TargetGuid, double X, double Y, double Damage, DamageKind Kind);

public enum DamageKind
{
    /// <summary>The shot took some of the snake's mass, which is its life. The position is where it hit, body or head.</summary>
    Hit,
    /// <summary>
    /// No longer sent: segments had hit points and broke off. A snake's mass is its life now and nothing breaks. Kept so the names on the
    /// wire stay what they were, which a client of the time still reads.
    /// </summary>
    Broke,
    /// <summary>The shot took the last of the snake's mass, or found none, and the snake died.</summary>
    Kill,
    /// <summary>
    /// Not a shot: the snake lost mass to lightning, a meteor or the zone. <c>Damage</c> is the mass lost and the position is the head.
    /// Sent only to the snake that lost it.
    /// </summary>
    Lost,
    /// <summary>
    /// An extra life saved the snake from dying. <c>Damage</c> is the lives it has left and the position is the head. Sent to the snake that
    /// was saved, and to whoever would have killed it.
    /// </summary>
    Saved
}
