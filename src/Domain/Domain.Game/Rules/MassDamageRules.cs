using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>Where a hit lands on a snake.</summary>
public enum HitPart
{
    Body,
    Head
}

/// <summary>
/// A snake's mass is its life. A hit takes a share of the target's mass, about three times as much on the head as on the body, scaled by
/// the size of the shooter against the target's (<see cref="SnakeSizeRules.SizeOf"/>); a hit that takes the last of it, or finds none, kills.
/// Healing gives mass. Pure; the numbers are in <see cref="MassDamageOptions"/>.
/// </summary>
public sealed class MassDamageRules
{
    private readonly LiveSettings<MassDamageOptions> _settings;

    /// <summary>Reads the options in force in <paramref name="settings"/> on every call, so a change applies from the next tick.</summary>
    public MassDamageRules(LiveSettings<MassDamageOptions> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    /// <summary>Keeps these options for good; throws when they do not hold up.</summary>
    public MassDamageRules(MassDamageOptions options) : this(new LiveSettings<MassDamageOptions>(options))
    {
    }

    /// <summary>The options in force now.</summary>
    private MassDamageOptions Options => _settings.Current;

    /// <summary>The share of its mass a hit takes: base * (Ls / Lt)^exponent, never more than the part's most.</summary>
    public double Share(HitPart part, int shooterSize, int targetSize) => Share(Options, part, shooterSize, targetSize);

    private static double Share(MassDamageOptions options, HitPart part, int shooterSize, int targetSize)
    {
        EnsureValidSize(shooterSize, nameof(shooterSize));
        EnsureValidSize(targetSize, nameof(targetSize));
        var (share, _, most) = NumbersOf(options, part);
        return Math.Min(most, share * Math.Pow((double)shooterSize / targetSize, options.SizeRatioExponent));
    }

    /// <summary>
    /// The mass a hit takes from a snake that has <paramref name="mass"/>: its share of the mass, never less than the part's minimum, times
    /// <paramref name="factor"/> (armor and the like), rounded, at least 1 while the hit takes anything, and never more than the mass it has.
    /// 0 for a snake with no mass.
    /// </summary>
    public long MassLost(HitPart part, int shooterSize, int targetSize, long mass, double factor = 1)
    {
        if (factor < 0) throw new ArgumentOutOfRangeException(nameof(factor), factor, "Must not be negative.");
        var options = Options;
        var share = Share(options, part, shooterSize, targetSize);
        if (mass <= 0) return 0;
        var (_, minimum, _) = NumbersOf(options, part);
        var taken = Math.Max(minimum, share * mass) * factor;
        if (taken <= 0) return 0;
        return Math.Min(mass, Math.Max(1, (long)Math.Round(taken, MidpointRounding.AwayFromZero)));
    }

    /// <summary>Whether the hit kills: the snake has no mass left, or the hit takes all it has.</summary>
    public bool Kills(HitPart part, int shooterSize, int targetSize, long mass, double factor = 1)
        => mass <= 0 || MassLost(part, shooterSize, targetSize, mass, factor) >= mass;

    /// <summary>The mass a second a regeneration of this many points gives: a flat little, far less than eating.</summary>
    public double RegenerationPerSecond(double points) => Math.Max(0, points) * Options.RegenerationMassPerPoint;

    /// <summary>
    /// The mass a heal of this many points gives a snake that has <paramref name="mass"/>: what a hit on its body by a snake of its own size
    /// would take, once for every <see cref="MassDamageOptions.HealPointsPerBodyHit"/> points, and never more than
    /// <see cref="MassDamageOptions.HealMost"/>.
    /// </summary>
    public long HealMass(double points, long mass)
    {
        if (points < 0) throw new ArgumentOutOfRangeException(nameof(points), points, "Must not be negative.");
        var options = Options;
        var bodyHit = Math.Max(options.BodyMinimum, options.BodyShare * Math.Max(mass, 0));
        var healed = (long)Math.Round(points / options.HealPointsPerBodyHit * bodyHit, MidpointRounding.AwayFromZero);
        return Math.Min(healed, options.HealMost);
    }

    /// <summary>The mass a mend gives a snake that has <paramref name="mass"/>: what a hit on its head by a snake of its own size would take.</summary>
    public long MendMass(long mass)
    {
        var options = Options;
        return (long)Math.Round(Math.Max(options.HeadMinimum, options.HeadShare * Math.Max(mass, 0)), MidpointRounding.AwayFromZero);
    }

    private static (double Share, long Minimum, double Most) NumbersOf(MassDamageOptions options, HitPart part) => part == HitPart.Head
        ? (options.HeadShare, options.HeadMinimum, options.HeadMaxShare)
        : (options.BodyShare, options.BodyMinimum, options.BodyMaxShare);

    private static void EnsureValidSize(int size, string name)
    {
        if (size < 1) throw new ArgumentOutOfRangeException(name, size, "Must be at least 1.");
    }
}
