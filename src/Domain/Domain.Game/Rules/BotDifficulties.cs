using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

/// <summary>
/// What each <see cref="BotDifficulty"/> a host can pick makes of a bot (docs/BOTS.md). A bot's skill comes from three numbers in [0, 1)
/// (<see cref="BotSkill.From"/>): how far it sees, how aggressive it is, how slowly it reacts. A difficulty draws each of them in a band of
/// its own: a normal bot anywhere, as the bots that fill a public room; an easy one sees little, seldom shoots and reacts slowly; a hard one
/// sees far, shoots often and reacts fast. The bands do not overlap, so the best easy bot is worse than the worst hard one.
/// </summary>
public static class BotDifficulties
{
    /// <summary>A part of [0, 1) a number in [0, 1) is drawn into.</summary>
    private readonly record struct Band(double From, double To)
    {
        public double Of(double roll) => From + (To - From) * Math.Clamp(roll, 0, 1);
    }

    private sealed record Preset(Band Sight, Band Aggression, Band Reaction);

    private static readonly Band Anywhere = new(0, 1);

    private static readonly Preset Easy = new(new Band(0, 0.35), new Band(0, 0.3), new Band(0.65, 1));
    private static readonly Preset Normal = new(Anywhere, Anywhere, Anywhere);
    private static readonly Preset Hard = new(new Band(0.65, 1), new Band(0.6, 1), new Band(0, 0.35));

    /// <summary>The names of the difficulties as the wire writes them, from the easiest.</summary>
    public static IReadOnlyList<string> Names { get; } = ["easy", "normal", "hard"];

    /// <summary>The skill of a bot of this difficulty, from three numbers in [0, 1): one for its sight, its aggression and its reaction.</summary>
    public static BotSkill SkillFor(BotDifficulty difficulty, double sight, double aggression, double reaction)
    {
        var preset = difficulty switch
        {
            BotDifficulty.Easy => Easy,
            BotDifficulty.Hard => Hard,
            _ => Normal
        };
        return BotSkill.From(preset.Sight.Of(sight), preset.Aggression.Of(aggression), preset.Reaction.Of(reaction));
    }
}
