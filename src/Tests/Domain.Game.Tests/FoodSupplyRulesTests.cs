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
}
