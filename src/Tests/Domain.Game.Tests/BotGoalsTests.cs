using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class BotGoalsTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly BotSkill Middling = new(Lookahead: 250, SenseRadius: 600, Aggression: 0.5, ReactionMilliseconds: 200, Aim: 0.5, Greed: 0.5, Composure: 0.5);
    private static readonly Guid Big = new(9, 0, 0, new byte[8]);
    private static readonly Guid Small = new(8, 0, 0, new byte[8]);
    private readonly BotGoals _goals = new(new BotOptions { MinScoreToShoot = 6, GoalSeconds = 6, MinScoreForObjectives = 25 });

    private static BotView View(long score = 40, BotFood[]? foods = null, BotRival[]? rivals = null, BotZone? zone = null)
        => new(new Point(500, 500), 0, score, 15, 4000, 4000, foods ?? [], [], [], zone) { Now = Now, Rivals = rivals ?? [], ShotRange = 900 };

    private static BotFood Food(double x, double y, long value = 1) => new(new Point(x, y), value);

    /// <summary>A snake whose head is at a point, heading toward the bot or away from it.</summary>
    private static BotRival Rival(Guid id, double x, double y, long score, bool coming = true)
        => new(id, new Point(x, y), Math.Atan2(500 - y, 500 - x) + (coming ? 0 : Math.PI), score, 15);

    private BotGoal Next(BotView view, BotSkill? skill = null, BotMemory? memory = null, ulong seed = 1)
    {
        var dice = new BotDice(seed);
        return _goals.Next(view, skill ?? Middling, memory ?? BotMemory.Fresh(0), ref dice);
    }

    private BotGoal[] Many(BotView view, BotSkill? skill = null, BotMemory? memory = null, int count = 400)
        => Enumerable.Range(1, count).Select(seed => Next(view, skill, memory, (ulong)seed)).ToArray();

    private static BotMemory Set(BotGoal goal) => BotMemory.Fresh(0) with { Goal = goal };

    [Fact]
    public void Next_NothingAround_ItWanders_ForAFewSeconds()
    {
        var goal = Next(View());

        Assert.Equal(BotGoalKind.Wander, goal.Kind);
        Assert.InRange((goal.Until - Now).TotalSeconds, 1.8, 4.2);
    }

    [Fact]
    public void Next_AZoneAnnounced_ItGoesIntoTheCircleMarked_FromOutsideIt_AndOnlyThen()
    {
        var zone = new BotZone(new Point(1500, 500), 3000, FinalRadius: 300, Announced: true, SecondsLeft: 8);
        var inside = zone with { Middle = new Point(700, 500) };

        Assert.Equal(BotGoalKind.Zone, Next(View(zone: zone)).Kind);
        Assert.Equal(new Point(1500, 500), Next(View(zone: zone)).Target);
        Assert.NotEqual(BotGoalKind.Zone, Next(View(zone: inside)).Kind);
    }

    [Fact]
    public void Next_AZoneClosing_ItHeadsInNearItsEdge_AndKeepsGoingUntilWellInside()
    {
        var zone = new BotZone(new Point(1500, 500), 1100, FinalRadius: 160);
        var going = Set(new BotGoal(BotGoalKind.Zone, zone.Middle, Now.AddHours(1)));

        Assert.Equal(BotGoalKind.Zone, Next(View(zone: zone)).Kind);
        Assert.NotEqual(BotGoalKind.Zone, Next(View(zone: zone with { Radius = 1400 })).Kind);
        Assert.Equal(BotGoalKind.Zone, Next(View(zone: zone with { Radius = 1400 }), memory: going).Kind);
        Assert.NotEqual(BotGoalKind.Zone, Next(View(zone: zone with { Radius = 1800 }), memory: going).Kind);
    }

    [Fact]
    public void Next_AMuchBiggerSnakeComingAtIt_ItFlees_ThatOne()
    {
        var goal = Next(View(rivals: [Rival(Big, 700, 500, 200)]));

        Assert.Equal(BotGoalKind.Flee, goal.Kind);
        Assert.Equal(Big, goal.Rival);
        Assert.InRange((goal.Until - Now).TotalSeconds, 1.5, 3.75);
    }

    [Theory]
    [InlineData(200, false, 300)]
    [InlineData(30, true, 300)]
    [InlineData(200, true, 900)]
    public void Next_ASnakeThatIsNotMuchBigger_OrGoesAway_OrIsFar_IsNotFled(long score, bool coming, double x)
        => Assert.NotEqual(BotGoalKind.Flee, Next(View(rivals: [Rival(Big, x, 500, score, coming)])).Kind);

    [Fact]
    public void Next_TheBolderTheBot_TheBiggerASnakeMustBeToMakeItFlee()
    {
        var view = View(rivals: [Rival(Big, 700, 500, 80)]);

        Assert.Equal(BotGoalKind.Flee, Next(view, Middling with { Aggression = 0 }).Kind);
        Assert.NotEqual(BotGoalKind.Flee, Next(view, Middling with { Aggression = 1 }).Kind);
    }

    [Fact]
    public void Next_BeingHurt_ItFleesTheSnakePointingAtIt_EvenFromAfar()
    {
        var shooter = Rival(Big, 900, 500, 40);
        var hurt = BotMemory.Fresh(0) with { HurtAt = Now.AddSeconds(-0.5) };

        Assert.Equal(BotGoalKind.Flee, Next(View(rivals: [shooter]), memory: hurt).Kind);
        Assert.NotEqual(BotGoalKind.Flee, Next(View(rivals: [shooter])).Kind);
    }

    [Fact]
    public void Next_AGoal_IsKeptForAWhile_NotDecidedAnewAtEveryThought()
    {
        var view = View(foods: [Food(800, 500, 5), Food(300, 300, 5)], rivals: [Rival(Small, 500, 900, 30, coming: false)]);
        var first = Next(view, seed: 3);

        var kept = Enumerable.Range(10, 100).Count(seed => Next(view, memory: Set(first), seed: (ulong)seed) == first);

        Assert.InRange(kept, 85, 100);
    }

    [Fact]
    public void Next_AGoalWhoseTimeIsUp_IsDropped_AndAnotherDrawn()
    {
        var wander = new BotGoal(BotGoalKind.Wander, new Point(500, 500), Now.AddSeconds(-1));

        var goals = Many(View(foods: [Food(800, 500, 5)]), memory: Set(wander), count: 50);

        Assert.Contains(goals, goal => goal.Kind == BotGoalKind.Feed);
        Assert.All(goals, goal => Assert.True(goal.Until > Now));
    }

    [Fact]
    public void Next_FeedingOnAPileThatIsEaten_ItDropsIt()
    {
        var feed = new BotGoal(BotGoalKind.Feed, new Point(800, 500), Now.AddHours(1));

        Assert.Equal(feed, Next(View(foods: [Food(800, 510)]), memory: Set(feed)));
        Assert.NotEqual(feed, Next(View(foods: [Food(300, 300)]), memory: Set(feed)));
    }

    [Theory]
    [InlineData(false, 30, false)]
    [InlineData(true, 30, true)]
    [InlineData(true, 200, false)]
    public void Next_HuntingASnake_ItGivesUpWhenItIsGone_OrHasGrownTooBig(bool inSight, long score, bool kept)
    {
        var hunt = new BotGoal(BotGoalKind.Hunt, new Point(500, 900), Now.AddHours(1), Small);
        var rivals = inSight ? new[] { Rival(Small, 500, 900, score, coming: false) } : [];

        var goal = Next(View(rivals: rivals), memory: Set(hunt), seed: 3);

        Assert.Equal(kept, goal.Kind == BotGoalKind.Hunt && goal.Rival == Small);
    }

    [Fact]
    public void Next_HuntingAProtectedSnake_ItGivesUp()
    {
        var hunt = new BotGoal(BotGoalKind.Hunt, new Point(500, 900), Now.AddHours(1), Small);

        var goal = Next(View(rivals: [Rival(Small, 500, 900, 30, coming: false) with { Shielded = true }]), memory: Set(hunt), seed: 3);

        Assert.NotEqual(BotGoalKind.Hunt, goal.Kind);
    }

    [Fact]
    public void Next_ThePileItFeedsOn_IsTheOneWorthTheTripMost_WhatADeadSnakeLeftOverACrumb()
    {
        var corpse = Enumerable.Range(0, 8).Select(index => Food(500 + index * 10, 900, 3)).ToArray();
        var view = View(foods: [Food(500, 400), .. corpse]);

        var feeding = Many(view).Where(goal => goal.Kind == BotGoalKind.Feed).ToArray();

        Assert.NotEmpty(feeding);
        Assert.All(feeding, goal => Assert.InRange(goal.Target.Y, 850, 950));
    }

    [Fact]
    public void Next_TheGoalDrawn_DependsOnThePersonality_AGreedyBotFeedsMore_ABoldOneHuntsMore()
    {
        var view = View(foods: [Food(800, 500, 2), Food(820, 520, 2)], rivals: [Rival(Small, 500, 800, 30, coming: false)]);

        int Count(BotSkill skill, BotGoalKind kind) => Many(view, skill).Count(goal => goal.Kind == kind);

        var greedy = Middling with { Greed = 1, Aggression = 0.1 };
        var bold = Middling with { Greed = 0, Aggression = 1 };
        Assert.True(Count(greedy, BotGoalKind.Feed) > 2 * Count(bold, BotGoalKind.Feed));
        Assert.True(Count(bold, BotGoalKind.Hunt) > 2 * Count(greedy, BotGoalKind.Hunt));
    }

    [Fact]
    public void Next_TwoBotsInTheSameSpot_DoNotAllDoTheSame()
    {
        var view = View(foods: [Food(800, 500, 2)], rivals: [Rival(Small, 500, 800, 30, coming: false)]);

        var kinds = Many(view, count: 40).Select(goal => goal.Kind).Distinct().ToArray();

        Assert.True(kinds.Length >= 3, string.Join(", ", kinds));
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(30, false)]
    [InlineData(70, false)]
    [InlineData(5, true)]
    public void Next_ANewcomer_OrASnakeTooBigToTakeOn_IsNotHunted_TheWantedOneIsWhateverItsSize(long score, bool wanted)
    {
        var view = View(rivals: [Rival(Small, 500, 800, score, coming: false) with { Wanted = wanted }]);

        var hunted = Many(view, Middling with { Aggression = 0.5 }).Any(goal => goal.Kind == BotGoalKind.Hunt);

        Assert.Equal(wanted || score == 30, hunted);
    }

    [Fact]
    public void Next_TheWantedSnake_IsHuntedMoreOften_ForTheBountyOnIt()
    {
        BotFood[] foods = [Food(800, 500, 2), Food(820, 520, 2)];
        var plain = View(foods: foods, rivals: [Rival(Small, 500, 800, 30, coming: false)]);
        var wanted = View(foods: foods, rivals: [Rival(Small, 500, 800, 30, coming: false) with { Wanted = true }]);

        int Hunts(BotView view) => Many(view).Count(goal => goal.Kind == BotGoalKind.Hunt);

        Assert.True(Hunts(wanted) > Hunts(plain) * 1.2);
    }

    [Fact]
    public void Next_AWithoutTheMassToFight_ItHuntsNothing()
        => Assert.DoesNotContain(Many(View(score: 11, rivals: [Rival(Small, 500, 800, 10, coming: false)])), goal => goal.Kind == BotGoalKind.Hunt);

    [Fact]
    public void Next_APrizeEveryCompassPointsAt_IsAGoal_FromAcrossTheRoom()
    {
        var goals = Many(View() with { Prize = new Point(2500, 2500) });

        Assert.Contains(goals, goal => goal.Kind == BotGoalKind.Prize && goal.Target == new Point(2500, 2500));
    }

    [Fact]
    public void Next_TheVaultAndTheTurret_AreGoals_ForABotWithTheMassToShootThem()
    {
        var view = View() with { Vault = new BotTarget(new Point(1500, 500), 60), Turret = new BotTarget(new Point(500, 1500), 60) };

        var rich = Many(view);
        var poor = Many(view with { Score = 20 });

        Assert.Contains(rich, goal => goal.Kind == BotGoalKind.Vault);
        Assert.Contains(rich, goal => goal.Kind == BotGoalKind.Turret);
        Assert.DoesNotContain(poor, goal => goal.Kind is BotGoalKind.Vault or BotGoalKind.Turret);
    }

    [Fact]
    public void Next_AShyBot_NeverGoesForTheTurret()
        => Assert.DoesNotContain(Many(View() with { Turret = new BotTarget(new Point(500, 1500), 60) }, Middling with { Aggression = 0.3 }),
            goal => goal.Kind == BotGoalKind.Turret);

    [Fact]
    public void Next_WhatIsOutsideTheCircleOfAZoneAnnounced_IsNoGoal()
    {
        var zone = new BotZone(new Point(500, 500), 3000, FinalRadius: 400, Announced: true);

        var goals = Many(View(foods: [Food(1200, 500, 5)], zone: zone) with { Prize = new Point(500, 1200) });

        Assert.DoesNotContain(goals, goal => goal.Kind is BotGoalKind.Feed or BotGoalKind.Prize);
    }
}
