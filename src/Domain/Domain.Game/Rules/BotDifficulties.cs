using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

/// <summary>
/// What each <see cref="BotDifficulty"/> a host can pick makes of a bot (docs/BOTS.md). A bot's personality comes from six numbers in
/// [0, 1) (<see cref="BotSkill.From"/>): how far it sees, how bold it is, how slowly it reacts, how well it aims, how greedy it is and how
/// steady its hand is. A difficulty draws each of the first five that make a bot better or worse in a band of its own: a normal bot anywhere,
/// as the bots that fill a public room; an easy one sees little, seldom shoots, reacts slowly, aims badly and slips often; a hard one sees far,
/// shoots often, reacts fast, aims well and seldom slips. The bands do not overlap, so the best easy bot is worse than the worst hard one.
/// Greed is a taste, not a skill: it is drawn anywhere at every difficulty.
/// </summary>
public static class BotDifficulties
{
    /// <summary>A part of [0, 1) a number in [0, 1) is drawn into.</summary>
    private readonly record struct Band(double From, double To)
    {
        public double Of(double roll) => From + (To - From) * Math.Clamp(roll, 0, 1);
    }

    private sealed record Preset(Band Sight, Band Aggression, Band Reaction, Band Aim, Band Composure);

    private static readonly Band Anywhere = new(0, 1);

    /// <summary>
    /// The preset of a difficulty, its bands from <paramref name="brain"/>: the low band is [0, <see cref="BotBrainOptions.LowBandTop"/>), the high one
    /// [<see cref="BotBrainOptions.HighBandBottom"/>, 1); an easy bot's boldness is under <see cref="BotBrainOptions.EasyAggressionTop"/>, a hard one's from
    /// <see cref="BotBrainOptions.HardAggressionBottom"/>.
    /// </summary>
    private static Preset PresetOf(BotDifficulty difficulty, BotBrainOptions brain)
    {
        var low = new Band(0, brain.LowBandTop);
        var high = new Band(brain.HighBandBottom, 1);
        return difficulty switch
        {
            BotDifficulty.Easy => new Preset(low, new Band(0, brain.EasyAggressionTop), high, low, low),
            BotDifficulty.Hard => new Preset(high, new Band(brain.HardAggressionBottom, 1), low, high, high),
            _ => new Preset(Anywhere, Anywhere, Anywhere, Anywhere, Anywhere)
        };
    }

    /// <summary>The names of the difficulties as the wire writes them, from the easiest.</summary>
    public static IReadOnlyList<string> Names { get; } = ["easy", "normal", "hard"];

    /// <summary>
    /// The personality of a bot of this difficulty, from a number in [0, 1) for each trait: its sight, its aggression, its reaction, its aim,
    /// its greed and its composure. Left out, the last three are the middle of their band. The bands and the ranges of the traits are those of
    /// <paramref name="brain"/>, the defaults when left out.
    /// </summary>
    public static BotSkill SkillFor(
        BotDifficulty difficulty, double sight, double aggression, double reaction, double aim = 0.5, double greed = 0.5, double composure = 0.5,
        BotBrainOptions? brain = null)
    {
        brain ??= BotBrainOptions.Defaults;
        var preset = PresetOf(difficulty, brain);
        return BotSkill.From(
            preset.Sight.Of(sight), preset.Aggression.Of(aggression), preset.Reaction.Of(reaction),
            preset.Aim.Of(aim), Anywhere.Of(greed), preset.Composure.Of(composure), brain);
    }

    /// <summary>
    /// The personality a bot of this difficulty is born with, drawn from its own random numbers: always the same for the same seed, so a bot
    /// can be replayed and a test does not depend on luck.
    /// </summary>
    /// <param name="brain">The bands and the ranges of the traits; the defaults when left out.</param>
    public static BotSkill Draw(BotDifficulty difficulty, ref BotDice dice, BotBrainOptions? brain = null)
    {
        var (sight, aggression, reaction) = (dice.Next(), dice.Next(), dice.Next());
        var (aim, greed, composure) = (dice.Next(), dice.Next(), dice.Next());
        return SkillFor(difficulty, sight, aggression, reaction, aim, greed, composure, brain);
    }
}
