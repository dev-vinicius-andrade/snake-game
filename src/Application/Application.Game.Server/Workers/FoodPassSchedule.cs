namespace Application.Game.Server.Workers;

/// <summary>
/// When the passes of <see cref="FoodGeneratorWorkerService"/> are due: the world pass (prizes and the perk scripts of the rooms) every
/// <see cref="WorldPassInterval"/>, as it always was, and the food pass every refill interval in force
/// (<see cref="Domain.Game.Rules.FoodOptions.RefillIntervalMilliseconds"/>), read at each check so a change counts from the last food pass.
/// With the default interval both are due together, one pass a second as before. Times are what has elapsed since the worker started.
/// </summary>
public sealed class FoodPassSchedule
{
    /// <summary>Time between two world passes. Not a rule of food: how often prizes and room scripts are looked at.</summary>
    public static readonly TimeSpan WorldPassInterval = TimeSpan.FromSeconds(1);

    private TimeSpan _lastWorld;
    private TimeSpan _lastFood;

    /// <summary>Starts with both passes just done at <paramref name="start"/>, so the first of each comes one interval later.</summary>
    public FoodPassSchedule(TimeSpan start)
    {
        (_lastWorld, _lastFood) = (start, start);
    }

    /// <summary>How long to wait at <paramref name="now"/> before the next pass is due; zero when one is due already.</summary>
    public TimeSpan Wait(TimeSpan now, TimeSpan refillInterval)
    {
        var next = Min(_lastWorld + WorldPassInterval, _lastFood + Positive(refillInterval));
        return next > now ? next - now : TimeSpan.Zero;
    }

    /// <summary>Which passes are due at <paramref name="now"/>; each one due is counted as done at <paramref name="now"/>.</summary>
    public (bool World, bool Food) Due(TimeSpan now, TimeSpan refillInterval)
    {
        var world = now >= _lastWorld + WorldPassInterval;
        var food = now >= _lastFood + Positive(refillInterval);
        if (world) _lastWorld = now;
        if (food) _lastFood = now;
        return (world, food);
    }

    private static TimeSpan Positive(TimeSpan interval) => interval > TimeSpan.Zero ? interval : TimeSpan.FromMilliseconds(1);

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;
}
