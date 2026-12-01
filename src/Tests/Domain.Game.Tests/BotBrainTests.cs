using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class BotBrainTests
{
    private static readonly BotSkill Sharp = new(Lookahead: 250, SenseRadius: 600, Aggression: 1, ReactionMilliseconds: 100);
    private readonly BotBrain _brain = new(new BotOptions { MinScoreToShoot = 6, MinScoreToBoost = 15 });

    private static BotView View(
        double headX = 500, double headY = 500, double heading = 0, long score = 20, double wander = 0,
        BotFood[]? foods = null, (double X, double Y)[]? snakes = null, BotThreat[]? hazards = null, BotZone? zone = null,
        (double X, double Y)[]? heads = null, (double X, double Y)[]? ways = null)
        => new(new Point(headX, headY), heading, score, Width: 15, RoomWidth: 2000, RoomHeight: 2000, wander,
            foods ?? [],
            (snakes ?? []).Select(at => new BotThreat(new Point(at.X, at.Y), 15))
                .Concat((heads ?? []).Select(at => new BotThreat(new Point(at.X, at.Y), 15, BotSnakePart.Head)))
                .Concat((ways ?? []).Select(at => new BotThreat(new Point(at.X, at.Y), 15, BotSnakePart.Way)))
                .ToArray(),
            hazards ?? [],
            zone);

    private static BotFood Food(double x, double y, long value = 1) => new(new Point(x, y), value);

    /// <summary>Whether going this way from the head runs into the point within the distance.</summary>
    private static bool Leads(double angle, double fromX, double fromY, double toX, double toY, double within = 250, double reach = 30)
    {
        var (dx, dy) = (toX - fromX, toY - fromY);
        var along = dx * Math.Cos(angle) + dy * Math.Sin(angle);
        var across = Math.Abs(dy * Math.Cos(angle) - dx * Math.Sin(angle));
        return along > 0 && along <= within && across <= reach;
    }

    [Fact]
    public void Decide_FoodStraightAhead_KeepsItsHeading()
    {
        var decision = _brain.Decide(View(foods: [Food(700, 500)]), Sharp);

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_FoodToOneSide_TurnsTowardIt()
    {
        var decision = _brain.Decide(View(foods: [Food(500, 700)]), Sharp);

        Assert.True(Math.Sin(decision.Angle) > 0.5);
    }

    [Fact]
    public void Decide_NothingToEat_GoesWhereItWasWandering()
    {
        var decision = _brain.Decide(View(wander: -0.4), Sharp);

        Assert.True(decision.Angle < 0);
    }

    [Fact]
    public void Decide_FoodFartherThanItSees_IsNotGoneFor()
    {
        var decision = _brain.Decide(View(foods: [Food(500, 1200)]), Sharp);

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_ARichFoodFarther_IsPreferredToAPlainOneNear()
    {
        var decision = _brain.Decide(View(foods: [Food(500, 400), Food(500, 900, value: 10)]), Sharp);

        Assert.True(Math.Sin(decision.Angle) > 0);
    }

    [Fact]
    public void Decide_AnotherSnakeInItsWay_TurnsAway()
    {
        var decision = _brain.Decide(View(snakes: [(600, 500)]), Sharp);

        Assert.False(Leads(decision.Angle, 500, 500, 600, 500));
    }

    [Fact]
    public void Decide_FoodBehindAnotherSnake_IsNotWorthDying()
    {
        var decision = _brain.Decide(View(foods: [Food(700, 500)], snakes: [(600, 470), (600, 500), (600, 530)]), Sharp);

        Assert.DoesNotContain(new[] { 470.0, 500, 530 }, y => Leads(decision.Angle, 500, 500, 600, y));
    }

    [Fact]
    public void Decide_BlockedAheadAndOnOneSide_TurnsToTheOther()
    {
        var wall = new[] { (600.0, 500.0), (590, 460), (570, 420), (540, 390), (500, 380) };

        var decision = _brain.Decide(View(snakes: wall), Sharp);

        Assert.True(Math.Sin(decision.Angle) > 0);
    }

    [Fact]
    public void Decide_ASnakeAcrossTheEdgeOfTheWorld_IsSeenTheShortWayRound()
    {
        var decision = _brain.Decide(View(headX: 1950, snakes: [(50, 500)]), Sharp);

        Assert.NotEqual(0, decision.Angle, 3);
    }

    [Fact]
    public void Decide_ASnakeFartherThanItLooksAhead_IsNoReasonToTurn()
    {
        var decision = _brain.Decide(View(snakes: [(900, 500)]), Sharp);

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_ABotThatSeesLess_NoticesLater()
    {
        var clumsy = Sharp with { Lookahead = 80 };

        var decision = _brain.Decide(View(snakes: [(650, 500)]), clumsy);

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_AMineInItsWay_TurnsAway()
    {
        var decision = _brain.Decide(View(hazards: [new BotThreat(new Point(600, 500), 20)]), Sharp);

        Assert.False(Leads(decision.Angle, 500, 500, 600, 500));
    }

    [Fact]
    public void Decide_OutsideTheZone_HeadsForItsMiddle_WhateverFoodIsTheOtherWay()
    {
        var zone = new BotZone(new Point(500, 1300), 300);

        var decision = _brain.Decide(View(foods: [Food(500, 300)], zone: zone), Sharp);

        Assert.True(Math.Sin(decision.Angle) > 0.5);
    }

    [Fact]
    public void Decide_WellInsideTheZone_GoesForFood()
    {
        var zone = new BotZone(new Point(500, 500), 800);

        var decision = _brain.Decide(View(foods: [Food(500, 300)], zone: zone), Sharp);

        Assert.True(Math.Sin(decision.Angle) < -0.5);
    }

    [Fact]
    public void Decide_AnotherSnakeStraightAheadInRange_TheShotIsLinedUp()
    {
        var decision = _brain.Decide(View(snakes: [(850, 505)]), Sharp);

        Assert.True(decision.ShotLinedUp);
    }

    [Theory]
    [InlineData(850, 560)]
    [InlineData(1100, 500)]
    [InlineData(300, 500)]
    public void Decide_AnotherSnakeToTheSideTooFarOrBehind_NoShot(double x, double y)
    {
        var decision = _brain.Decide(View(snakes: [(x, y)]), Sharp);

        Assert.False(decision.ShotLinedUp);
    }

    [Fact]
    public void Decide_AHeadStraightAhead_ThatNoBodyCovers_IsAHeadLinedUp()
    {
        var decision = _brain.Decide(View(heads: [(850, 505)]), Sharp);

        Assert.True(decision.ShotLinedUp);
        Assert.True(decision.HeadLinedUp);
    }

    [Fact]
    public void Decide_ABodyStraightAhead_IsAShotLinedUp_ButNoHead()
    {
        var decision = _brain.Decide(View(snakes: [(850, 505)]), Sharp);

        Assert.True(decision.ShotLinedUp);
        Assert.False(decision.HeadLinedUp);
    }

    [Fact]
    public void Decide_AHeadBehindABody_IsCoveredByIt()
    {
        var decision = _brain.Decide(View(snakes: [(800, 500)], heads: [(880, 500)]), Sharp);

        Assert.True(decision.ShotLinedUp);
        Assert.False(decision.HeadLinedUp);
    }

    [Fact]
    public void Decide_WhereAHeadIsGoing_DoesNotCoverIt()
    {
        var decision = _brain.Decide(View(heads: [(880, 500)], ways: [(820, 500)]), Sharp);

        Assert.True(decision.HeadLinedUp);
    }

    [Fact]
    public void Decide_ABotThatLikesAFight_TurnsToAnUncoveredHeadNearItsWay_RatherThanToFood()
    {
        var decision = _brain.Decide(View(heads: [(500 + 380 * Math.Cos(0.44), 500 + 380 * Math.Sin(0.44))], foods: [Food(500, 300, value: 3)]), Sharp);

        Assert.True(decision.Angle > 0.3);
        Assert.True(decision.Angle < 0.6);
    }

    [Theory]
    [InlineData(0.4, 20)]
    [InlineData(1, 5)]
    public void Decide_ABotThatIsShy_OrHasNoMassToShoot_DoesNotTurnToAHead(double aggression, long score)
    {
        var decision = _brain.Decide(View(score: score, heads: [(500 + 380 * Math.Cos(0.44), 500 + 380 * Math.Sin(0.44))]), Sharp with { Aggression = aggression });

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_AHeadCoveredByItsBody_IsNotTurnedTo()
    {
        var head = (X: 500 + 380 * Math.Cos(0.44), Y: 500 + 380 * Math.Sin(0.44));
        var body = (X: 500 + 300 * Math.Cos(0.44), Y: 500 + 300 * Math.Sin(0.44));

        var decision = _brain.Decide(View(heads: [head], snakes: [body]), Sharp);

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_TooLittleMassToSpend_NoShot()
    {
        var decision = _brain.Decide(View(score: 5, snakes: [(850, 500)]), Sharp);

        Assert.False(decision.ShotLinedUp);
    }

    [Fact]
    public void Decide_APeacefulBot_NeverLinesUpAShot()
    {
        var decision = _brain.Decide(View(snakes: [(850, 500)]), Sharp with { Aggression = 0 });

        Assert.False(decision.ShotLinedUp);
    }

    [Fact]
    public void Decide_ARichFoodAndMassToSpare_BoostsToIt()
    {
        var decision = _brain.Decide(View(foods: [Food(800, 500, value: 10)]), Sharp);

        Assert.True(decision.Boost);
    }

    [Fact]
    public void Decide_PlainFood_IsNotWorthBoosting()
    {
        var decision = _brain.Decide(View(foods: [Food(800, 500)]), Sharp);

        Assert.False(decision.Boost);
    }

    [Fact]
    public void Decide_TooLittleMass_DoesNotBoost()
    {
        var decision = _brain.Decide(View(score: 14, foods: [Food(800, 500, value: 10)]), Sharp);

        Assert.False(decision.Boost);
    }

    [Fact]
    public void Decide_ACalmBot_DoesNotBoost()
    {
        var decision = _brain.Decide(View(foods: [Food(800, 500, value: 10)]), Sharp with { Aggression = 0.3 });

        Assert.False(decision.Boost);
    }

    [Fact]
    public void Decide_TheSameView_GivesTheSameDecision()
    {
        var view = View(foods: [Food(620, 700), Food(300, 300, 4)], snakes: [(600, 500), (640, 520)]);

        Assert.Equal(_brain.Decide(view, Sharp), _brain.Decide(view, Sharp));
    }

    [Fact]
    public void Skill_From_GoesFromTheClumsiestToTheSharpest()
    {
        var clumsy = BotSkill.From(0, 0, 0.999);
        var sharp = BotSkill.From(0.999, 0.999, 0);

        Assert.True(clumsy.Lookahead < sharp.Lookahead);
        Assert.True(clumsy.SenseRadius < sharp.SenseRadius);
        Assert.True(clumsy.ReactionMilliseconds > sharp.ReactionMilliseconds);
        Assert.True(clumsy.Aggression < sharp.Aggression);
    }

    [Theory]
    [InlineData(1, 7)]
    [InlineData(3, 5)]
    [InlineData(8, 0)]
    [InlineData(20, 0)]
    public void Options_BotsWanted_FillsTheRoomUpToTheTarget(int people, int expected)
        => Assert.Equal(expected, new BotOptions { TargetSnakes = 8, MaxBotsPerRoom = 8 }.BotsWanted(people));

    [Theory]
    [InlineData(1, 20, 7)]
    [InlineData(1, 5, 4)]
    [InlineData(5, 5, 0)]
    [InlineData(12, 20, 0)]
    public void Options_BotsWanted_ARoomIsNeverFilledBeyondThePeopleItHolds(int people, int capacity, int expected)
        => Assert.Equal(expected, new BotOptions { TargetSnakes = 8, MaxBotsPerRoom = 8 }.BotsWanted(people, capacity));

    [Theory]
    [InlineData(1, 30, 7)]
    [InlineData(1, 16, 4)]
    [InlineData(1, 8, 2)]
    [InlineData(1, 4, 1)]
    [InlineData(1, 2, 0)]
    [InlineData(3, 8, 0)]
    public void Options_BotsWanted_ASmallerRoomIsFilledInProportionToThePeopleItIsFor(int people, int capacity, int expected)
        => Assert.Equal(expected, new BotOptions { TargetSnakes = 8, MaxBotsPerRoom = 8 }.BotsWanted(people, capacity, fullCapacity: 30));

    [Fact]
    public void Options_BotsWanted_WithoutTheFullCapacity_FillsUpToWhatTheRoomHolds()
        => Assert.Equal(1, new BotOptions { TargetSnakes = 8, MaxBotsPerRoom = 8 }.BotsWanted(1, 2, fullCapacity: 0));

    [Fact]
    public void Options_BotsWanted_NeverMoreThanTheMost()
        => Assert.Equal(2, new BotOptions { TargetSnakes = 8, MaxBotsPerRoom = 2 }.BotsWanted(1));

    [Fact]
    public void Identity_ABotIdIsABot_AConnectionIdIsNot()
    {
        Assert.True(BotIdentity.IsBot(BotIdentity.NewId()));
        Assert.False(BotIdentity.IsBot("gMx3kQ0f9Jt2"));
        Assert.False(BotIdentity.IsBot(null));
        Assert.NotEqual(BotIdentity.NewId(), BotIdentity.NewId());
    }

    [Fact]
    public void NamePool_StartsWithTheBuiltInNames_AndGoesOnWithMadeUpOnes_AllDifferent()
    {
        var pool = BotNames.Pool(400);

        Assert.Equal(400, pool.Count);
        Assert.Equal(BotNames.Default, pool.Take(BotNames.Default.Count));
        Assert.Equal(400, pool.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(pool, name => Assert.InRange(name.Length, 2, 20));
        Assert.Equal(pool, BotNames.Pool(400));
    }

    [Fact]
    public void NamePool_OfTheSettings_IsNeverAddedTo()
    {
        var options = new BotOptions { Names = ["Fang", "Pixel"] };

        Assert.Equal(new[] { "Fang", "Pixel" }, options.NamePool(10));
        Assert.Equal(BotNames.Default.Count + 10, new BotOptions().NamePool(10).Count);
    }
}
