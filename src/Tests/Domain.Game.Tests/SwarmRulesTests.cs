using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

/// <summary>The swarm of a survival room (docs/SURVIVAL_MODE.md): its curve, its ring, how it chases and keeps apart, bites, dies and is capped.</summary>
public sealed class SwarmRulesTests
{
    /// <summary>The map of a room for 1 to 4 people (docs/ROOMS.md).</summary>
    private const double Width = 2280;
    private const double Height = 1320;

    private static Func<double> Seeded(int seed = 7)
    {
        var random = new Random(seed);
        return random.NextDouble;
    }

    private static SwarmRules Rules(SurvivalOptions? options = null, int seed = 7) => new(options ?? new SurvivalOptions(), Seeded(seed));

    private static SwarmState Swarm(SwarmRules rules, double width = Width, double height = Height) => rules.NewSwarm(width, height);

    private static int AddMite(SwarmState swarm, float x, float y, float dirX = 1, float dirY = 0)
        => swarm.Add(EnemyKind.Mite, x, y, 1, dirX, dirY);

    private static double Apart(SwarmState swarm, double ax, double ay, double bx, double by)
    {
        var dx = SwarmRules.Apart(bx - ax, swarm.Width);
        var dy = SwarmRules.Apart(by - ay, swarm.Height);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    // ---- options

    [Fact]
    public void Options_AsTheyShip_HoldUp() => new SurvivalOptions().EnsureValid();

    [Fact]
    public void Options_TheShippedNumbers_AreTheDocument()
    {
        var options = new SurvivalOptions();

        Assert.Equal(300, options.Cap);
        Assert.Equal((180.0, 8.0, 1, 2L), (options.MiteSpeed, options.MiteRadius, options.MiteHitPoints, options.MiteDrop));
        Assert.Equal((2L, 4L), (options.MiteBiteBody, options.MiteBiteHead));
        Assert.Equal(0.15, options.BiteCooldownSeconds);
        Assert.Equal(48, options.GridCell);
    }

    public static TheoryData<SurvivalOptions> Broken() => new()
    {
        new SurvivalOptions { Cap = 0 },
        new SurvivalOptions { MiteSpeed = 0 },
        new SurvivalOptions { MiteRadius = 30 },
        new SurvivalOptions { MiteHitPoints = 0 },
        new SurvivalOptions { MiteBiteBody = 0 },
        new SurvivalOptions { SpawnsPerSecondStart = 0 },
        new SurvivalOptions { TargetPerMinute = -1 },
        new SurvivalOptions { BoostRamDamage = 0 },
        new SurvivalOptions { SpawnTries = 0 },
        new SurvivalOptions { TurnRate = double.NaN },
        new SurvivalOptions { DropColor = " " },
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void Options_ThatDoNotHoldUp_AreRefused(SurvivalOptions options)
        => Assert.ThrowsAny<ArgumentException>(() => new SwarmRules(options));

    [Fact]
    public void Options_ChangedLive_ApplyOnTheNextCall_AndASwarmKeepsItsCap()
    {
        var settings = new Domain.Game.Settings.LiveSettings<SurvivalOptions>(new SurvivalOptions());
        var rules = new SwarmRules(settings, Seeded());
        var swarm = Swarm(rules);
        Assert.Equal(12, rules.AliveTarget(0, 1));
        Assert.Equal(1, rules.RamDamage(boosting: false));

        settings.Reconfigure(new SurvivalOptions { TargetStart = 20, RamDamage = 2, Cap = 50 });

        Assert.Equal(20, rules.AliveTarget(0, 1));
        Assert.Equal(2, rules.RamDamage(boosting: false));
        Assert.Equal(300, swarm.Capacity);
        Assert.Equal(50, Swarm(rules).Capacity);
    }

    // ---- the curve

    [Theory]
    [InlineData(0, 12)]
    [InlineData(1, 19)]
    [InlineData(2, 28)]
    [InlineData(5, 65)]
    [InlineData(10, 162)]
    public void AliveTarget_ForOnePerson_FollowsTheCurveOfTheDocument(double minutes, int expected)
        => Assert.Equal(expected, Rules().AliveTarget(minutes, 1));

    [Theory]
    [InlineData(2, 19)]
    [InlineData(4, 34)]
    public void AliveTarget_GrowsWithTheParty(int people, int expected)
        => Assert.Equal(expected, Rules().AliveTarget(0, people));

    [Fact]
    public void AliveTarget_NeverPassesTheCap()
    {
        Assert.Equal(300, Rules().AliveTarget(12, 4));
        Assert.Equal(300, Rules().AliveTarget(60, 1));
    }

    [Fact]
    public void AliveTarget_BeforeTheStartOrWithNobody_IsTheStart()
    {
        Assert.Equal(12, Rules().AliveTarget(-3, 1));
        Assert.Equal(12, Rules().AliveTarget(0, 0));
    }

    [Theory]
    [InlineData(0, 1.5)]
    [InlineData(5, 3.5)]
    [InlineData(10, 5.5)]
    public void SpawnsPerSecond_GrowsWithTime(double minutes, double expected)
        => Assert.Equal(expected, Rules().SpawnsPerSecond(minutes), 6);

    [Fact]
    public void SpawnsDue_AreTheRateOfNow_InWholeEnemies()
    {
        var rules = Rules();
        var swarm = Swarm(rules);

        Assert.Equal(1, rules.SpawnsDue(swarm, 1, 1));
        Assert.Equal(2, rules.SpawnsDue(swarm, 1, 1));
        Assert.Equal(1, rules.SpawnsDue(swarm, 1, 1));
    }

    [Fact]
    public void SpawnsDue_NeverMoreThanTheGapToTheTarget()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        for (var index = 0; index < 11; index++) AddMite(swarm, 10, 10);

        Assert.Equal(1, rules.SpawnsDue(swarm, 1, 10));
        AddMite(swarm, 10, 10);
        Assert.Equal(0, rules.SpawnsDue(swarm, 1, 10));
    }

    [Fact]
    public void SpawnsDue_AThinnedSwarm_ComesBackAtTheRate_NotAtOnce()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.RunSeconds = 600;

        Assert.Equal(6, rules.SpawnsDue(swarm, 1, 30));
    }

