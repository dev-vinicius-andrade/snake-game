using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class SnakeSizeRulesTests
{
    private readonly SnakeSizeRules _rules = new(new SnakeRulesOptions());

    [Theory]
    [InlineData(0, 6)]
    [InlineData(1, 7)]
    [InlineData(10, 16)]
    [InlineData(-5, 6)]
    public void TargetLength_MassGiven_AddsOneSegmentPerFruit(long mass, int expected)
        => Assert.Equal(expected, _rules.TargetLength(initialLength: 6, mass));

    [Theory]
    [InlineData(4, 8)]
    [InlineData(5, 8)]
    [InlineData(6, 9)]
    public void TargetLength_MassPerSegmentTwo_NeedsTwoFruitsPerSegment(long mass, int expected)
        => Assert.Equal(expected, new SnakeSizeRules(new SnakeRulesOptions { MassPerSegment = 2 }).TargetLength(6, mass));

    [Theory]
    [InlineData(185, 191)]
    [InlineData(186, 192)]
    [InlineData(187, 192)]
    [InlineData(5000, 192)]
    public void TargetLength_ASnakeStopsGettingLongerAtItsFullLength(long mass, int expected)
        => Assert.Equal(expected, _rules.TargetLength(6, mass));

    [Fact]
    public void TargetLength_AFullLengthShorterThanANewSnake_IsNotUsed()
        => Assert.Equal(6, new SnakeSizeRules(new SnakeRulesOptions { MaxLength = 3 }).TargetLength(6, 40));

    [Theory]
    [InlineData(10, 16)]
    [InlineData(5000, 5006)]
    public void Size_IsTheLengthTheMassWouldGive_WithNoLimit(long mass, int expected)
        => Assert.Equal(expected, _rules.Size(6, mass));

    [Theory]
    [InlineData(11, 10, 11)]
    [InlineData(24, 500, 24)]
    [InlineData(192, 186, 192)]
    [InlineData(192, 1860, 1866)]
    public void SizeOf_IsTheSegmentsOfASnake_AndWhatItsMassMakesOfItOnceItIsAtFullLength(int length, long mass, int expected)
        => Assert.Equal(expected, _rules.SizeOf(6, length, mass));

    [Theory]
    [InlineData(24, 18, 1.0)]
    [InlineData(24, 500, 1.0)]
    [InlineData(192, 186, 1.0)]
    [InlineData(192, 1860, 10.0)]
    [InlineData(192, 10, 1.0)]
    public void SegmentMass_IsMoreInASnakeAtFullLength_WhoseMassIsSpreadOverItsSegments(int length, long mass, double expected)
        => Assert.Equal(expected, _rules.SegmentMass(6, length, mass), 9);

    [Theory]
    [InlineData(76, 76)]
    [InlineData(100, 100)]
    [InlineData(500, 192)]
    public void FullLength_InASmallerRoom_IsItsLimit_NeverMoreThanTheLongestASnakeGets(int roomLimit, int expected)
        => Assert.Equal(expected, _rules.FullLength(6, roomLimit));

    [Fact]
    public void FullLength_ARoomLimitShorterThanANewSnake_IsNotUsed()
        => Assert.Equal(6, _rules.FullLength(6, 3));

    [Theory]
    [InlineData(60, 66)]
    [InlineData(70, 76)]
    [InlineData(5000, 76)]
    public void TargetLength_InARoomForTwo_StopsAtHalfItsWidth(long mass, int expected)
        => Assert.Equal(expected, _rules.TargetLength(6, mass, longest: 76));

    [Theory]
    [InlineData(76, 70, 76)]
    [InlineData(76, 700, 706)]
    [InlineData(60, 700, 60)]
    public void SizeOf_InASmallerRoom_CountsTheMassFromTheFullLengthOfThatRoom(int length, long mass, int expected)
        => Assert.Equal(expected, _rules.SizeOf(6, length, mass, longest: 76));

    [Theory]
    [InlineData(76, 700, 10.0)]
    [InlineData(60, 700, 1.0)]
    public void SegmentMass_InASmallerRoom_IsSpreadFromTheFullLengthOfThatRoom(int length, long mass, double expected)
        => Assert.Equal(expected, _rules.SegmentMass(6, length, mass, longest: 76), 9);

    [Fact]
    public void Constructor_AFullLengthUnderTwo_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new SnakeSizeRules(new SnakeRulesOptions { MaxLength = 1 }));

    [Fact]
    public void TargetLength_InitialLengthBelowOne_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => _rules.TargetLength(0, 3));

    [Fact]
    public void Constructor_InvalidMassPerSegment_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new SnakeSizeRules(new SnakeRulesOptions { MassPerSegment = 0 }));


    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(-5, 1.0)]
    [InlineData(25, 1.5)]
    [InlineData(100, 2.0)]
    [InlineData(400, 3.0)]
    [InlineData(900, 4.0)]
    [InlineData(2500, 6.0)]
    [InlineData(10000, 6.0)]
    public void WidthScale_GrowsWithTheRootOfTheMass_UpToTheLimit(long mass, double expected)
        => Assert.Equal(expected, _rules.WidthScale(mass), 9);

    [Fact]
    public void WidthScale_OtherOptions_DoublesAtThatMassAndStopsAtThatLimit()
    {
        var rules = new SnakeSizeRules(new SnakeRulesOptions { WidthDoublesAtMass = 50, MaxWidthScale = 2.5 });

        Assert.Equal(2.0, rules.WidthScale(50), 9);
        Assert.Equal(2.5, rules.WidthScale(5000), 9);
    }

    [Fact]
    public void WidthScale_LimitOfOne_KeepsEverySnakeThin()
        => Assert.Equal(1.0, new SnakeSizeRules(new SnakeRulesOptions { MaxWidthScale = 1 }).WidthScale(900), 9);

    [Theory]
    [InlineData(0, 3)]
    [InlineData(100, 0.5)]
    public void Constructor_InvalidWidthOptions_Throws(double doublesAt, double limit)
        => Assert.Throws<ArgumentOutOfRangeException>(
            () => new SnakeSizeRules(new SnakeRulesOptions { WidthDoublesAtMass = doublesAt, MaxWidthScale = limit }));
}
