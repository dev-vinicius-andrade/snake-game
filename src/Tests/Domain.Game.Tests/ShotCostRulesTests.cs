using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class ShotCostRulesTests
{
    private readonly ShotCostRules _rules = new(new SnakeRulesOptions());

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(1, 1)]
    [InlineData(50, 1)]
    [InlineData(200, 1)]
    [InlineData(399, 1)]
    [InlineData(400, 2)]
    [InlineData(599, 2)]
    [InlineData(600, 3)]
    [InlineData(2000, 10)]
    [InlineData(2001, 10)]
    [InlineData(10_000, 50)]
    public void CostPerShot_IsOneMassOrAHalfPercentOfTheMassRoundedDown_WhicheverIsMore(long mass, long expected)
        => Assert.Equal(expected, _rules.CostPerShot(mass));

    [Theory]
    [InlineData(50, 1, 1)]
    [InlineData(50, 3, 3)]
    [InlineData(2, 3, 2)]
    [InlineData(1, 3, 1)]
    [InlineData(0, 3, 0)]
    [InlineData(-4, 3, 0)]
    [InlineData(50, 0, 0)]
    [InlineData(2000, 3, 3)]
    public void ShotsPaidBy_IsAsManyShotsAsTheMassPaysFor(long mass, int shots, int expected)
        => Assert.Equal(expected, _rules.ShotsPaidBy(mass, shots));

    [Fact]
    public void ShotsPaidBy_ADearShotAndLittleMass_PaysForFewer()
    {
        var rules = new ShotCostRules(new SnakeRulesOptions { ShotCostMass = 4, ShotCostShare = 0 });

        Assert.Equal(2, rules.ShotsPaidBy(9, 3));
        Assert.Equal(0, rules.ShotsPaidBy(3, 3));
    }

    [Theory]
    [InlineData(50, 1, 1)]
    [InlineData(50, 3, 3)]
    [InlineData(400, 1, 2)]
    [InlineData(400, 3, 6)]
    [InlineData(2000, 3, 30)]
    [InlineData(2000, 0, 0)]
    public void TotalFor_IsTheShotsTimesTheCostOfOneAtTheMassBeforeTheVolley(long mass, int shots, long expected)
        => Assert.Equal(expected, _rules.TotalFor(mass, shots));

    [Fact]
    public void ShotCostMassZeroWithAShare_MakesSmallSnakesShootForNothing_AndBigOnesPay()
    {
        var rules = new ShotCostRules(new SnakeRulesOptions { ShotCostMass = 0, ShotCostShare = 0.01 });

        Assert.Equal(0, rules.CostPerShot(99));
        Assert.Equal(1, rules.CostPerShot(100));
        Assert.Equal(3, rules.ShotsPaidBy(5, 3));
    }

    [Fact]
    public void TheCostMathsHoldsForAnyMass_NeverBelowTheLeastAndNeverMoreThanTheShare()
    {
        for (long mass = 0; mass <= 100_000; mass += 7)
        {
            var cost = _rules.CostPerShot(mass);
            Assert.True(cost >= 1);
            Assert.True(cost <= Math.Max(1, mass * 0.005 + 1e-6));
        }
    }

    [Fact]
    public void Negative_ShotCount_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _rules.ShotsPaidBy(10, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => _rules.TotalFor(10, -1));
    }

    [Fact]
    public void Options_AreCheckedWhenTheRulesAreMade()
    {
        Assert.Throws<ArgumentNullException>(() => new ShotCostRules(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ShotCostRules(new SnakeRulesOptions { ShotCostMass = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ShotCostRules(new SnakeRulesOptions { ShotCostMass = 1001 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ShotCostRules(new SnakeRulesOptions { ShotCostShare = -0.001 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ShotCostRules(new SnakeRulesOptions { ShotCostShare = 0.11 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ShotCostRules(new SnakeRulesOptions { ShotCostShare = double.NaN }));
    }

    [Fact]
    public void Options_ShootingCannotBeMadeFree_ButEitherNumberCanBeZeroAlone()
    {
        Assert.Throws<ArgumentException>(() => new ShotCostRules(new SnakeRulesOptions { ShotCostMass = 0, ShotCostShare = 0 }));
        new SnakeRulesOptions { ShotCostMass = 0, ShotCostShare = 0.1 }.EnsureValid();
        new SnakeRulesOptions { ShotCostMass = 1000, ShotCostShare = 0 }.EnsureValid();
    }

    [Fact]
    public void Options_Defaults_AreOneMassAndAHalfPercent()
    {
        var options = new SnakeRulesOptions();

        Assert.Equal(1, options.ShotCostMass);
        Assert.Equal(0.005, options.ShotCostShare);
        Assert.Equal(0.5, options.BoostTrailShare);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void Options_TheBoostTrailShareMustBeFromZeroToOne(double share)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new SnakeRulesOptions { BoostTrailShare = share }.EnsureValid());

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Options_TheBoostTrailShareMayBeZeroOrOne(double share)
        => new SnakeRulesOptions { BoostTrailShare = share }.EnsureValid();
}
