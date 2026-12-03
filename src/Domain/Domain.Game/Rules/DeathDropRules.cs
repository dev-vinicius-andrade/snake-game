using Domain.Game.Settings;

namespace Domain.Game.Rules;

public readonly record struct PelletDrop(Point Position, long Value);

/// <summary>Turns the mass of a dead snake into a bounded number of pellets along its body.</summary>
public sealed class DeathDropRules
{
    private readonly LiveSettings<SnakeRulesOptions> _settings;

    /// <summary>Reads the options in force in <paramref name="settings"/> on every call, so a change applies from the next tick.</summary>
    public DeathDropRules(LiveSettings<SnakeRulesOptions> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    /// <summary>Keeps these options for good; throws when they do not hold up.</summary>
    public DeathDropRules(SnakeRulesOptions options) : this(new LiveSettings<SnakeRulesOptions>(options))
    {
    }

    /// <summary>The options in force now.</summary>
    private SnakeRulesOptions Options => _settings.Current;

    /// <summary>
    /// Pellet count is <see cref="SnakeRulesOptions.DeathPelletsFormula"/>, by default min(mass, max pellets), and never more than the mass;
    /// values are split evenly, the remainder goes one by one to the first pellets, so the total value always equals the mass. Positions are
    /// evenly spread over the body.
    /// </summary>
    public IReadOnlyList<PelletDrop> Plan(long mass, IReadOnlyList<Point> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (mass <= 0 || body.Count == 0) return Array.Empty<PelletDrop>();

        var count = (int)Math.Min(mass, SnakeRulesFormulas.DeathPellets.Evaluate(Options, new DeathPelletsInputs(mass)));
        return Enumerable.Range(0, count)
            .Select(index => new PelletDrop(body[index * body.Count / count], ValueOf(index, mass, count)))
            .ToArray();
    }

    private static long ValueOf(int index, long mass, int count)
        => mass / count + (index < mass % count ? 1 : 0);
}
