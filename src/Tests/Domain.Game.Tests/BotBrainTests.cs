using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class BotBrainTests
{
    /// <summary>A bot at its sharpest, with a brain whose hands do not shake nor slip and whose aim is true: what it means to do, done exactly.</summary>
    private static readonly BotSkill Sharp = new(Lookahead: 250, SenseRadius: 600, Aggression: 1, ReactionMilliseconds: 100, Aim: 1, Composure: 1);
    private static readonly BotSkill Clumsy = Sharp with { Aim = 0, Composure = 0 };
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly BotBrain _brain = new(new BotOptions { MinScoreToShoot = 6, MinScoreToBoost = 15, SlipChance = 0, MaxAimErrorDegrees = 0, SteeringNoiseDegrees = 0 });
    /// <summary>A brain with the faults of a person, as shipped.</summary>
    private readonly BotBrain _human = new(new BotOptions { MinScoreToShoot = 6, MinScoreToBoost = 15 });

    private static BotView View(
        double headX = 500, double headY = 500, double heading = 0, long score = 20,
        BotFood[]? foods = null, (double X, double Y)[]? snakes = null, BotThreat[]? hazards = null, BotZone? zone = null,
        (double X, double Y)[]? heads = null, (double X, double Y)[]? ways = null, double shotRange = 900, double? rivalHeading = null,
        bool shielded = false)
        => new(new Point(headX, headY), heading, score, Width: 15, RoomWidth: 2000, RoomHeight: 2000,
            foods ?? [],
            (snakes ?? []).Select(at => new BotThreat(new Point(at.X, at.Y), 15))
                .Concat((heads ?? []).Select(at => new BotThreat(new Point(at.X, at.Y), 15, BotSnakePart.Head)))
                .Concat((ways ?? []).Select(at => new BotThreat(new Point(at.X, at.Y), 15, BotSnakePart.Way)))
                .ToArray(),
            hazards ?? [],
            zone)
        {
            Now = Now,
            ShotRange = shotRange,
            // Each head belongs to a snake going straight away from the bot, unless told otherwise: then leading it changes nothing.
            Rivals = (heads ?? []).Select((at, index) => new BotRival(
                new Guid(index + 1, 0, 0, new byte[8]), new Point(at.X, at.Y),
                rivalHeading ?? Math.Atan2(at.Y - headY, at.X - headX), 20, 15, Shielded: shielded)).ToArray()
        };

    private static BotFood Food(double x, double y, long value = 1) => new(new Point(x, y), value);

    private BotThought Think(BotView view, BotSkill skill, double wander = 0, ulong seed = 1, BotBrain? brain = null, BotGoal? goal = null)
    {
        var dice = new BotDice(seed);
        return (brain ?? _brain).Think(view, skill, BotMemory.Fresh(wander) with { Goal = goal ?? default }, ref dice);
    }

    private BotDecision Decide(BotView view, BotSkill skill, double wander = 0, ulong seed = 1, BotGoal? goal = null)
        => Think(view, skill, wander, seed, goal: goal).Decision;

    /// <summary>A bot set on the pile of food at a point, for long.</summary>
    private static BotGoal Feed(double x, double y) => new(BotGoalKind.Feed, new Point(x, y), Now.AddHours(1));

    /// <summary>Whether going this way from the head runs into the point within the distance.</summary>
    private static bool Leads(double angle, double fromX, double fromY, double toX, double toY, double within = 250, double reach = 30)
    {
        var (dx, dy) = (toX - fromX, toY - fromY);
        var along = dx * Math.Cos(angle) + dy * Math.Sin(angle);
        var across = Math.Abs(dy * Math.Cos(angle) - dx * Math.Sin(angle));
        return along > 0 && along <= within && across <= reach;
    }

    private static double Degrees(double radians) => radians * 180 / Math.PI;

    [Fact]
    public void Decide_FoodStraightAhead_KeepsItsHeading()
    {
        var decision = Decide(View(foods: [Food(700, 500)]), Sharp, goal: Feed(700, 500));

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_FoodToOneSide_TurnsTowardIt()
    {
        var decision = Decide(View(foods: [Food(500, 700)]), Sharp, goal: Feed(500, 700));

        Assert.True(Math.Sin(decision.Angle) > 0.5);
    }

    [Fact]
    public void Decide_FoodAtAnOddAngle_SteersStraightAtIt_NotToTheNearestOfSomeFixedTurns()
    {
        var (x, y) = (500 + 300 * Math.Cos(Math.PI * 37 / 180), 500 + 300 * Math.Sin(Math.PI * 37 / 180));

        var decision = Decide(View(foods: [Food(x, y)]), Sharp, goal: Feed(x, y));

        Assert.Equal(37, Degrees(decision.Angle), 6);
    }

    [Fact]
    public void Decide_NothingToEat_GoesWhereItWasWandering()
    {
        var decision = Decide(View(), Sharp, wander: -0.8);

        Assert.True(decision.Angle < 0);
    }

    [Fact]
    public void Think_NothingToEat_TheWayItWandersDrifts_AndIsKeptInMind()
    {
        var thoughts = Enumerable.Range(1, 20).Select(seed => Think(View(), Sharp, wander: 0.5, seed: (ulong)seed)).ToArray();

        Assert.All(thoughts, thought => Assert.InRange(thought.Memory.Wander, 0.2, 0.8));
        Assert.True(thoughts.Select(thought => thought.Memory.Wander).Distinct().Count() > 10);
        Assert.All(thoughts, thought => Assert.Equal(thought.Memory.Wander, thought.Decision.Angle, 9));
    }

    [Fact]
    public void Decide_FoodFartherThanItSees_IsNotGoneFor()
    {
        var decision = Decide(View(foods: [Food(500, 1200)]), Sharp);

        Assert.True(Math.Sin(decision.Angle) < 0.5);
    }

    [Fact]
    public void Decide_FeedingOnAPile_GoesForTheFoodWorthMostInIt_NotForAnyFoodItSees()
    {
        var decision = Decide(View(foods: [Food(500, 400, value: 3), Food(500, 900), Food(560, 880, value: 2)]), Sharp, goal: Feed(520, 900));

        Assert.True(Math.Sin(decision.Angle) > 0.9);
    }

    [Fact]
    public void Decide_Wandering_ItEatsWhatIsCloseOnItsWay_ButGoesNoFurtherForFood()
    {
        var wander = new BotGoal(BotGoalKind.Wander, new Point(500, 500), Now.AddHours(1));

        Assert.True(Math.Sin(Decide(View(foods: [Food(500, 600)]), Sharp, wander: -0.4, goal: wander).Angle) > 0.9);
        Assert.True(Decide(View(foods: [Food(500, 700)]), Sharp, wander: -0.4, goal: wander).Angle < 0);
    }

    [Fact]
    public void Decide_FleeingASnake_GoesAwayFromIt()
    {
        var flee = new BotGoal(BotGoalKind.Flee, new Point(800, 500), Now.AddHours(1), new Guid(1, 0, 0, new byte[8]), Bias: 0.3);

        var decision = Decide(View(heads: [(800, 500)]), Sharp, goal: flee);

        Assert.Equal(Math.PI + 0.3 - 2 * Math.PI, decision.Angle, 6);
    }

    [Fact]
    public void Decide_HuntingASnake_ItGoesAfterItWhereverItIs_LeadingIt()
    {
        var hunt = new BotGoal(BotGoalKind.Hunt, new Point(500, 900), Now.AddHours(1), new Guid(1, 0, 0, new byte[8]));

        var decision = Decide(View(heads: [(500, 900)], rivalHeading: 0), Sharp, goal: hunt);

        // 400 below it, going right at 225 a second: 200 further on when a shot gets there.
        Assert.Equal(Math.Atan2(400, 200), decision.Angle, 3);
    }

    [Fact]
    public void Decide_HuntingASnakeThatIsTooClose_ItBreaksOffToOneSide_RatherThanRunIntoIt()
    {
        var hunt = new BotGoal(BotGoalKind.Hunt, new Point(500, 650), Now.AddHours(1), new Guid(1, 0, 0, new byte[8]), Bias: 1);

        var decision = Decide(View(heads: [(500, 650)], rivalHeading: 0), Sharp, goal: hunt);

        Assert.Equal(-0.9 * Math.PI, decision.Angle, 6);
    }

    /// <summary>A bot set on the vault at a point, for long.</summary>
    private static BotGoal VaultAt(double x, double y) => new(BotGoalKind.Vault, new Point(x, y), Now.AddHours(1), Bias: 1);

    private static BotView WithVault(BotView view, BotGoal goal) => view with { Vault = new BotTarget(goal.Target, 60) };

    [Theory]
    [InlineData(1200, 500, 0)]
    [InlineData(500, 1200, 90)]
    [InlineData(500 + 250 * 0.8, 500 + 250 * 0.6, 36.87)]
    [InlineData(650, 500, 126)]
    public void Decide_SetOnTheVault_ItGoesToIt_PointsAtItWithinTheReachOfItsShots_AndTurnsOffRoundItWhenTooClose(double x, double y, double degrees)
    {
        var vault = VaultAt(x, y);

        var decision = Decide(WithVault(View(score: 40), vault), Sharp, goal: vault);

        Assert.Equal(degrees, Degrees(decision.Angle), 1);
    }

    [Theory]
    [InlineData(750, 40, true)]
    [InlineData(750, 11, false)]
    [InlineData(1000, 40, false)]
    public void Think_SetOnTheVault_ItShootsItWhenItsAimIsOnIt_InRange_AndWhileItHasTheMassToSpare(double x, long score, bool shoots)
    {
        var brain = new BotBrain(new BotOptions { ObjectiveShotChance = 1, SlipChance = 0, MaxAimErrorDegrees = 0, MinScoreForObjectives = 25 });
        var vault = VaultAt(x, 500);

        var decision = Think(WithVault(View(score: score), vault), Sharp, brain: brain, goal: vault).Decision;

        Assert.Equal(shoots, decision.Shoot);
    }

    [Fact]
    public void Think_SetOnTheTurret_ItShootsItToo()
    {
        var brain = new BotBrain(new BotOptions { ObjectiveShotChance = 1, SlipChance = 0, MaxAimErrorDegrees = 0 });
        var turret = new BotGoal(BotGoalKind.Turret, new Point(750, 500), Now.AddHours(1), Bias: 1);

        var decision = Think(View(score: 40) with { Turret = new BotTarget(turret.Target, 60) }, Sharp, brain: brain, goal: turret).Decision;

        Assert.True(decision.Shoot);
    }

    [Fact]
    public void Think_ASmallSnake_SpendsAShotOnlyOnAHead_ItsMassIsItsLife()
    {
        var brain = new BotBrain(new BotOptions { ShotChance = 1, HeadShotEagerness = 1, MinScoreToShoot = 6, SlipChance = 0, MaxAimErrorDegrees = 0 });
        var wandering = new BotGoal(BotGoalKind.Wander, new Point(500, 500), Now.AddHours(1));

        Assert.False(Think(View(score: 10, snakes: [(850, 500)]), Sharp, brain: brain, goal: wandering).Decision.Shoot);
        Assert.True(Think(View(score: 10, heads: [(850, 500)]), Sharp, brain: brain, goal: wandering).Decision.Shoot);
        Assert.True(Think(View(score: 12, snakes: [(850, 500)]), Sharp, brain: brain, goal: wandering).Decision.Shoot);
    }

    private static readonly Guid Chaser = new(1, 0, 0, new byte[8]);

    private static BotGoal FleeFrom(double x, double y) => new(BotGoalKind.Flee, new Point(x, y), Now.AddHours(1), Chaser);

    [Theory]
    [InlineData(700, 40, true)]
    [InlineData(900, 40, false)]
    [InlineData(700, 10, false)]
    public void Decide_FleeingASnakeThatIsClose_ItBoostsAway_WhenItHasTheMass(double x, long score, bool boosts)
    {
        var decision = Decide(View(score: score, heads: [(x, 500)], rivalHeading: Math.PI), Sharp, goal: FleeFrom(x, 500));

        Assert.Equal(boosts, decision.Boost);
    }

    [Fact]
    public void Decide_DuringASugarRush_BoostingIsFree_SoItBoostsToWhereItGoes_EvenWithoutMassToSpare()
    {
        var view = View(score: 2, foods: [Food(800, 500)]);

        Assert.False(Decide(view, Sharp, goal: Feed(800, 500)).Boost);
        Assert.True(Decide(view with { SugarRush = true }, Sharp, goal: Feed(800, 500)).Boost);
    }

    [Theory]
    [InlineData(20, true)]
    [InlineData(35, false)]
    public void Decide_HuntingAMuchSmallerSnake_ItBoostsToFinishIt_NotOneItsSize(long preyScore, bool boosts)
    {
        var hunt = new BotGoal(BotGoalKind.Hunt, new Point(850, 500), Now.AddHours(1), Chaser);
        var plain = View(score: 40, heads: [(850, 500)]);
        var view = plain with { Rivals = [plain.Rivals[0] with { Score = preyScore }] };

        Assert.Equal(boosts, Decide(view, Sharp, goal: hunt).Boost);
    }

    [Fact]
    public void Decide_RacingToAPrize_ItBoostsOnlyWhenAnotherSnakeIsAsNearToIt()
    {
        var prize = new BotGoal(BotGoalKind.Prize, new Point(800, 500), Now.AddHours(1));
        var view = View(score: 40) with { Prize = new Point(800, 500) };
        var contested = View(score: 40, heads: [(800, 700)], rivalHeading: Math.PI / 2) with { Prize = new Point(800, 500) };

        Assert.False(Decide(view, Sharp, goal: prize).Boost);
        Assert.True(Decide(contested, Sharp, goal: prize).Boost);
    }

    [Fact]
    public void Decide_ItBoostsOnlyWhenTheWayIsClearAsFarAsItWouldLookWhenBoosting()
    {
        // It looks 310 ahead at its speed, 346 at its boost: the snake 320 ahead is in the way of a boost only.
        var clear = View(foods: [Food(1000, 500, value: 10)]);
        var blocked = View(foods: [Food(1000, 500, value: 10)], snakes: [(820, 500)]);

        Assert.True(Decide(clear, Sharp, goal: Feed(1000, 500)).Boost);
        var decision = Decide(blocked, Sharp, goal: Feed(1000, 500));
        Assert.Equal(0, decision.Angle, 9);
        Assert.False(decision.Boost);
    }

    [Fact]
    public void Decide_ADashOfItsOwnThatIsOn_MakesItLookFarther_AsBoostingDoes()
    {
        var view = View(foods: [Food(1000, 500)], snakes: [(820, 500)]);

        Assert.Equal(0, Decide(view, Sharp, goal: Feed(1000, 500)).Angle, 9);
        Assert.NotEqual(0, Decide(view with { DashFactor = 1.8 }, Sharp, goal: Feed(1000, 500)).Angle, 3);
    }

    [Fact]
    public void Decide_ARichFoodWithAnotherHeadNear_IsNoPlaceToRaceFor()
    {
        var crowded = View(foods: [Food(800, 500, value: 10)], heads: [(500, 700)], rivalHeading: Math.PI / 2);

        Assert.False(Decide(crowded, Sharp, goal: Feed(800, 500)).Boost);
    }

    [Fact]
    public void Decide_FeedingOrWandering_ItDoesNotBoostAllTheTime_HoweverMuchMassItHas()
    {
        Assert.False(Decide(View(score: 400, foods: [Food(800, 500)]), Sharp, goal: Feed(800, 500)).Boost);
        Assert.False(Decide(View(score: 400), Sharp).Boost);
    }

    [Fact]
    public void Think_AShotFlyingAtItsHead_ItRaisesAShieldBurst_IfOneIsReady()
    {
        var coming = View() with { Shots = [new BotShot(new Point(650, 500), -1, 0)] };
        var passing = View() with { Shots = [new BotShot(new Point(650, 600), -1, 0)] };
        var shield = new BotKit(Shield: true);

        Assert.True(Decide(coming with { Kit = shield }, Sharp).UseAbility);
        Assert.False(Decide(passing with { Kit = shield }, Sharp).UseAbility);
        Assert.False(Decide(coming, Sharp).UseAbility);
    }

    [Fact]
    public void Think_FleeingASnakeThatIsClose_ItDashesAway_IfADashIsReady()
    {
        var view = View(foods: [Food(1000, 500)], heads: [(700, 500)], rivalHeading: Math.PI);

        Assert.True(Decide(view with { Kit = new BotKit(Dash: true) }, Sharp, goal: FleeFrom(700, 500)).UseAbility);
        Assert.False(Decide(view with { Kit = new BotKit(Dash: true) }, Sharp, goal: Feed(1000, 500)).UseAbility);
    }

    [Fact]
    public void Think_BeingHurt_ItUsesAHealPulse_IfOneIsReady()
    {
        var hurt = BotMemory.Fresh(0) with { LastScore = 30, Goal = Feed(800, 500) };
        var dice = new BotDice(1);

        var thought = _brain.Think(View(score: 25, foods: [Food(800, 500)]) with { Kit = new BotKit(Heal: true) }, Sharp, hurt, ref dice);

        Assert.True(thought.Decision.UseAbility);
    }

    [Fact]
    public void Think_NotHurt_ItUsesAReadyHealPulseOnlyNowAndThen()
    {
        var view = View(foods: [Food(800, 500)]) with { Kit = new BotKit(Heal: true) };

        var used = Enumerable.Range(1, 1000).Count(seed => Decide(view, Sharp, seed: (ulong)seed, goal: Feed(800, 500)).UseAbility);

        Assert.InRange(used, 10, 60);
    }

    [Fact]
    public void Think_WithADashReadyItDoesNotWant_ItPressesOnlyForAShield_APressWouldSendItOffFast()
    {
        var hurt = BotMemory.Fresh(0) with { LastScore = 30, Goal = Feed(800, 500) };
        var dice = new BotDice(1);
        var view = View(score: 25, foods: [Food(800, 500)]) with { Kit = new BotKit(Dash: true, Heal: true) };
        var shot = view with { Shots = [new BotShot(new Point(650, 500), -1, 0)], Kit = new BotKit(Shield: true, Dash: true) };

        Assert.False(_brain.Think(view, Sharp, hurt, ref dice).Decision.UseAbility);
        Assert.True(Decide(shot, Sharp, goal: Feed(800, 500)).UseAbility);
    }

    [Fact]
    public void Think_FoodThickAroundIt_ItBurstsItsVacuum_IfOneIsReady()
    {
        var thick = Enumerable.Range(0, 4).Select(index => Food(560 + index * 20, 540)).ToArray();
        var vacuum = new BotKit(Vacuum: true, VacuumReach: 220);

        Assert.True(Decide(View(foods: thick) with { Kit = vacuum }, Sharp, goal: Feed(600, 540)).UseAbility);
        Assert.False(Decide(View(foods: thick[..3]) with { Kit = vacuum }, Sharp, goal: Feed(600, 540)).UseAbility);
    }

    [Fact]
    public void Decide_SetOnAPrize_ItGoesToIt()
    {
        var prize = new BotGoal(BotGoalKind.Prize, new Point(500, 1200), Now.AddHours(1));

        var decision = Decide(View() with { Prize = new Point(500, 1200) }, Sharp, goal: prize);

        Assert.Equal(Math.PI / 2, decision.Angle, 6);
    }

    [Fact]
    public void Think_LosingMassToAHit_ItFeelsHurt_SpendingALittleItDoesNot()
    {
        var memory = BotMemory.Fresh(0) with { LastScore = 30 };
        var dice = new BotDice(1);

        var hit = _brain.Think(View(score: 26), Sharp, memory, ref dice);
        var spent = _brain.Think(View(score: 28), Sharp, memory, ref dice);

        Assert.Equal(Now, hit.Memory.HurtAt);
        Assert.Equal(default, spent.Memory.HurtAt);
        Assert.Equal(28, spent.Memory.LastScore);
    }

    [Fact]
    public void Decide_AnotherSnakeInItsWay_TurnsAway()
    {
        var decision = Decide(View(snakes: [(600, 500)]), Sharp);

        Assert.False(Leads(decision.Angle, 500, 500, 600, 500));
    }

    [Fact]
    public void Decide_FoodBehindAnotherSnake_IsNotWorthDying()
    {
        var decision = Decide(View(foods: [Food(700, 500)], snakes: [(600, 470), (600, 500), (600, 530)]), Sharp, goal: Feed(700, 500));

        Assert.DoesNotContain(new[] { 470.0, 500, 530 }, y => Leads(decision.Angle, 500, 500, 600, y));
    }

    [Fact]
    public void Decide_BlockedAheadAndOnOneSide_TurnsToTheOther()
    {
        var wall = new[] { (600.0, 500.0), (590, 460), (570, 420), (540, 390), (500, 380) };

        var decision = Decide(View(snakes: wall), Sharp);

        Assert.True(Math.Sin(decision.Angle) > 0);
    }

    [Fact]
    public void Decide_ASnakeAcrossTheEdgeOfTheWorld_IsSeenTheShortWayRound()
    {
        var decision = Decide(View(headX: 1950, foods: [Food(150, 500)], snakes: [(50, 500)]), Sharp, goal: Feed(150, 500));

        Assert.NotEqual(0, decision.Angle, 3);
    }

    [Fact]
    public void Decide_ASnakeFartherThanItLooksAhead_IsNoReasonToTurn()
    {
        var decision = Decide(View(foods: [Food(1000, 500)], snakes: [(900, 500)]), Sharp, goal: Feed(1000, 500));

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_ABotThatSeesLess_NoticesLater()
    {
        var clumsy = Sharp with { Lookahead = 80 };

        var decision = Decide(View(foods: [Food(1000, 500)], snakes: [(650, 500)]), clumsy, goal: Feed(1000, 500));

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_AMineInItsWay_TurnsAway()
    {
        var decision = Decide(View(hazards: [new BotThreat(new Point(600, 500), 20)]), Sharp);

        Assert.False(Leads(decision.Angle, 500, 500, 600, 500));
    }

    [Fact]
    public void Decide_OutsideTheZone_HeadsForItsMiddle_WhateverFoodIsTheOtherWay()
    {
        var zone = new BotZone(new Point(500, 1300), 300);

        var decision = Decide(View(foods: [Food(500, 300)], zone: zone), Sharp);

        Assert.True(Math.Sin(decision.Angle) > 0.5);
    }

    [Fact]
    public void Decide_WellInsideTheZone_GoesForFood()
    {
        var zone = new BotZone(new Point(500, 500), 800);

        var decision = Decide(View(foods: [Food(500, 300)], zone: zone), Sharp, goal: Feed(500, 300));

        Assert.True(Math.Sin(decision.Angle) < -0.5);
    }

    [Fact]
    public void Decide_AnotherSnakeStraightAheadInRange_TheShotIsLinedUp()
    {
        var decision = Decide(View(snakes: [(850, 505)]), Sharp);

        Assert.True(decision.ShotLinedUp);
    }

    [Theory]
    [InlineData(850, 560)]
    [InlineData(1100, 500)]
    [InlineData(300, 500)]
    public void Decide_AnotherSnakeToTheSideTooFarOrBehind_NoShot(double x, double y)
    {
        var decision = Decide(View(snakes: [(x, y)]), Sharp);

        Assert.False(decision.ShotLinedUp);
    }

    [Fact]
    public void Decide_AnotherSnakeAheadBeyondTheRangeOfAShotInThisRoom_NoShot()
    {
        var decision = Decide(View(snakes: [(850, 500)], heads: [(880, 500)], shotRange: 300), Sharp);

        Assert.False(decision.ShotLinedUp);
        Assert.False(decision.Shoot);
    }

    [Fact]
    public void Decide_AHeadStraightAhead_ThatNoBodyCovers_IsAHeadLinedUp()
    {
        var decision = Decide(View(heads: [(850, 505)]), Sharp);

        Assert.True(decision.ShotLinedUp);
        Assert.True(decision.HeadLinedUp);
    }

    [Fact]
    public void Decide_ABodyStraightAhead_IsAShotLinedUp_ButNoHead()
    {
        var decision = Decide(View(snakes: [(850, 505)]), Sharp);

        Assert.True(decision.ShotLinedUp);
        Assert.False(decision.HeadLinedUp);
    }

    [Fact]
    public void Decide_AHeadBehindABody_IsCoveredByIt()
    {
        var decision = Decide(View(snakes: [(800, 500)], heads: [(880, 500)]), Sharp);

        Assert.True(decision.ShotLinedUp);
        Assert.False(decision.HeadLinedUp);
    }

    [Fact]
    public void Decide_WhereAHeadIsGoing_DoesNotCoverIt()
    {
        var decision = Decide(View(heads: [(880, 500)], ways: [(820, 500)]), Sharp);

        Assert.True(decision.HeadLinedUp);
    }

    [Fact]
    public void Decide_ABotThatLikesAFight_TurnsToAnUncoveredHeadNearItsWay_RatherThanToFood()
    {
        var decision = Decide(View(heads: [(500 + 380 * Math.Cos(0.44), 500 + 380 * Math.Sin(0.44))], foods: [Food(500, 300, value: 3)]), Sharp);

        Assert.Equal(0.44, decision.Angle, 6);
    }

    [Theory]
    [InlineData(0.4, 20, false)]
    [InlineData(1, 5, false)]
    [InlineData(1, 20, true)]
    public void Decide_ABotThatIsShy_OrHasNoMassToShoot_OrFacesAShieldedHead_DoesNotTurnToIt(double aggression, long score, bool shielded)
    {
        var view = View(score: score, foods: [Food(1000, 500)], heads: [(500 + 380 * Math.Cos(0.44), 500 + 380 * Math.Sin(0.44))], shielded: shielded);

        var decision = Decide(view, Sharp with { Aggression = aggression }, goal: Feed(1000, 500));

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_AHeadCoveredByItsBody_IsNotTurnedTo()
    {
        var head = (X: 500 + 380 * Math.Cos(0.44), Y: 500 + 380 * Math.Sin(0.44));
        var body = (X: 500 + 300 * Math.Cos(0.44), Y: 500 + 300 * Math.Sin(0.44));

        var decision = Decide(View(foods: [Food(1000, 500)], heads: [head], snakes: [body]), Sharp, goal: Feed(1000, 500));

        Assert.Equal(0, decision.Angle, 9);
    }

    [Fact]
    public void Decide_AMovingHead_IsLed_AsFarAsItWillGoWhileTheShotFlies()
    {
        // 400 ahead, going down the screen at 225 a second; a shot flies 450 a second, so it gets there in 0.89 s, 200 further on.
        var decision = Decide(View(heads: [(900, 500)], rivalHeading: Math.PI / 2), Sharp);

        Assert.Equal(Math.Atan2(200, 400), decision.Angle, 3);
    }

    [Fact]
    public void Decide_TooLittleMassToSpend_NoShot()
    {
        var decision = Decide(View(score: 5, snakes: [(850, 500)]), Sharp);

        Assert.False(decision.ShotLinedUp);
    }

    [Fact]
    public void Decide_APeacefulBot_NeverLinesUpAShot()
    {
        var decision = Decide(View(snakes: [(850, 500)]), Sharp with { Aggression = 0 });

        Assert.False(decision.ShotLinedUp);
        Assert.False(decision.Shoot);
    }

    [Fact]
    public void Think_AHeadLinedUp_ABotIsAboutThreeTimesAsKeenToShootAsAtABody()
    {
        var brain = new BotBrain(new BotOptions { ShotChance = 0.2, HeadShotEagerness = 3, SlipChance = 0, MaxAimErrorDegrees = 0 });
        var calm = Sharp with { Aggression = 0.5 };

        var wandering = new BotGoal(BotGoalKind.Wander, new Point(500, 500), Now.AddHours(1));
        double ShareShot(BotView view)
            => Enumerable.Range(1, 2000).Count(seed => Think(view, calm, seed: (ulong)seed, brain: brain, goal: wandering).Decision.Shoot) / 2000.0;

        Assert.InRange(ShareShot(View(snakes: [(850, 500)])), 0.07, 0.13);
        Assert.InRange(ShareShot(View(heads: [(850, 500)])), 0.25, 0.35);
    }

    [Fact]
    public void Think_TheSnakeItHunts_ItFiresAtTwiceAsReadily_ItCameForThat()
    {
        var brain = new BotBrain(new BotOptions { ShotChance = 0.2, HeadShotEagerness = 3, SlipChance = 0, MaxAimErrorDegrees = 0 });
        var calm = Sharp with { Aggression = 0.5 };
        var hunt = new BotGoal(BotGoalKind.Hunt, new Point(850, 500), Now.AddHours(1), new Guid(1, 0, 0, new byte[8]));

        var share = Enumerable.Range(1, 2000).Count(seed => Think(View(heads: [(850, 500)]), calm, seed: (ulong)seed, brain: brain, goal: hunt).Decision.Shoot) / 2000.0;

        Assert.InRange(share, 0.55, 0.65);
    }

    [Fact]
    public void Decide_ARichFoodAndMassToSpare_BoostsToIt()
    {
        var decision = Decide(View(foods: [Food(800, 500, value: 10)]), Sharp, goal: Feed(800, 500));

        Assert.True(decision.Boost);
    }

    [Fact]
    public void Decide_PlainFood_IsNotWorthBoosting()
    {
        var decision = Decide(View(foods: [Food(800, 500)]), Sharp, goal: Feed(800, 500));

        Assert.False(decision.Boost);
    }

    [Fact]
    public void Decide_TooLittleMass_DoesNotBoost()
    {
        var decision = Decide(View(score: 14, foods: [Food(800, 500, value: 10)]), Sharp, goal: Feed(800, 500));

        Assert.False(decision.Boost);
    }

    [Fact]
    public void Decide_ACalmBot_DoesNotBoost()
    {
        var decision = Decide(View(foods: [Food(800, 500, value: 10)]), Sharp with { Aggression = 0.3 }, goal: Feed(800, 500));

        Assert.False(decision.Boost);
    }

    [Fact]
    public void Think_TheSameViewMindAndSeed_GiveTheSameThought_AnotherSeedMayNot()
    {
        var view = View(foods: [Food(620, 700), Food(300, 300, 4)], snakes: [(600, 500), (640, 520)], heads: [(850, 505)]);

        Assert.Equal(Think(view, Clumsy, seed: 7, brain: _human), Think(view, Clumsy, seed: 7, brain: _human));
        Assert.Contains(Enumerable.Range(8, 20), seed => Think(view, Clumsy, seed: (ulong)seed, brain: _human) != Think(view, Clumsy, seed: 7, brain: _human));
    }

    [Fact]
    public void Think_ItActsAReactionTimeAfterItSees_AndThinksAgainAboutAsOften_NeverLikeClockwork()
    {
        var brain = new BotBrain(new BotOptions { SlipChance = 0 });

        var thoughts = Enumerable.Range(1, 200).Select(seed => Think(View(), Sharp with { ReactionMilliseconds = 200 }, seed: (ulong)seed, brain: brain)).ToArray();

        Assert.All(thoughts, thought => Assert.InRange(thought.ReactAfter.TotalMilliseconds, 140, 260));
        Assert.All(thoughts, thought => Assert.InRange(thought.ThinkAgainAfter.TotalMilliseconds, 140, 260));
        Assert.InRange(thoughts.Average(thought => thought.ThinkAgainAfter.TotalMilliseconds), 190, 210);
        Assert.True(thoughts.Select(thought => thought.ReactAfter).Distinct().Count() > 150);
    }

    [Fact]
    public void Think_SomethingInItsWay_StartlesIt_ItActsAndLooksAgainSooner()
    {
        var brain = new BotBrain(new BotOptions { ReactionSpread = 0, SlipChance = 0 });
        var skill = Sharp with { ReactionMilliseconds = 200 };

        var calm = Think(View(foods: [Food(800, 500)]), skill, brain: brain);
        var startled = Think(View(snakes: [(650, 500)]), skill, brain: brain);

        Assert.Equal((200, 200), (calm.ReactAfter.TotalMilliseconds, calm.ThinkAgainAfter.TotalMilliseconds));
        Assert.Equal((120, 120), (startled.ReactAfter.TotalMilliseconds, startled.ThinkAgainAfter.TotalMilliseconds));
    }

    [Fact]
    public void Decide_ASlowBot_KeepsMoreDistance_ForWhatItGoesBeforeItCanReact()
    {
        // 250 ahead of it, and 15 for the size of the body: a bot that sees 200 ahead notices it only when it reacts slowly enough.
        var view = View(foods: [Food(1000, 500)], snakes: [(765, 500)]);

        Assert.Equal(0, Decide(view, Sharp with { Lookahead = 200, ReactionMilliseconds = 100 }, goal: Feed(1000, 500)).Angle, 9);
        Assert.NotEqual(0, Decide(view, Sharp with { Lookahead = 200, ReactionMilliseconds = 300 }, goal: Feed(1000, 500)).Angle, 3);
    }

    [Fact]
    public void Decide_ABoostingBot_LooksFartherAhead_ForItGoesFarther()
    {
        var view = View(foods: [Food(1000, 500)], snakes: [(790, 500)]);
        var skill = Sharp with { Lookahead = 200, ReactionMilliseconds = 100 };

        Assert.Equal(0, Decide(view, skill, goal: Feed(1000, 500)).Angle, 9);
        Assert.NotEqual(0, Decide(view with { Boosting = true }, skill, goal: Feed(1000, 500)).Angle, 3);
    }

    [Fact]
    public void Decide_ATurnThatWouldSweepThroughABodyNearItsHead_IsNotTaken_ItTurnsTheOtherWay()
    {
        // The food is behind it on the left; the end of that turn is clear, but a body lies where the turn would sweep.
        var (foodX, foodY) = (500 + 300 * Math.Cos(Math.PI * 150 / 180), 500 + 300 * Math.Sin(Math.PI * 150 / 180));
        var body = (500 + 60 * Math.Cos(Math.PI * 75 / 180), 500 + 60 * Math.Sin(Math.PI * 75 / 180));

        var decision = Decide(View(foods: [Food(foodX, foodY)], snakes: [body]), Sharp, goal: Feed(foodX, foodY));

        Assert.True(decision.Angle < 0, $"It turned to {Degrees(decision.Angle)} degrees.");
    }

    [Fact]
    public void Decide_UnderAStrike_ItGoesStraightOut_AndBoostsWhenItWouldNotMakeItOtherwise()
    {
        var escape = new BotGoal(BotGoalKind.Escape, new Point(560, 500), Now.AddSeconds(2));
        var soon = View(score: 40) with { Strikes = [new BotStrike(new Point(560, 500), 90, 0.4)] };
        var later = View(score: 40) with { Strikes = [new BotStrike(new Point(560, 500), 90, 1.5)] };

        var hurried = Decide(soon, Sharp, goal: escape);

        Assert.Equal(Math.PI, Math.Abs(hurried.Angle), 6);
        Assert.True(hurried.Boost);
        Assert.False(Decide(later, Sharp, goal: escape).Boost);
    }

    [Fact]
    public void Decide_JustBorn_ItHeadsForOpenGround_AndNeitherShootsNorBoosts()
    {
        var shelter = new BotGoal(BotGoalKind.Shelter, new Point(500, 500), Now.AddSeconds(3));
        var view = View(score: 40, heads: [(850, 500)], snakes: [(500, 300), (520, 300), (540, 300)], foods: [Food(800, 500, 10)]) with { BornSeconds = 3 };

        var decision = Decide(view, Sharp, goal: shelter);

        Assert.True(Math.Sin(decision.Angle) > 0.3, $"It went to {Degrees(decision.Angle)} degrees.");
        Assert.False(decision.Shoot);
        Assert.False(decision.Boost);
    }

    [Fact]
    public void Think_WithoutASpread_ItIsClockwork()
    {
        var brain = new BotBrain(new BotOptions { ReactionSpread = 0, SlipChance = 0 });

        var thought = Think(View(), Sharp with { ReactionMilliseconds = 200 }, brain: brain);

        Assert.Equal((200, 200), (thought.ReactAfter.TotalMilliseconds, thought.ThinkAgainAfter.TotalMilliseconds));
    }

    [Fact]
    public void Think_AnUncomposedHand_Shakes_ASteadyOneDoesNot()
    {
        var brain = new BotBrain(new BotOptions { SlipChance = 0 });
        var view = View(foods: [Food(800, 500)]);

        double[] Angles(BotSkill skill)
            => Enumerable.Range(1, 100).Select(seed => Think(view, skill, seed: (ulong)seed, brain: brain, goal: Feed(800, 500)).Decision.Angle).ToArray();

        Assert.All(Angles(Sharp), angle => Assert.Equal(0, angle, 9));
        var shaken = Angles(Sharp with { Composure = 0 });
        Assert.Contains(shaken, angle => Math.Abs(Degrees(angle)) > 2);
        Assert.All(shaken, angle => Assert.InRange(Degrees(angle), -12.01, 12.01));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0)]
    public void Think_NowAndThen_ABotSlips_OvershootingATurn_OrActingLate_TheLessComposedTheMoreOften(double slipChance)
    {
        var brain = new BotBrain(new BotOptions { SlipChance = slipChance, SteeringNoiseDegrees = 0, ReactionSpread = 0 });
        var view = View(foods: [Food(500, 800)]);

        (int Overshot, int Late) Slips(BotSkill skill)
        {
            var thoughts = Enumerable.Range(1, 1000).Select(seed => Think(view, skill, seed: (ulong)seed, brain: brain, goal: Feed(500, 800))).ToArray();
            return (thoughts.Count(thought => Degrees(thought.Decision.Angle) > 90 + 14), thoughts.Count(thought => thought.ReactAfter.TotalMilliseconds > 100));
        }

        var clumsy = Slips(Sharp with { Composure = 0 });
        var steady = Slips(Sharp);
        if (slipChance == 0)
        {
            Assert.Equal((0, 0, 0, 0), (clumsy.Overshot, clumsy.Late, steady.Overshot, steady.Late));
            return;
        }
        Assert.InRange(clumsy.Overshot, 180, 320);
        Assert.InRange(clumsy.Late, 180, 320);
        Assert.InRange(steady.Overshot + steady.Late, 40, 110);
    }

    [Fact]
    public void Think_ASlipNeverOvershootsIntoMoreDanger()
    {
        var brain = new BotBrain(new BotOptions { SlipChance = 1, SteeringNoiseDegrees = 0, ReactionSpread = 0 });
        // Clear straight down the screen, where the food is; a snake just past it, where an overshoot of the turn would go.
        var snake = (X: 500 + 120 * Math.Cos(Math.PI * 118 / 180), Y: 500 + 120 * Math.Sin(Math.PI * 118 / 180));
        var view = View(foods: [Food(500, 800)], snakes: [snake]);

        var angles = Enumerable.Range(1, 200)
            .Select(seed => Think(view, Sharp with { Composure = 0 }, seed: (ulong)seed, brain: brain, goal: Feed(500, 800)).Decision.Angle).ToArray();

        Assert.DoesNotContain(angles, angle => Leads(angle, 500, 500, snake.X, snake.Y, reach: 20));
        Assert.True(angles.Count(angle => Math.Abs(Degrees(angle) - 90) < 1e-6) >= 190);
    }

    [Fact]
    public void Think_AClumsyAim_SometimesFiresAtWhatIsNotInLine_AndHoldsFireAtWhatIs()
    {
        var brain = new BotBrain(new BotOptions { ShotChance = 1, SlipChance = 0 });

        int LinedUp(BotSkill skill, (double X, double Y) snake)
            => Enumerable.Range(1, 400).Count(seed => Think(View(snakes: [snake]), skill, seed: (ulong)seed, brain: brain).Decision.ShotLinedUp);

        Assert.InRange(LinedUp(Sharp with { Aim = 0 }, (850, 545)), 20, 130);
        Assert.InRange(LinedUp(Sharp with { Aim = 0 }, (850, 500)), 60, 250);
        Assert.Equal(0, LinedUp(Sharp, (850, 545)));
        Assert.InRange(LinedUp(Sharp, (850, 500)), 380, 400);
    }

    [Fact]
    public void Skill_From_GoesFromTheClumsiestToTheSharpest()
    {
        var clumsy = BotSkill.From(0, 0, 0.999, 0, 0.5, 0);
        var sharp = BotSkill.From(0.999, 0.999, 0, 0.999, 0.5, 0.999);

        Assert.True(clumsy.Lookahead < sharp.Lookahead);
        Assert.True(clumsy.SenseRadius < sharp.SenseRadius);
        Assert.True(clumsy.ReactionMilliseconds > sharp.ReactionMilliseconds);
        Assert.True(clumsy.Aggression < sharp.Aggression);
        Assert.True(clumsy.Aim < sharp.Aim);
        Assert.True(clumsy.Composure < sharp.Composure);
    }

    [Theory]
    [InlineData(-0.1, 12, 4, 0.06)]
    [InlineData(0.3, 46, 4, 0.06)]
    [InlineData(0.3, 12, 31, 0.06)]
    [InlineData(0.3, 12, 4, 1.1)]
    public void Options_ThatABotCouldNotPlayWith_AreRefused(double spread, double aimError, double noise, double slips)
    {
        var options = new BotOptions { ReactionSpread = spread, MaxAimErrorDegrees = aimError, SteeringNoiseDegrees = noise, SlipChance = slips };

        Assert.Throws<ArgumentOutOfRangeException>(() => new BotBrain(options));
    }

    [Fact]
    public void Options_OfBefore_AreValid()
        => new BotOptions().EnsureValid();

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
