using Domain.Game.Settings;

namespace Domain.Game.Rules;

public readonly record struct BoostResult(bool Active, int BoostTicks, long MassSpent, double SpeedMultiplier);

/// <summary>The mass of food to leave behind a boosting snake now (whole mass, 0 for none), and the fraction still owed for later.</summary>
public readonly record struct BoostTrail(long Drop, double Owed);

/// <summary>
/// Boost speeds a snake up and burns one mass every <see cref="SnakeRulesOptions.BoostTicksPerMassFormula"/> ticks (by default
/// <see cref="SnakeRulesOptions.BoostTicksPerMass"/> times how much longer perks make a mass last), and leaves
/// <see cref="SnakeRulesOptions.BoostTrailShare"/> of what it burns behind its tail as food.
/// </summary>
public sealed class BoostRules
{
    private readonly LiveSettings<SnakeRulesOptions> _settings;

    /// <summary>Reads the options in force in <paramref name="settings"/> on every call, so a change applies from the next tick.</summary>
    public BoostRules(LiveSettings<SnakeRulesOptions> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    /// <summary>Keeps these options for good; throws when they do not hold up.</summary>
    public BoostRules(SnakeRulesOptions options) : this(new LiveSettings<SnakeRulesOptions>(options))
    {
    }

    /// <summary>The options in force now.</summary>
    private SnakeRulesOptions Options => _settings.Current;

    /// <summary>Added before rounding down, so a fraction that adds up to a whole one on paper does in the double's arithmetic.</summary>
    private const double Slack = 1e-9;

    /// <summary>
    /// What a boost that has just spent <paramref name="massSpent"/> leaves on the floor: the share of it the options say adds to what was
    /// <paramref name="owed"/>, and a pellet of whole mass whenever at least 1 is owed. The rest is owed for the next time.
    /// </summary>
    public BoostTrail Trail(double owed, long massSpent)
    {
        if (owed < 0) throw new ArgumentOutOfRangeException(nameof(owed), owed, "Must not be negative.");
        if (massSpent < 0) throw new ArgumentOutOfRangeException(nameof(massSpent), massSpent, "Must not be negative.");
        var total = owed + massSpent * Options.BoostTrailShare;
        var whole = Math.Floor(total + Slack);
        return new BoostTrail((long)whole, Math.Max(0, total - whole));
    }

    /// <param name="requested">Player holds the boost control.</param>
    /// <param name="boostTicks">Ticks boosted since the last mass was spent.</param>
    /// <param name="mass">Current mass; at least 1 is needed to boost.</param>
    /// <param name="speedBonus">Added to the boost speed factor, from perks.</param>
    /// <param name="boostLengthFactor">How many times longer one mass lasts, from perks.</param>
    /// <param name="free">Boosting costs nothing and needs no mass (a sugar rush).</param>
    public BoostResult Step(bool requested, int boostTicks, long mass, double speedBonus = 0, double boostLengthFactor = 1.0, bool free = false)
    {
        if (boostTicks < 0) throw new ArgumentOutOfRangeException(nameof(boostTicks), boostTicks, "Must not be negative.");
        if (!requested || (!free && mass < 1)) return new BoostResult(false, 0, 0, 1.0);

        var options = Options;
        var ticks = boostTicks + 1;
        var ticksPerMass = (int)SnakeRulesFormulas.BoostTicksPerMass.Evaluate(options, new BoostTicksInputs(Math.Max(0, mass), boostLengthFactor));
        var speed = options.BoostSpeedMultiplier + Math.Max(0, speedBonus);
        if (free) return new BoostResult(true, 0, 0, speed);
        return ticks >= ticksPerMass
            ? new BoostResult(true, 0, 1, speed)
            : new BoostResult(true, ticks, 0, speed);
    }
}
