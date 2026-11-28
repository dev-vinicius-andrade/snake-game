namespace Domain.Game.Rules;

/// <summary>Maps mass (eaten fruit value) to body length and width.</summary>
public sealed class SnakeSizeRules
{
    private readonly SnakeRulesOptions _options;

    public SnakeSizeRules(SnakeRulesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.EnsureValid();
        _options = options;
    }

    /// <summary>initialLength + floor(max(mass, 0) / massPerSegment).</summary>
    public int TargetLength(int initialLength, long mass)
    {
        EnsureAtLeastOne(initialLength, nameof(initialLength));
        return initialLength + (int)Math.Floor(Math.Max(mass, 0) / _options.MassPerSegment);
    }

    /// <summary>
    /// How many times wider than a new snake a snake of this mass is: 1 + sqrt(mass / widthDoublesAtMass), up to the limit. The root makes
    /// the first fruits show and a huge snake stop short of filling the screen.
    /// </summary>
    public double WidthScale(long mass)
        => Math.Min(_options.MaxWidthScale, 1 + Math.Sqrt(Math.Max(mass, 0) / _options.WidthDoublesAtMass));

    private static void EnsureAtLeastOne(int value, string name)
    {
        if (value < 1) throw new ArgumentOutOfRangeException(name, value, "Must be at least 1.");
    }
}
