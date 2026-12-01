namespace Domain.Game.Rules;

/// <summary>
/// The random numbers of one bot: a small generator (SplitMix64) that a bot gets at birth from its seed and keeps for its life. The same
/// seed gives the same numbers, so a bot's personality and every choice it makes from what it sees can be replayed, and two bots with
/// different seeds do not do the same thing in the same spot. A struct on purpose: it is kept in the bot's mind and passed by reference,
/// so drawing a number allocates nothing.
/// </summary>
public struct BotDice
{
    private ulong _state;

    public BotDice(ulong seed) => _state = seed;

    /// <summary>A seed from a number in [0, 1), the way the random numbers of the game server come.</summary>
    public static ulong SeedFrom(double roll) => (ulong)(Math.Clamp(roll, 0, 1) * (1UL << 53)) * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL;

    /// <summary>A number in [0, 1).</summary>
    public double Next()
    {
        var z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>A number between the two.</summary>
    public double Between(double from, double to) => from + (to - from) * Next();

    /// <summary>True with this chance, from 0 (never) to 1 (always).</summary>
    public bool Chance(double chance) => chance > 0 && Next() < chance;

    /// <summary>
    /// A number around 0 that is seldom far from it: the sum of three draws, centred and scaled so that about two in three fall within
    /// one either way, and none beyond three. Close enough to a bell curve for the errors of a hand, and it never runs away.
    /// </summary>
    public double Bell() => (Next() + Next() + Next() - 1.5) * 2;
}
