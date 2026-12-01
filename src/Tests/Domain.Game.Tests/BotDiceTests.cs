using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class BotDiceTests
{
    private static double[] Roll(ulong seed, int count)
    {
        var dice = new BotDice(seed);
        return Enumerable.Range(0, count).Select(_ => dice.Next()).ToArray();
    }

    [Fact]
    public void Next_TheSameSeed_GivesTheSameNumbers_AnotherSeedOthers()
    {
        Assert.Equal(Roll(42, 50), Roll(42, 50));
        Assert.NotEqual(Roll(42, 50), Roll(43, 50));
    }

    [Fact]
    public void Next_IsFrom0To1_AndEven()
    {
        var numbers = Roll(7, 10000);

        Assert.All(numbers, number => Assert.InRange(number, 0, 0.9999999999));
        Assert.InRange(numbers.Average(), 0.48, 0.52);
        Assert.InRange(numbers.Count(number => number < 0.1), 900, 1100);
    }

    [Fact]
    public void Bell_IsAroundZero_MostlyWithinOne_NeverBeyondThree()
    {
        var dice = new BotDice(3);
        var numbers = Enumerable.Range(0, 10000).Select(_ => dice.Bell()).ToArray();

        Assert.All(numbers, number => Assert.InRange(number, -3, 3));
        Assert.InRange(numbers.Average(), -0.05, 0.05);
        Assert.InRange(numbers.Count(number => Math.Abs(number) <= 1), 6200, 7400);
    }

    [Fact]
    public void Chance_OfNone_IsNever_OfAll_IsAlways()
    {
        var dice = new BotDice(5);

        Assert.DoesNotContain(Enumerable.Range(0, 1000), _ => dice.Chance(0));
        Assert.All(Enumerable.Range(0, 1000), _ => Assert.True(dice.Chance(1)));
    }

    [Fact]
    public void SeedFrom_DifferentRolls_GiveDifferentSeeds_TheSameRollTheSame()
    {
        Assert.Equal(BotDice.SeedFrom(0.25), BotDice.SeedFrom(0.25));
        Assert.Equal(100, Enumerable.Range(0, 100).Select(index => BotDice.SeedFrom(index / 100.0)).Distinct().Count());
    }
}
