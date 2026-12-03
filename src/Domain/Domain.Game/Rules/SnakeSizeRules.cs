using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// Maps mass (eaten fruit value) to body length and width. The longest a snake gets is <see cref="SnakeRulesOptions.MaxLength"/>, and less
/// in a smaller room: the room's own limit is passed in as <c>longest</c> (<see cref="RoomSizeRules.SnakeLengthLimit"/>); left out, there
/// is none but the options'.
/// </summary>
public sealed class SnakeSizeRules
{
    private readonly LiveSettings<SnakeRulesOptions> _settings;

    /// <summary>Reads the options in force in <paramref name="settings"/> on every call, so a change applies from the next tick.</summary>
    public SnakeSizeRules(LiveSettings<SnakeRulesOptions> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    /// <summary>Keeps these options for good; throws when they do not hold up.</summary>
    public SnakeSizeRules(SnakeRulesOptions options) : this(new LiveSettings<SnakeRulesOptions>(options))
    {
    }

    /// <summary>The options in force now.</summary>
    private SnakeRulesOptions Options => _settings.Current;

    /// <summary>The segments a snake of this mass has: its <see cref="Size"/>, but never more than the longest a snake gets.</summary>
    public int TargetLength(int initialLength, long mass, int longest = int.MaxValue)
        => Math.Min(Size(initialLength, mass), FullLength(initialLength, longest));

    /// <summary>
    /// How big a snake of this mass is, in segments it would have if nothing limited its length: <see cref="SnakeRulesOptions.LengthFormula"/>, by
    /// default initialLength + floor(max(mass, 0) / massPerSegment). It is what the damage rules compare: a snake at its full length goes on
    /// getting tougher as it eats.
    /// </summary>
    public int Size(int initialLength, long mass)
    {
        EnsureAtLeastOne(initialLength, nameof(initialLength));
        return (int)SnakeRulesFormulas.Length.Evaluate(Options, new LengthInputs(initialLength, Math.Max(mass, 0)));
    }

    /// <summary>
    /// The longest a snake gets: <see cref="SnakeRulesOptions.MaxLength"/>, or the limit of its room when that is shorter, but never
    /// shorter than a new snake.
    /// </summary>
    public int FullLength(int initialLength, int longest = int.MaxValue) => Math.Max(initialLength, Math.Min(Options.MaxLength, longest));

    /// <summary>
    /// How big a snake with this many segments and this mass counts for: its segments while it can still get longer, and from its full
    /// length on what its mass makes of it.
    /// </summary>
    public int SizeOf(int initialLength, int length, long mass, int longest = int.MaxValue)
        => length >= FullLength(initialLength, longest) ? Math.Max(length, Size(initialLength, mass)) : Math.Max(length, 1);

    /// <summary>
    /// The mass one body segment holds, which is what the snake loses with it: massPerSegment, and more in a snake at its full length,
    /// whose mass is spread over the segments it has.
    /// </summary>
    public double SegmentMass(int initialLength, int length, long mass, int longest = int.MaxValue)
        => length >= FullLength(initialLength, longest) && length > initialLength
            ? Math.Max(Options.MassPerSegment, (double)Math.Max(mass, 0) / (length - initialLength))
            : Options.MassPerSegment;

    /// <summary>
    /// How many times wider than a new snake a snake of this mass is: <see cref="SnakeRulesOptions.WidthFormula"/>, by default
    /// 1 + sqrt(mass / widthDoublesAtMass), up to the limit. The root makes the first fruits show and a huge snake stop short of filling the screen.
    /// </summary>
    public double WidthScale(long mass) => SnakeRulesFormulas.Width.Evaluate(Options, new WidthInputs(Math.Max(mass, 0)));

    private static void EnsureAtLeastOne(int value, string name)
    {
        if (value < 1) throw new ArgumentOutOfRangeException(name, value, "Must be at least 1.");
    }
}
