using Domain.Game.Rules;

namespace Domain.Game.Settings;

/// <summary>
/// A settings group whose numbers bound another part of the config (a cap that the perks or the events must fit under): a change of it is
/// checked against the rest of the config too, so it is refused on its own keys instead of later by <see cref="GameplayConfig.EnsureValid"/>.
/// </summary>
public interface ISettingsGroupWithin : ISettingsGroup
{
    /// <summary>Throws an <see cref="ArgumentException"/> when the rest of <paramref name="config"/> does not hold up with these numbers.</summary>
    void EnsureValidWithin(GameplayConfig config);
}
