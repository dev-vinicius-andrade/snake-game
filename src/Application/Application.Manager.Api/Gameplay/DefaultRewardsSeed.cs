using Domain.Game.Rules;

namespace Application.Manager.Api.Gameplay;

/// <summary>
/// Puts the default rewards (<see cref="DefaultRewards"/>) into a gameplay config that was saved before they existed. It acts only on a config
/// where no reward was ever made and nothing picks one; a catalog with any reward, or an event or prize that picks one, is left exactly as it is.
/// No schema change is needed: it is an ordinary save of the config.
/// </summary>
public static class DefaultRewardsSeed
{
    /// <summary>True when the defaults were put in.</summary>
    public static bool Run(IGameplayConfigStore store, ILogger? logger = null)
    {
        var current = store.Current;
        if (!DefaultRewards.IsUntouched(current.Config)) return false;
        // On the revision it looked at, so a change saved meanwhile is never put back; then the config is not untouched any more as far as it knows.
        if (store.UpdateIf(current.Revision, config => DefaultRewards.IsUntouched(config) ? DefaultRewards.Apply(config) : null) is not { } saved
            || saved.Revision == current.Revision) return false;
        logger?.LogInformation("The gameplay config had no rewards; the default power-up rewards were put in");
        return true;
    }
}
