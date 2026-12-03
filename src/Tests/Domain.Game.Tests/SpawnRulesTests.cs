using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class SpawnRulesTests
{
    private const double HeadSize = 15;
    private const int Length = 6;
    /// <summary>The smallest room: the map of a room for two.</summary>
    private const double Width = 2280;
    private const double Height = 1320;
    /// <summary>The ideal room kept from a snake: 20 heads.</summary>
    private const double Clearance = 300;

    private static readonly Point Right = new(1, 0);
    private static readonly Point Left = new(-1, 0);
    private static readonly Point Up = new(0, -1);
    private static readonly Point Down = new(0, 1);
    private static readonly Point[] Ways = [Left, Up, Right, Down];

    private readonly SpawnRules _rules = new();

    private static SpawnWorld World(double width = Width, double height = Height) => new(width, height, HeadSize, Length);

    private static Func<double> Fixed(double value) => () => value;

    private static Func<double> Sequence(params double[] values)
    {
        var next = 0;
        return () => values[next++ % values.Length];
    }

    private static SpawnSnake Snake(double width, params (double X, double Y)[] segments)
        => new(segments.Select(segment => new Point(segment.X, segment.Y)).ToArray(), width);

    /// <summary>A straight snake lying left to right from <paramref name="fromX"/>.</summary>
    private static SpawnSnake Line(double fromX, double y, int segments, double width = HeadSize)
        => new(Enumerable.Range(0, segments).Select(index => new Point(fromX + index * HeadSize, y)).ToArray(), width);

    /// <summary>A straight snake lying top to bottom from <paramref name="fromY"/>.</summary>
    private static SpawnSnake Column(double x, double fromY, int segments)
        => new(Enumerable.Range(0, segments).Select(index => new Point(x, fromY + index * HeadSize)).ToArray(), HeadSize);

    private static double Distance(Point a, Point b, double width = Width, double height = Height)
    {
        var dx = Math.Abs(a.X - b.X);
        var dy = Math.Abs(a.Y - b.Y);
        dx = Math.Min(dx, width - dx);
        dy = Math.Min(dy, height - dy);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    [Fact]
    public void SnakeClearance_InARoomWithFewSnakes_IsTwentyHeads()
    {
        var world = World(5760, 3240) with { Snakes = [Line(100, 100, 10), Line(100, 900, 10)] };

        Assert.Equal(Clearance, _rules.SnakeClearance(world), 6);
    }

    [Fact]
    public void SnakeClearance_ShrinksInASmallCrowdedRoom_ButNeverUnderFourHeads()
    {
        var crowded = World() with { Snakes = Enumerable.Range(0, 30).Select(index => Line(0, index * 40, 6)).ToArray() };
        var packed = World(600, 400) with { Snakes = Enumerable.Range(0, 50).Select(index => Line(0, index * 8, 6)).ToArray() };

        Assert.InRange(_rules.SnakeClearance(crowded), 150, 160);
        Assert.Equal(4 * HeadSize, _rules.SnakeClearance(packed), 6);
    }

    [Fact]
    public void Candidates_ReachEveryPartOfTheRoom_AndStayInsideIt()
    {
        var candidates = _rules.Candidates(World(), Fixed(0.5));

        Assert.True(candidates.Count >= new SpawnOptions().CandidateCount);
        Assert.All(candidates, candidate => Assert.True(candidate.X is >= 0 and < Width && candidate.Y is >= 0 and < Height));
        for (var x = 0.0; x < Width; x += 100)
            for (var y = 0.0; y < Height; y += 100)
            {
                var spot = new Point(x, y);
                Assert.Contains(candidates, candidate => Distance(candidate, spot) < 250);
            }
    }

    [Fact]
    public void Candidates_WithAZone_IncludeSpotsInsideTheCircleItWillEndAt_RoundTheWorld()
    {
        var world = World() with { Zone = new SpawnZone(new Point(20, 1300), 1200, 160) };

        var candidates = _rules.Candidates(world, Sequence(0.1, 0.4, 0.7, 0.95, 0.3, 0.6));

        Assert.True(candidates.Count(candidate => Distance(candidate, new Point(20, 1300)) <= 160) >= new SpawnOptions().ZoneCandidateCount);
        Assert.All(candidates, candidate => Assert.True(candidate.X is >= 0 and < Width && candidate.Y is >= 0 and < Height));
    }

    [Fact]
    public void Options_DefaultsAreTheNumbersTheRuleAlwaysHad()
    {
        var options = new SpawnOptions();

        Assert.Equal(32, options.CandidateCount);
        Assert.Equal(8, options.ZoneCandidateCount);
        Assert.Equal(20, options.IdealSnakeClearanceHeads);
        Assert.Equal(4, options.LeastSnakeClearanceHeads);
        Assert.Equal(10, options.ZoneMarginHeads);
        Assert.Equal(2, options.HazardMarginExtraHeads);
        Assert.Equal(24, options.LookAheadHeads);
    }

    [Fact]
    public void AChangedOption_AppliesOnTheNextCall()
    {
        var settings = new Domain.Game.Settings.LiveSettings<SpawnOptions>(new SpawnOptions());
        var rules = new SpawnRules(settings);
        var world = World(5760, 3240) with { Snakes = [Line(100, 100, 10)], Zone = new SpawnZone(new Point(2000, 1500), 1200, 300) };
        Assert.Equal(Clearance, rules.SnakeClearance(world), 6);
        Assert.Equal(32 + 8, rules.Candidates(world, Fixed(0.5)).Count);

        settings.Reconfigure(new SpawnOptions { IdealSnakeClearanceHeads = 30, CandidateCount = 64, ZoneCandidateCount = 2 });

        Assert.Equal(30 * HeadSize, rules.SnakeClearance(world), 6);
        Assert.Equal(11 * 6 + 2, rules.Candidates(world, Fixed(0.5)).Count);
    }

    [Fact]
    public void AShorterLookAhead_SeesLessOfTheWay()
    {
        var world = World(5760, 3240) with { Snakes = [Column(1000 - 15 * HeadSize, 400, 20)] };
        var head = new Point(1000, 500);
        var settings = new Domain.Game.Settings.LiveSettings<SpawnOptions>(new SpawnOptions());
        var rules = new SpawnRules(settings);
        Assert.Equal(1, rules.PickHeading(world, head, Ways, Fixed(0.5)));

        settings.Reconfigure(new SpawnOptions { LookAheadHeads = 5 });

        Assert.Equal(0, rules.PickHeading(world, head, Ways, Fixed(0.5)));
    }

    [Theory]
    [InlineData(0, 8, 20.0, 4.0)]
    [InlineData(32, -1, 20.0, 4.0)]
    [InlineData(32, 8, 3.0, 4.0)]
    [InlineData(32, 8, 20.0, -1.0)]
    public void Options_ThatDoNotHoldUp_AreRefused(int candidates, int zoneCandidates, double ideal, double least)
        => Assert.ThrowsAny<ArgumentException>(() => new SpawnOptions
        {
            CandidateCount = candidates, ZoneCandidateCount = zoneCandidates, IdealSnakeClearanceHeads = ideal, LeastSnakeClearanceHeads = least
        }.EnsureValid());

    [Fact]
    public void Choose_PrefersTheCandidateFarthestFromTheNearestSnake()
    {
        var world = World() with { Snakes = [Line(1000, 600, 6)] };

        var chosen = _rules.Choose(world, [new(1500, 600), new(1700, 1100), new(400, 100)], Fixed(0.5));

        Assert.Equal(new Point(1700, 1100), chosen);
    }

    [Fact]
    public void Choose_MeasuresTheShortWayRoundTheWorld()
    {
        var world = World() with { Snakes = [Column(2270, 500, 10)] };

        var chosen = _rules.Choose(world, [new(10, 560), new(1000, 560)], Fixed(0.5));

        Assert.Equal(new Point(1000, 560), chosen);
    }

    [Fact]
    public void Choose_KeepsFartherFromAWideSnake()
    {
        // A snake six times as wide as a new one is owed half its width more room: 345 away from it is too close, 320 from a thin one is not.
        var world = World() with { Snakes = [Snake(6 * HeadSize, (500, 300)), Snake(HeadSize, (1700, 1000))] };

        var chosen = _rules.Choose(world, [new(845, 300), new(1700, 680)], Fixed(0.5));

        Assert.Equal(new Point(1700, 680), chosen);
    }

    [Fact]
    public void Choose_WithAZone_PrefersTheCircleItWillEndAt_AndNeverOutsideIt()
    {
        var world = World() with { Zone = new SpawnZone(new Point(1140, 660), 600, 160) };

        var chosen = _rules.Choose(world, [new(1840, 660), new(1440, 660), new(1190, 660)], Fixed(0.5));

        Assert.Equal(new Point(1190, 660), chosen);
    }

    [Fact]
    public void Choose_WithSnakesInTheCircleItWillEndAt_TakesASpotWellInsideItsEdgeAndClearOfThem()
    {
        var world = World() with { Zone = new SpawnZone(new Point(1140, 660), 600, 160), Snakes = [Snake(HeadSize, (1140, 660))] };

        // 560 from the middle is inside the zone but not well inside its edge; 50 is in the final circle but on the snake.
        var chosen = _rules.Choose(world, [new(1190, 660), new(1700, 660), new(1540, 660)], Fixed(0.5));

        Assert.Equal(new Point(1540, 660), chosen);
    }

    [Fact]
    public void Choose_KeepsOutOfWhatIsAboutToStrikeOrBlowUp_TheNewBodyIncluded()
    {
        var world = World() with { Hazards = [new SpawnHazard(new Point(1000, 600), 90)] };

        // A strike of 90 is kept clear by the new snake's whole body and two heads more: 90 + 8 heads.
        var chosen = _rules.Choose(world, [new(1000, 790), new(1000, 820)], Fixed(0.5));

        Assert.Equal(new Point(1000, 820), chosen);
    }

    [Fact]
    public void Choose_KeepsOutOfAMaze_AndItsSurroundings()
    {
        var world = World() with { Areas = [new SpawnArea(800, 400, 600, 400)] };

        var chosen = _rules.Choose(world, [new(1000, 600), new(1420, 600), new(1600, 600)], Fixed(0.5));

        Assert.Equal(new Point(1600, 600), chosen);
    }

    [Fact]
    public void Choose_WhenEveryCandidateIsTooClose_TakesTheLeastBad()
    {
        var world = World() with { Snakes = [Snake(HeadSize, (1000, 600))] };

        var chosen = _rules.Choose(world, [new(1050, 600), new(1150, 600), new(1100, 600)], Fixed(0.5));

        Assert.Equal(new Point(1150, 600), chosen);
    }

    [Fact]
    public void Choose_WhenNothingIsClear_StaysInsideTheZoneRatherThanFarFromTheSnakes()
    {
        var world = World() with { Zone = new SpawnZone(new Point(1140, 660), 300, 160), Snakes = [Snake(HeadSize, (1140, 660))] };

        var chosen = _rules.Choose(world, [new(2200, 100), new(1240, 660)], Fixed(0.5));

        Assert.Equal(new Point(1240, 660), chosen);
    }

    [Fact]
    public void Choose_WhereEverySpotIsAsGood_TheDrawDecides()
    {
        Point[] candidates = [new(300, 300), new(1800, 900)];

        Assert.Equal(candidates[1], _rules.Choose(World(), candidates, Sequence(0.1, 0.9)));
        Assert.Equal(candidates[0], _rules.Choose(World(), candidates, Sequence(0.9, 0.1)));
    }

    [Fact]
    public void PickSpot_NextToAWallOfSnakes_LandsClearOfIt()
    {
        var wall = Enumerable.Range(0, 22).Select(row => Line(0, row * 60, 80)).ToArray();
        var world = World() with { Snakes = wall };
        var random = new Random(7);

        for (var join = 0; join < 20; join++)
        {
            var spot = _rules.PickSpot(world, random.NextDouble);

            var nearest = wall.SelectMany(snake => snake.Segments).Min(segment => Distance(segment, spot));
            Assert.True(nearest >= _rules.SnakeClearance(world) + HeadSize, $"{spot} is {nearest} from the wall");
        }
    }

    [Fact]
    public void PickHeading_TakesTheWayWithTheMostRoomAhead()
    {
        var world = World() with { Snakes = [Column(1100, 450, 21), Line(850, 500, 17), Line(850, 700, 17)] };

        var way = _rules.PickHeading(world, new Point(1000, 600), Ways, Fixed(0.5));

        Assert.Equal(Left, Ways[way]);
    }

    [Fact]
    public void PickHeading_NeverLaysTheNewBodyOnAnotherSnake()
    {
        // Heading right would lay the body to the left, on the snake; heading left runs into it.
        var world = World() with { Snakes = [Snake(HeadSize, (955, 600), (970, 600))] };

        var way = _rules.PickHeading(world, new Point(1000, 600), Ways, Fixed(0.5));

        Assert.Contains(Ways[way], new[] { Up, Down });
    }

    [Fact]
    public void PickHeading_WithAZone_LeavingItBlocksTheWay_AndTheWayInWinsATie()
    {
        var open = World() with { Zone = new SpawnZone(new Point(500, 600), 1000, 160) };
        var edge = World() with { Zone = new SpawnZone(new Point(1000, 600), 300, 160) };

        Assert.Equal(Left, Ways[_rules.PickHeading(open, new Point(1000, 600), Ways, Fixed(0.5))]);
        Assert.Equal(Left, Ways[_rules.PickHeading(edge, new Point(1200, 600), Ways, Fixed(0.5))]);
    }

    [Fact]
    public void PickHeading_KeepsOutOfWhatIsAboutToStrike()
    {
        var world = World() with { Hazards = [new SpawnHazard(new Point(1000, 400), 150)], Zone = new SpawnZone(new Point(1000, 100), 2000, 160) };

        Assert.NotEqual(Up, Ways[_rules.PickHeading(world, new Point(1000, 600), Ways, Fixed(0.5))]);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(30.1)]
    public void SnakeRulesOptions_SpawnProtectionOutOfRange_IsRefused(double seconds)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new SnakeRulesOptions { SpawnProtectionSeconds = seconds }.EnsureValid());

    [Fact]
    public void SnakeRulesOptions_ByDefault_ProtectANewSnakeForThreeSeconds()
    {
        var options = new SnakeRulesOptions();

        Assert.Equal(3, options.SpawnProtectionSeconds);
        options.EnsureValid();
        new SnakeRulesOptions { SpawnProtectionSeconds = 0 }.EnsureValid();
    }
}
