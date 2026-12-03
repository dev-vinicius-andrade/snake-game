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

        Assert.Equal(0, size.Width % Defaults.Unit);
        Assert.Equal(0, size.Height % Defaults.Unit);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void For_ARoomForAFew_IsNeverSmallerThanAboutTheLeastShareOfTheFullMap(int capacity)
    {
        var size = RoomSizeRules.For(capacity, FullWidth, FullHeight, FullCapacity);

        Assert.InRange(size.Width, FullWidth * Defaults.MinShare - Defaults.Unit / 2.0, FullWidth);
        Assert.InRange(size.Height, FullHeight * Defaults.MinShare - Defaults.Unit / 2.0, FullHeight);
    }

    [Fact]
    public void Options_DefaultsAreTheNumbersTheRulesAlwaysHad()
    {
        Assert.Equal(0.4, Defaults.MinShare);
        Assert.Equal(120, Defaults.Unit);
        Assert.Equal(0.4, Defaults.ShotRangeShare);
        Assert.Equal(0.5, Defaults.SnakeLengthShare);
    }

    [Fact]
    public void For_WithTheDefaults_IsWhatTheOldCodeGave()
    {
        foreach (var (fullWidth, fullHeight) in new[] { (5760, 3240), (1920, 1080), (1000, 700), (4000, 4000) })
            foreach (var fullCapacity in new[] { 0, 1, 8, 30, 64 })
                for (var capacity = -1; capacity <= 70; capacity++)
                {
                    var expected = OldFor(capacity, fullWidth, fullHeight, fullCapacity);
                    Assert.Equal(expected, RoomSizeRules.For(capacity, fullWidth, fullHeight, fullCapacity));
                    Assert.Equal(expected, RoomSizeRules.For(capacity, fullWidth, fullHeight, fullCapacity, new RoomMapOptions()));
                }
    }

    [Fact]
    public void LimitsWithTheDefaults_AreWhatTheOldCodeGave()
    {
        foreach (var width in new[] { 0, 1, 15, 29, 30, 1000, 2280, 3000, 4200, 5760, 9999 })
            foreach (var height in new[] { 0, 1, 1320, 3240, 7777 })
            {
                Assert.Equal(width <= 0 ? int.MaxValue : (int)Math.Floor(width / 2.0 / 15), RoomSizeRules.SnakeLengthLimit(width, 15, new RoomMapOptions()));
                Assert.Equal(width <= 0 || height <= 0 ? double.PositiveInfinity : 0.4 * Math.Min(width, height), RoomSizeRules.ShotRangeLimit(width, height, new RoomMapOptions()));
            }
    }

    [Fact]
    public void For_ALargerLeastShare_MakesARoomForAFewBigger()
    {
        var size = RoomSizeRules.For(2, FullWidth, FullHeight, FullCapacity, new RoomMapOptions { MinShare = 0.6 });

        Assert.Equal(new RoomSize(3480, 1920), size);
    }

    [Fact]
    public void For_AnotherUnit_RoundsToIt()
    {
        var size = RoomSizeRules.For(8, FullWidth, FullHeight, FullCapacity, new RoomMapOptions { Unit = 15 });

        Assert.Equal(0, size.Width % 15);
        Assert.Equal(0, size.Height % 15);
        Assert.NotEqual(RoomSizeRules.For(8, FullWidth, FullHeight, FullCapacity), size);
    }

    [Fact]
    public void Limits_FollowTheirShares()
    {
        var options = new RoomMapOptions { ShotRangeShare = 0.25, SnakeLengthShare = 0.25 };

        Assert.Equal(810, RoomSizeRules.ShotRangeLimit(5760, 3240, options), 9);
        Assert.Equal(96, RoomSizeRules.SnakeLengthLimit(5760, 15, options));
    }

    [Theory]
    [InlineData(0.0, 120, 0.4, 0.5)]
    [InlineData(1.5, 120, 0.4, 0.5)]
    [InlineData(0.4, -1, 0.4, 0.5)]
    [InlineData(0.4, 120, 0.0, 0.5)]
    [InlineData(0.4, 120, 0.4, 0.0)]
    [InlineData(double.NaN, 120, 0.4, 0.5)]
    public void Options_ThatDoNotHoldUp_AreRefused(double minShare, int unit, double shotRangeShare, double snakeLengthShare)
        => Assert.ThrowsAny<ArgumentException>(() => new RoomMapOptions
        {
            MinShare = minShare, Unit = unit, ShotRangeShare = shotRangeShare, SnakeLengthShare = snakeLengthShare
        }.EnsureValid());

    private static readonly RoomMapOptions Defaults = new();

    /// <summary>The code of <see cref="RoomSizeRules.For"/> before its numbers were settings, as the reference.</summary>
    private static RoomSize OldFor(int capacity, int fullWidth, int fullHeight, int fullCapacity)
    {
        const double minShare = 0.4;
        const int unit = 120;
        if (capacity <= 0 || fullCapacity <= 0 || capacity >= fullCapacity || fullWidth <= 0 || fullHeight <= 0)
            return new RoomSize(fullWidth, fullHeight);
        var share = Math.Max(minShare, Math.Sqrt((double)capacity / fullCapacity));
        int Rounded(double size, int full)
        {
            var units = (int)Math.Round(size / unit, MidpointRounding.AwayFromZero);
            return Math.Clamp(units * unit, Math.Min(unit, full), full);
        }
        return new RoomSize(Rounded(fullWidth * share, fullWidth), Rounded(fullHeight * share, fullHeight));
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
