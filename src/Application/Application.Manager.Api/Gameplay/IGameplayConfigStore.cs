using Domain.Game.Rules;

namespace Application.Manager.Api.Gameplay;

/// <summary>Where the gameplay config the game servers run on is kept: a file (<see cref="GameplayConfigStore"/>) or the database tables.</summary>
public interface IGameplayConfigStore
{
    /// <summary>The config in force and its revision.</summary>
    GameplayDocument Current { get; }

    /// <summary>Saves a config that holds up and makes it the current one. Throws, and changes nothing, when it does not.</summary>
    GameplayDocument Update(GameplayConfig config);

    /// <summary>
    /// Saves what <paramref name="change"/> makes of the config in force, provided its revision is still <paramref name="expectedRevision"/>; the revision is
    /// compared where the save happens, so two writers cannot both win. Null, saving nothing, when the revision moved on. When <paramref name="change"/>
    /// gives null there is nothing to save, and the config in force is answered as it is. Throws, and changes nothing, when <paramref name="change"/> throws
    /// or the changed config does not hold up. <paramref name="change"/> and the check run before the store is locked, so <see cref="Current"/> never waits
    /// for them: when another writer moves the revision on meanwhile, what <paramref name="change"/> made is dropped and null is answered.
    /// </summary>
    GameplayDocument? UpdateIf(string expectedRevision, Func<GameplayConfig, GameplayConfig?> change);
}
