using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// What a shot costs the snake that fires it, in mass. Each shot of a volley costs <see cref="SnakeRulesOptions.ShotCostMass"/> (1), or
/// <see cref="SnakeRulesOptions.ShotCostShare"/> (0.5%) of the mass the snake has before the volley, rounded down, whichever is more: a
/// shot costs 1 up to mass 399, 2 at 400, 10 at 2000. A volley of n shots costs n times that, and a snake fires only the shots it can
/// pay for. See docs/GAME_DESIGN.md.
/// </summary>
public sealed class ShotCostRules
{
    /// <summary>Added before rounding down, so a share that is a whole number of mass on paper is one in the double's arithmetic.</summary>
    private const double Slack = 1e-9;

    private readonly LiveSettings<SnakeRulesOptions> _settings;

    /// <summary>Reads the options in force in <paramref name="settings"/> on every call, so a change applies from the next tick.</summary>
    public ShotCostRules(LiveSettings<SnakeRulesOptions> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    /// <summary>Keeps these options for good; throws when they do not hold up.</summary>
    public ShotCostRules(SnakeRulesOptions options) : this(new LiveSettings<SnakeRulesOptions>(options))
    {
    }

    /// <summary>The options in force now.</summary>
    private SnakeRulesOptions Options => _settings.Current;

    /// <summary>What one shot costs a snake with this mass, worked out before the volley fires. A snake with no mass is asked the least.</summary>
    public long CostPerShot(long mass)
    {
        var options = Options;
        var share = (long)Math.Floor(Math.Max(0, mass) * options.ShotCostShare + Slack);
        return Math.Max(options.ShotCostMass, share);
    }

    /// <summary>How many of <paramref name="shots"/> a snake with this mass can pay for, from none to all of them.</summary>
    public int ShotsPaidBy(long mass, int shots)
    {
        if (shots < 0) throw new ArgumentOutOfRangeException(nameof(shots), shots, "Must not be negative.");
        if (mass <= 0 || shots == 0) return 0;
        var cost = CostPerShot(mass);
        return cost <= 0 ? shots : (int)Math.Min(shots, mass / cost);
    }

    /// <summary>What <paramref name="shots"/> shots cost a snake with this mass, all at the price its mass sets before the volley.</summary>
    public long TotalFor(long mass, int shots)
    {
        if (shots < 0) throw new ArgumentOutOfRangeException(nameof(shots), shots, "Must not be negative.");
        return shots * CostPerShot(mass);
    }
}
