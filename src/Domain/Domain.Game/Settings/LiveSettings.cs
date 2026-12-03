namespace Domain.Game.Settings;

/// <summary>
/// The options of one settings group as they are now, shared by the rules that read them. A change swaps the whole record at once, so
/// a rule that reads <see cref="Current"/> once per call sees one consistent set, and the next tick sees the new one. Reading costs
/// nothing but a volatile read.
/// </summary>
public sealed class LiveSettings<T> where T : class, ISettingsGroup
{
    private volatile T _current;

    /// <summary>Starts with <paramref name="initial"/>; throws when it does not hold up.</summary>
    public LiveSettings(T initial)
    {
        _current = Validated(initial);
    }

    /// <summary>The options in force.</summary>
    public T Current => _current;

    /// <summary>Switches to other options while the game runs. Options that do not hold up are refused and the old ones stay.</summary>
    public void Reconfigure(T options) => _current = Validated(options);

    /// <summary>A holder that keeps these options, for code (and tests) that never changes them.</summary>
    public static implicit operator LiveSettings<T>(T options) => new(options);

    private static T Validated(T options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.EnsureValid();
        return options;
    }
}
