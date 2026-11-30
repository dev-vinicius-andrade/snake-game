using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class RoomSizeRulesTests
{
    private const int FullWidth = 5760;
    private const int FullHeight = 3240;
    private const int FullCapacity = 30;

    [Theory]
    [InlineData(2, 2280, 1320)]
    [InlineData(4, 2280, 1320)]
    [InlineData(8, 3000, 1680)]
    [InlineData(16, 4200, 2400)]
    [InlineData(30, 5760, 3240)]
    public void For_TheMapOfARoomFollowsHowManyPeopleItIsFor(int capacity, int width, int height)
        => Assert.Equal(new RoomSize(width, height), RoomSizeRules.For(capacity, FullWidth, FullHeight, FullCapacity));

    [Fact]
    public void For_ARoomForMorePeople_IsNeverSmaller()
    {
        var sizes = Enumerable.Range(2, FullCapacity - 1).Select(capacity => RoomSizeRules.For(capacity, FullWidth, FullHeight, FullCapacity)).ToArray();

        Assert.All(sizes.Zip(sizes.Skip(1)), pair =>
        {
            Assert.True(pair.Second.Width >= pair.First.Width);
            Assert.True(pair.Second.Height >= pair.First.Height);
        });
    }

    [Theory]
    [InlineData(5)]
    [InlineData(12)]
    [InlineData(20)]
    public void For_TheAreaIsAboutInProportionToTheCapacity(int capacity)
    {
        var size = RoomSizeRules.For(capacity, FullWidth, FullHeight, FullCapacity);

        var share = (double)size.Width * size.Height / (FullWidth * FullHeight);
        Assert.InRange(share, capacity / (double)FullCapacity * 0.85, capacity / (double)FullCapacity * 1.15);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(9)]
    [InlineData(23)]
    public void For_KeepsTheShapeOfTheFullMap(int capacity)
    {
        var size = RoomSizeRules.For(capacity, FullWidth, FullHeight, FullCapacity);

        Assert.InRange((double)size.Width / size.Height, 16 / 9.0 * 0.95, 16 / 9.0 * 1.05);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(17)]
    [InlineData(29)]
    public void For_EverySideIsAWholeNumberOfUnits_SoTheFloorGridWrapsSeamlessly(int capacity)
    {
        var size = RoomSizeRules.For(capacity, FullWidth, FullHeight, FullCapacity);

        Assert.Equal(0, size.Width % RoomSizeRules.Unit);
        Assert.Equal(0, size.Height % RoomSizeRules.Unit);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void For_ARoomForAFew_IsNeverSmallerThanAboutTheLeastShareOfTheFullMap(int capacity)
    {
        var size = RoomSizeRules.For(capacity, FullWidth, FullHeight, FullCapacity);

        Assert.InRange(size.Width, FullWidth * RoomSizeRules.MinShare - RoomSizeRules.Unit / 2.0, FullWidth);
        Assert.InRange(size.Height, FullHeight * RoomSizeRules.MinShare - RoomSizeRules.Unit / 2.0, FullHeight);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(30)]
    [InlineData(64)]
    public void For_NoCapacityOrTheFullOne_IsTheFullMapAsConfigured(int capacity)
        => Assert.Equal(new RoomSize(FullWidth, FullHeight), RoomSizeRules.For(capacity, FullWidth, FullHeight, FullCapacity));

    [Fact]
    public void For_AServerWithoutACapacity_GivesTheFullMap()
        => Assert.Equal(new RoomSize(1920, 1080), RoomSizeRules.For(2, 1920, 1080, fullCapacity: 0));

    [Fact]
    public void For_AFullMapThatIsNotAWholeNumberOfUnits_IsKeptAsItIsForTheFullCapacity()
        => Assert.Equal(new RoomSize(1000, 700), RoomSizeRules.For(10, 1000, 700, 10));

    [Theory]
    [InlineData(5760, 3240, 450)]
    [InlineData(2280, 1320, 73)]
    [InlineData(3000, 1680, 122)]
    [InlineData(4200, 2400, 243)]
    public void FoodsFor_TheFoodsOfARoomAreInProportionToItsArea(int width, int height, int expected)
        => Assert.Equal(expected, RoomSizeRules.FoodsFor(450, width, height, FullWidth, FullHeight));

    [Fact]
    public void FoodsFor_ATinyRoom_StillHasAFood()
        => Assert.Equal(1, RoomSizeRules.FoodsFor(450, 10, 10, FullWidth, FullHeight));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(450, 0)]
    public void FoodsFor_ARoomOrAFullMapWithoutASize_HasWhatIsConfigured(int width, int fullWidth)
        => Assert.Equal(450, RoomSizeRules.FoodsFor(450, width, 3240, fullWidth, FullHeight));

    [Fact]
    public void FoodsFor_NoFoodsConfigured_IsNone()
        => Assert.Equal(0, RoomSizeRules.FoodsFor(0, 2280, 1320, FullWidth, FullHeight));

    [Theory]
    [InlineData(5760, 192)]
    [InlineData(4200, 140)]
    [InlineData(3000, 100)]
    [InlineData(2280, 76)]
    public void SnakeLengthLimit_IsHalfTheWidthOfTheRoom_InSegments(int width, int expected)
        => Assert.Equal(expected, RoomSizeRules.SnakeLengthLimit(width, 15));

    [Theory]
    [InlineData(0, 15)]
    [InlineData(5760, 0)]
    public void SnakeLengthLimit_WithoutASize_IsNoLimit(int width, double spacing)
        => Assert.Equal(int.MaxValue, RoomSizeRules.SnakeLengthLimit(width, spacing));

    [Theory]
    [InlineData(5760, 3240, 1296)]
    [InlineData(2280, 1320, 528)]
    [InlineData(1320, 2280, 528)]
    public void ShotRangeLimit_IsAShareOfTheSmallerSide(int width, int height, double expected)
        => Assert.Equal(expected, RoomSizeRules.ShotRangeLimit(width, height), 9);

    [Fact]
    public void ShotRangeLimit_WithoutASize_IsNoLimit()
        => Assert.Equal(double.PositiveInfinity, RoomSizeRules.ShotRangeLimit(0, 3240));

    [Theory]
    [InlineData(2280, 1320, 90, true)]
    [InlineData(2280, 1320, 660, true)]
    [InlineData(2280, 1320, 661, false)]
    [InlineData(5760, 3240, 1000, true)]
    [InlineData(5760, 3240, 1621, false)]
    public void Holds_AnAreaFitsARoomWhenItIsNoWiderThanItsSmallerSide(int width, int height, double radius, bool expected)
        => Assert.Equal(expected, RoomSizeRules.Holds(width, height, radius));

    [Fact]
    public void Holds_ARoomWithoutASize_HoldsAnything()
        => Assert.True(RoomSizeRules.Holds(0, 0, 5000));
}
