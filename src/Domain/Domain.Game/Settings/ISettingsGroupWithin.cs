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

/// <summary>
/// A settings group the game servers play by. It matters for an owner-only group only (<c>bots</c>, <c>botBrain</c>): the config the game servers fetch
/// keeps it, while an owner-only group only the manager reads (<c>botCareer</c>) never leaves the manager but to the owner. A group with no owner-only
/// setting is in that config anyway.
/// </summary>
public interface IGameServerSettingsGroup : ISettingsGroup;
