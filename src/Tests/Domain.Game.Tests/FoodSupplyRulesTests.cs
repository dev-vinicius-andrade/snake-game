using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class FoodSupplyRulesTests
{
    [Theory]
    [InlineData(50, 0, 1)]
    [InlineData(50, 49, 1)]
    [InlineData(450, 0, 9)]
    [InlineData(450, 300, 9)]
    [InlineData(120, 0, 3)]
    [InlineData(10, 0, 1)]
    public void FoodsToAdd_IsOneAPassForEveryFiftyTheRoomHolds(int maxFoods, int inRoom, int expected)
    {
        Assert.Equal(expected, FoodSupplyRules.FoodsToAdd(maxFoods, inRoom));
    }

    [Fact]
    public void FoodsToAdd_NeverGoesPastWhatTheRoomHolds()
    {
        Assert.Equal(4, FoodSupplyRules.FoodsToAdd(450, 446));
    }

    [Theory]
    [InlineData(450, 450)]
    [InlineData(450, 470)]
    [InlineData(0, 0)]
    public void FoodsToAdd_AFullRoom_GetsNone(int maxFoods, int inRoom)
    {
        Assert.Equal(0, FoodSupplyRules.FoodsToAdd(maxFoods, inRoom));
    }

    [Fact]
    public void Options_DefaultsAreTheNumbersTheGameAlwaysHad()
    {
        var options = new FoodOptions();

        Assert.Equal(1, options.FoodValue);
        Assert.Equal(1000, options.RefillIntervalMilliseconds);
        Assert.Equal(50, options.FoodsHeldPerFoodAPass);
        Assert.Equal("max(1, ceil(maxFoods / foodsHeldPerFoodAPass))", options.RefillFormula);
    }

    [Fact]
    public void FoodsToAdd_TheDefaultFormula_IsWhatTheOldCodeGave_OverAGrid()
    {
        int[] maxima = [.. Enumerable.Range(0, 1201), 2000, 4999, 5000, 5001, 12345, 99_999, 100_000, 999_999, 1_000_000];
        foreach (var maxFoods in maxima)
            foreach (var inRoom in new[] { 0, 1, maxFoods / 2, maxFoods - 7, maxFoods - 1, maxFoods, maxFoods + 3 }.Where(count => count >= 0))
            {
                Assert.Equal(OldFoodsToAdd(maxFoods, inRoom), FoodSupplyRules.FoodsToAdd(maxFoods, inRoom));
                Assert.Equal(OldFoodsToAdd(maxFoods, inRoom), FoodSupplyRules.FoodsToAdd(maxFoods, inRoom, new FoodOptions()));
            }
    }

    [Fact]
    public void FoodsToAdd_FollowsTheFoodsHeldPerFoodAPass()
    {
        Assert.Equal(45, FoodSupplyRules.FoodsToAdd(450, 0, new FoodOptions { FoodsHeldPerFoodAPass = 10 }));
    }

    [Fact]
    public void FoodsToAdd_FollowsAChangedFormula_ButNeverPastWhatTheRoomIsMissing()
    {
        var options = new FoodOptions { RefillFormula = "max(1, (maxFoods - inRoom) / 2)" };

        Assert.Equal(200, FoodSupplyRules.FoodsToAdd(450, 50, options));
        Assert.Equal(1, FoodSupplyRules.FoodsToAdd(450, 449, options));
        Assert.Equal(0, FoodSupplyRules.FoodsToAdd(450, 450, options));
    }

    [Theory]
    [InlineData(0, 1000, 50)]
    [InlineData(1, 0, 50)]
    [InlineData(1, 1000, 0)]
    public void Options_ThatDoNotHoldUp_AreRefused(long value, int interval, int held)
        => Assert.ThrowsAny<ArgumentException>(() => new FoodOptions { FoodValue = value, RefillIntervalMilliseconds = interval, FoodsHeldPerFoodAPass = held }.EnsureValid());

    [Fact]
    public void Options_AFormulaThatDoesNotParse_IsRefused()
        => Assert.ThrowsAny<ArgumentException>(() => new FoodOptions { RefillFormula = "maxFoods +" }.EnsureValid());

    /// <summary>The code of <see cref="FoodSupplyRules.FoodsToAdd"/> before it was a formula, as the reference.</summary>
    private static int OldFoodsToAdd(int maxFoods, int inRoom)
    {
        var missing = maxFoods - inRoom;
        if (missing <= 0) return 0;
        var aPass = Math.Max(1, (int)Math.Ceiling(maxFoods / (double)50));
        return Math.Min(missing, aPass);
    }
}
