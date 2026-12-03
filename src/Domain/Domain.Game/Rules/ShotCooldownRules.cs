using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>Shot cooldown counted in simulation ticks, so it follows the fixed timestep and not the wall clock.</summary>
public sealed class ShotCooldownRules
{
    private const double QuantizationSlack = 0.01;

    private readonly LiveSettings<SnakeRulesOptions> _settings;

    /// <summary>Reads the options in force in <paramref name="settings"/> on every call, so a change applies from the next tick.</summary>
    public ShotCooldownRules(LiveSettings<SnakeRulesOptions> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    /// <summary>Keeps these options for good; throws when they do not hold up.</summary>
    public ShotCooldownRules(SnakeRulesOptions options) : this(new LiveSettings<SnakeRulesOptions>(options))
    {
    }

    /// <summary>The options in force now.</summary>
    private SnakeRulesOptions Options => _settings.Current;

    /// <summary>
    /// Ticks to wait after a shot: the cooldown divided by the tick length, rounded up, at least 1.
    /// A tick length is a <see cref="TimeSpan"/>, so 1000/60 ms is stored slightly short; a hundredth of a tick of
    /// slack keeps 250 ms at 60 Hz at 15 ticks instead of 16.
    /// </summary>
    public int CooldownTicks(TimeSpan tickRate)
    {
        if (tickRate <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(tickRate), tickRate, "Must be greater than zero.");
        var ticks = (int)Math.Ceiling(Options.ShotCooldownMilliseconds / tickRate.TotalMilliseconds - QuantizationSlack);
        return Math.Max(1, ticks);
    }

    public int Tick(int remainingTicks) => Math.Max(0, remainingTicks - 1);

    public bool CanShoot(int remainingTicks) => remainingTicks <= 0;
}