    [Fact]
    public void SpawnsDue_AtTheCap_AreSkippedAndCounted()
    {
        var rules = Rules(new SurvivalOptions { Cap = 5, SpawnsPerSecondStart = 10 });
        var swarm = Swarm(rules);
        for (var index = 0; index < 4; index++) AddMite(swarm, 10, 10);
        swarm.RunSeconds = 600;

        Assert.Equal(1, rules.SpawnsDue(swarm, 1, 1));
        AddMite(swarm, 10, 10);
        Assert.Equal(0, rules.SpawnsDue(swarm, 1, 1));
        Assert.True(swarm.Skipped > 0);
    }

    [Fact]
    public void Spawn_NeverMakesMoreThanTheArraysHold()
    {
        var rules = Rules(new SurvivalOptions { Cap = 3 });
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 1140, 660, 7.5f);

        Assert.Equal(3, rules.Spawn(swarm, 10));
        Assert.Equal(3, swarm.Count);
        Assert.Equal(new[] { 1, 2, 3 }, swarm.Id.Take(3));
    }

    // ---- the ring

    [Fact]
    public void Spawn_IsOutOfTheViewOfTheHead_AndFarFromIt()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 1140, 660, 7.5f);

        Assert.Equal(40, rules.Spawn(swarm, 40));

        var options = rules.Options;
        for (var index = 0; index < swarm.Count; index++)
        {
            var dx = Math.Abs(SwarmRules.Apart(swarm.X[index] - 1140, Width));
            var dy = Math.Abs(SwarmRules.Apart(swarm.Y[index] - 660, Height));
            Assert.True(dx >= options.ViewHalfWidth + options.ViewMargin || dy >= options.ViewHalfHeight + options.ViewMargin, $"{dx}, {dy} is on the screen");
            Assert.True(Math.Sqrt(dx * dx + dy * dy) >= options.MinSpawnDistance);
        }
    }

    [Fact]
    public void Spawn_TheRingWrapsWithTheWorld()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 20, 20, 7.5f);

        rules.Spawn(swarm, 30);

        Assert.All(Enumerable.Range(0, swarm.Count), index =>
        {
            Assert.InRange(swarm.X[index], 0, (float)Width);
            Assert.InRange(swarm.Y[index], 0, (float)Height);
        });
    }

    [Fact]
    public void Spawn_WithFriendsAllOverTheMap_IsNeverOnTopOfAnyHead()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 200, 200, 7.5f);
        swarm.AddTarget(Guid.NewGuid(), 1300, 300, 7.5f);
        swarm.AddTarget(Guid.NewGuid(), 600, 1000, 7.5f);
        swarm.AddTarget(Guid.NewGuid(), 1900, 900, 7.5f);

        rules.Spawn(swarm, 60);

        for (var index = 0; index < swarm.Count; index++)
        for (var target = 0; target < swarm.TargetCount; target++)
            Assert.True(Apart(swarm, swarm.X[index], swarm.Y[index], swarm.TargetX[target], swarm.TargetY[target]) >= rules.Options.MinSpawnDistance);
    }

    [Fact]
    public void Spawn_WithNobodyToChase_MakesNone()
    {
        var rules = Rules();
        var swarm = Swarm(rules);

        Assert.Equal(0, rules.Spawn(swarm, 5));
        Assert.False(rules.TrySpawnPoint(swarm, out _, out _));
    }

    [Fact]
    public void Spawn_TheSameSeed_TheSameSwarm()
    {
        float[] Positions(int seed)
        {
            var rules = Rules(seed: seed);
            var swarm = Swarm(rules);
            swarm.AddTarget(Guid.NewGuid(), 1000, 500, 7.5f);
            rules.Spawn(swarm, 10);
            return swarm.X.Take(10).Concat(swarm.Y.Take(10)).ToArray();
        }

        Assert.Equal(Positions(3), Positions(3));
        Assert.NotEqual(Positions(3), Positions(4));
    }

    [Fact]
    public void Spawn_AMiteIsBornHeadingForTheNearestHead()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 1140, 660, 7.5f);

        rules.Spawn(swarm, 1);

        var wayX = SwarmRules.Apart(1140 - swarm.X[0], Width);
        var wayY = SwarmRules.Apart(660 - swarm.Y[0], Height);
        Assert.True(swarm.DirX[0] * wayX + swarm.DirY[0] * wayY > 0);
        Assert.Equal(1, Math.Sqrt(swarm.DirX[0] * swarm.DirX[0] + swarm.DirY[0] * swarm.DirY[0]), 4);
    }

    // ---- steering

    [Fact]
    public void Move_AMiteWalksStraightAtTheNearestHead_AtItsSpeed()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 800, 300, 7.5f);
        AddMite(swarm, 300, 300);

        rules.Move(swarm, 1.0 / 30);

        Assert.Equal(306, swarm.X[0], 3);
        Assert.Equal(300, swarm.Y[0], 3);
    }

    [Fact]
    public void Move_ChasesTheNearerOfTwoHeads()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 1100, 300, 7.5f);
        swarm.AddTarget(Guid.NewGuid(), 500, 800, 7.5f);
        AddMite(swarm, 500, 500, 0, 1);

        for (var step = 0; step < 30; step++) rules.Move(swarm, 1.0 / 30);

        Assert.True(swarm.Y[0] > 600);
        Assert.Equal(500, swarm.X[0], 0);
    }

    [Fact]
    public void Move_GoesTheShortWayRoundTheWrap()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 2250, 500, 7.5f);
        AddMite(swarm, 50, 500, -1, 0);

        rules.Move(swarm, 1.0 / 30);

        Assert.Equal(44, swarm.X[0], 3);

        for (var step = 0; step < 10; step++) rules.Move(swarm, 1.0 / 30);
        Assert.True(swarm.X[0] > 2200, $"{swarm.X[0]}");
    }

    [Fact]
    public void Move_TurnsAtItsRate_NotOnTheSpot()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 1500, 500, 7.5f);
        AddMite(swarm, 500, 500, 0, -1);

        rules.Move(swarm, 1.0 / 30);
        Assert.True(swarm.DirY[0] < -0.1, "it turned all at once");
        Assert.True(swarm.DirX[0] > 0.1, "it did not turn");

        for (var step = 0; step < 30; step++) rules.Move(swarm, 1.0 / 30);
        Assert.True(swarm.DirX[0] > 0.99);
    }

    [Fact]
    public void Move_WithNobodyToChase_NothingMoves()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        AddMite(swarm, 300, 300);

        rules.Move(swarm, 1.0 / 30);

        Assert.Equal((300f, 300f), (swarm.X[0], swarm.Y[0]));
    }

    // ---- separation

    [Fact]
    public void Move_MitesThatOverlap_PushApart()
    {
        double GapAfter(double weight)
        {
            var rules = Rules(new SurvivalOptions { SeparationWeight = weight });
            var swarm = Swarm(rules);
            swarm.AddTarget(Guid.NewGuid(), 1000, 1200, 7.5f);
            AddMite(swarm, 1000, 400, 0, 1);
            AddMite(swarm, 1004, 400, 0, 1);
            for (var step = 0; step < 5; step++) rules.Move(swarm, 1.0 / 30);
            return Apart(swarm, swarm.X[0], swarm.Y[0], swarm.X[1], swarm.Y[1]);
        }

        Assert.True(GapAfter(1) > GapAfter(0) + 4, $"{GapAfter(1)} against {GapAfter(0)}");
        Assert.True(GapAfter(1) >= 12);
    }

    [Fact]
    public void Move_TwoMitesOnTheVerySameSpot_AreToldApart()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 1000, 1200, 7.5f);
        AddMite(swarm, 1000, 400, 0, 1);
        AddMite(swarm, 1000, 400, 0, 1);

        rules.Move(swarm, 1.0 / 30);

        Assert.NotEqual(swarm.X[0], swarm.X[1]);
    }

    [Fact]
    public void Move_MitesApart_DoNotPushEachOther()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 1000, 1200, 7.5f);
        AddMite(swarm, 1000, 400, 0, 1);
        AddMite(swarm, 1040, 400, 0, 1);

        rules.Move(swarm, 1.0 / 30);

        Assert.Equal(1000, swarm.X[0], 1);
    }

    [Fact]
    public void Move_APileFarFromAnyTarget_SpreadsAndNeverLeavesTheWorld()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 1140, 660, 7.5f);
        for (var index = 0; index < 200; index++) AddMite(swarm, 5 + index % 3, 5 + index % 5);

        for (var step = 0; step < 20; step++) rules.Move(swarm, 1.0 / 30);

        Assert.All(Enumerable.Range(0, swarm.Count), index =>
        {
            Assert.InRange(swarm.X[index], 0, (float)Width);
            Assert.InRange(swarm.Y[index], 0, (float)Height);
        });
    }

    // ---- recycle

    [Fact]
    public void Recycle_AMiteFarFromEveryHead_IsMovedBackToTheRing()
    {
        var rules = Rules();
        var swarm = Swarm(rules, 5760, 3240);
        swarm.AddTarget(Guid.NewGuid(), 500, 500, 7.5f);
        AddMite(swarm, 2900, 1600);
        AddMite(swarm, 900, 500);

        Assert.Equal(1, rules.Recycle(swarm));

        Assert.True(Apart(swarm, swarm.X[0], swarm.Y[0], 500, 500) < 1500);
        Assert.Equal((900f, 500f), (swarm.X[1], swarm.Y[1]));
        Assert.Equal(1, swarm.Id[0]);
    }

    // ---- contacts

    private static SwarmState WithSnake(SwarmRules rules, out Guid snake)
    {
        var swarm = Swarm(rules);
        snake = Guid.NewGuid();
        var target = swarm.AddTarget(snake, 500, 500, 7.5f);
        for (var segment = 0; segment < 5; segment++) swarm.AddBodyPoint(target, segment, 500 - (5 - segment) * 15, 500);
        return swarm;
    }

    [Fact]
    public void FindContacts_AMiteOnTheHead_IsRammed()
    {
        var rules = Rules();
        var swarm = WithSnake(rules, out _);
        AddMite(swarm, 510, 503);

        rules.FindContacts(swarm);

        Assert.Equal(1, swarm.ContactCount);
        Assert.Equal((0, 0, -1), (swarm.ContactEnemy[0], swarm.ContactTarget[0], swarm.ContactSegment[0]));
    }

    [Fact]
    public void FindContacts_AMiteOnTheBody_BitesTheNearestSegment()
    {
        var rules = Rules();
        var swarm = WithSnake(rules, out _);
        AddMite(swarm, 456, 510);

        rules.FindContacts(swarm);

        Assert.Equal(1, swarm.ContactCount);
        Assert.Equal((0, 2), (swarm.ContactTarget[0], swarm.ContactSegment[0]));
    }

    [Fact]
    public void FindContacts_AMiteThatTouchesNothing_HasNoContact()
    {
        var rules = Rules();
        var swarm = WithSnake(rules, out _);
        AddMite(swarm, 456, 540);
        AddMite(swarm, 900, 900);

        rules.FindContacts(swarm);

        Assert.Equal(0, swarm.ContactCount);
    }

    [Fact]
    public void FindContacts_AFatSnake_IsTouchedFartherOut()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 500, 500, 15f);
        AddMite(swarm, 500, 521);

        rules.FindContacts(swarm);

        Assert.Equal(1, swarm.ContactCount);
    }

    [Fact]
    public void FindContacts_ADeadMite_TouchesNothing()
    {
        var rules = Rules();
        var swarm = WithSnake(rules, out _);
        AddMite(swarm, 510, 500);
        swarm.Hp[0] = 0;

        rules.FindContacts(swarm);

        Assert.Equal(0, swarm.ContactCount);
    }

    // ---- bites

    [Theory]
    [InlineData(HitPart.Body, 1.0, 2)]
    [InlineData(HitPart.Head, 1.0, 4)]
    [InlineData(HitPart.Body, 0.5, 1)]
    [InlineData(HitPart.Head, 0.5, 2)]
    [InlineData(HitPart.Body, 0.2, 1)]
    public void BiteMass_IsTheBiteOfTheMite_LessWhatArmorSpares_AtLeast1(HitPart part, double factor, long expected)
        => Assert.Equal(expected, Rules().BiteMass(part, factor));

    [Theory]
    [InlineData(2, 2, true)]
    [InlineData(2, 1, true)]
    [InlineData(2, 0, true)]
    [InlineData(2, 3, false)]
    public void BiteKills_WhenItTakesTheLastMass_OrFindsNone(long bite, long mass, bool kills)
        => Assert.Equal(kills, SwarmRules.BiteKills(bite, mass));

    [Fact]
    public void TryBite_ASnakeIsBittenAtMostOnceEvery150Ms()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        var snake = Guid.NewGuid();
        var other = Guid.NewGuid();

        Assert.True(rules.TryBite(swarm, snake));
        swarm.RunSeconds += 0.1;
        Assert.False(rules.TryBite(swarm, snake));
        Assert.True(rules.TryBite(swarm, other));
        swarm.RunSeconds += 0.05;
        Assert.True(rules.TryBite(swarm, snake));
    }

    [Fact]
    public void RamDamage_BoostingThroughTakesMore()
    {
        Assert.Equal(1, Rules().RamDamage(boosting: false));
        Assert.Equal(3, Rules().RamDamage(boosting: true));
    }

    // ---- death, shots and the cap

    [Fact]
    public void Settle_TakesTheDeadOut_KeepingTheOrderOfTheIds()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        for (var index = 0; index < 5; index++) AddMite(swarm, 100 + index * 50, 100);
        swarm.Hp[1] = 0;
        swarm.Hp[3] = -2;

        rules.Settle(swarm);

        Assert.Equal(3, swarm.Count);
        Assert.Equal(new[] { 1, 3, 5 }, swarm.Id.Take(3));
        Assert.Equal(new[] { 100f, 200f, 300f }, swarm.X.Take(3));
        Assert.Equal(1, swarm.Steps);
    }

    [Fact]
    public void ShotHit_IsTheNearestLivingMiteItReaches()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        AddMite(swarm, 500, 500);
        AddMite(swarm, 512, 500);
        AddMite(swarm, 506, 500);
        swarm.Hp[2] = 0;
        rules.Index(swarm);

        Assert.Equal(1, rules.ShotHit(swarm, 514, 500, 7.5));
        Assert.Equal(-1, rules.ShotHit(swarm, 700, 500, 7.5));
    }

    [Fact]
    public void ShotHit_APiercingShot_HitsEachMiteOnce()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        AddMite(swarm, 500, 500);
        AddMite(swarm, 505, 500);
        rules.Index(swarm);
        var passed = new HashSet<Guid> { SwarmState.GuidOf(swarm.Id[0]) };

        Assert.Equal(1, rules.ShotHit(swarm, 500, 500, 7.5, passed));
        passed.Add(SwarmState.GuidOf(swarm.Id[1]));
        Assert.Equal(-1, rules.ShotHit(swarm, 500, 500, 7.5, passed));
    }

    [Fact]
    public void ShotHit_FindsAMiteAcrossTheEdgeOfTheWorld()
    {
        var rules = Rules();
        var swarm = Swarm(rules);
        AddMite(swarm, 2276, 3);
        rules.Index(swarm);

        Assert.Equal(0, rules.ShotHit(swarm, 2, 1316, 7.5));
    }

    [Fact]
    public void AStepAtTheCap_MakesNoMore()
    {
        var rules = Rules(new SurvivalOptions { Cap = 10, SpawnsPerSecondStart = 100, TargetStart = 1000 });
        var swarm = Swarm(rules);
        swarm.AddTarget(Guid.NewGuid(), 1140, 660, 7.5f);

        for (var step = 0; step < 10; step++)
        {
            rules.Spawn(swarm, rules.SpawnsDue(swarm, 1, 1.0 / 30));
            swarm.RunSeconds += 1.0 / 30;
        }

        Assert.Equal(10, swarm.Count);
        Assert.True(swarm.Skipped > 0);
    }

    // ---- the wire

    [Theory]
    [InlineData(1f, 0f, 0)]
    [InlineData(0f, 1f, 4)]
    [InlineData(-1f, 0f, 8)]
    [InlineData(0f, -1f, 12)]
    [InlineData(0.7071f, 0.7071f, 2)]
    public void HeadingStep_Is16StepsClockwiseOnTheScreen(float x, float y, int expected)
        => Assert.Equal(expected, SwarmRules.HeadingStep(x, y));

    [Fact]
    public void Pack_PutsKindHealthHeadingAndHitInOneNumber()
    {
        var packed = SwarmRules.Pack(EnemyKind.Mite, 1, 1, 0, 1, hit: false);

        Assert.Equal(0, packed & 7);
        Assert.Equal(15, (packed >> 3) & 15);
        Assert.Equal(4, (packed >> 7) & 15);
        Assert.Equal(0, packed >> 11);
        Assert.InRange(SwarmRules.Pack(EnemyKind.Mite, 1, 4, -0.7f, -0.7f, hit: true), 0, 4095);
        Assert.Equal(4, (SwarmRules.Pack(EnemyKind.Mite, 1, 4, 1, 0, hit: false) >> 3) & 15);
    }
}
