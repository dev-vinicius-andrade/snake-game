using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class BoostTrailRulesTests
{
    private static BoostRules WithShare(double share) => new(new SnakeRulesOptions { BoostTrailShare = share });

    [Fact]
    public void Trail_NothingSpent_DropsNothingAndKeepsWhatIsOwed()
    {
        var trail = WithShare(0.5).Trail(0.5, 0);

        Assert.Equal(0, trail.Drop);
        Assert.Equal(0.5, trail.Owed);
    }

    [Fact]
    public void Trail_HalfOfOneMass_IsOwedUntilItMakesAWholeOne()
    {
        var rules = WithShare(0.5);

        var first = rules.Trail(0, 1);
        var second = rules.Trail(first.Owed, 1);

        Assert.Equal(new BoostTrail(0, 0.5), first);
        Assert.Equal(new BoostTrail(1, 0), second);
    }

    [Fact]
    public void Trail_ShareZero_LeavesNothingEver()
    {
        var rules = WithShare(0);
        var owed = 0.0;
        for (var spent = 0; spent < 50; spent++)
        {
            var trail = rules.Trail(owed, 1);
            Assert.Equal(0, trail.Drop);
            owed = trail.Owed;
        }
        Assert.Equal(0, owed);
    }

    [Fact]
    public void Trail_ShareOne_LeavesAllOfWhatWasSpentAtOnce()
        => Assert.Equal(new BoostTrail(1, 0), WithShare(1).Trail(0, 1));

    [Fact]
    public void Trail_ASpentMassOfSeveral_DropsTheWholePartAndOwesTheRest()
        => Assert.Equal(new BoostTrail(2, 0.5), WithShare(0.5).Trail(0, 5));

    [Fact]
    public void Trail_AShareThatIsNotBinary_DoesNotLoseMassToRounding()
    {
        var rules = WithShare(0.1);
        long dropped = 0;
        var owed = 0.0;
        for (var spent = 0; spent < 100; spent++)
        {
            var trail = rules.Trail(owed, 1);
            dropped += trail.Drop;
            owed = trail.Owed;
        }

        Assert.Equal(10, dropped);
        Assert.True(owed < 1e-6);
    }

    [Fact]
    public void Trail_NeverLeavesMoreThanWasSpent()
    {
        foreach (var share in new[] { 0.0, 0.25, 0.5, 0.9, 1.0 })
        {
            var rules = WithShare(share);
            long dropped = 0;
            var owed = 0.0;
            for (var spent = 1; spent <= 200; spent++)
            {
                var trail = rules.Trail(owed, 1);
                dropped += trail.Drop;
                owed = trail.Owed;
                Assert.True(dropped <= spent * share + 1e-6);
            }
        }
    }

    [Fact]
    public void Trail_NegativeInput_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WithShare(0.5).Trail(-0.1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => WithShare(0.5).Trail(0, -1));
    }
}
