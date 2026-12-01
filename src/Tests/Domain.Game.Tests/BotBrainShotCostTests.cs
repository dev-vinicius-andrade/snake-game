using Domain.Game.Rules;

namespace Domain.Game.Tests;

/// <summary>A bot knows what a pull of its trigger costs it (<see cref="ShotCostRules"/>) and keeps its mass honest against it; and a boost trail is no bait.</summary>
public sealed class BotBrainShotCostTests
{
    private static readonly BotSkill Sharp = new(Lookahead: 250, SenseRadius: 600, Aggression: 1, ReactionMilliseconds: 100, Aim: 1, Composure: 1);
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly BotGoal Wandering = new(BotGoalKind.Wander, default, Now.AddHours(1));
    private readonly BotBrain _brain = new(new BotOptions
    {
        ShotChance = 1, HeadShotEagerness = 1, MinScoreToShoot = 6, MinScoreForObjectives = 25, SlipChance = 0, MaxAimErrorDegrees = 0, SteeringNoiseDegrees = 0
    });

    private static BotView View(long score, long shotCost, BotThreat[] snakes, BotFood[]? foods = null, BotTarget? vault = null)
        => new(new Point(500, 500), 0, score, Width: 15, RoomWidth: 2000, RoomHeight: 2000, foods ?? [], snakes, [], null)
        {
            Now = Now,
            ShotCost = shotCost,
            Vault = vault,
            Rivals = snakes.Where(threat => threat.Part == BotSnakePart.Head)
                .Select((threat, index) => new BotRival(new Guid(index + 1, 0, 0, new byte[8]), threat.At, 0, 20, 15)).ToArray()
        };

    private static BotThreat Body(double x) => new(new Point(x, 500), 15);
    private static BotThreat Head(double x) => new(new Point(x, 500), 15, BotSnakePart.Head);

    private BotDecision Decide(BotView view, BotGoal? goal = null)
    {
        var dice = new BotDice(1);
        return _brain.Think(view, Sharp, BotMemory.Fresh(0) with { Goal = goal ?? Wandering }, ref dice).Decision;
    }

    [Fact]
    public void ShotCost_TheCheapestShot_LeavesTheOldThresholdsAsTheyWere()
    {
        Assert.Equal(12, View(12, 1, []).MassToSpend);
        Assert.True(Decide(View(12, 1, [Body(850)])).Shoot);
        Assert.False(Decide(View(11, 1, [Body(850)])).Shoot);
    }

    [Theory]
    [InlineData(12, 1, true)]
    [InlineData(12, 9, false)]
    [InlineData(14, 9, false)]
    [InlineData(20, 9, true)]
    [InlineData(2000, 90, true)]
    public void ShotCost_ADearPull_RaisesWhatABotKeepsBeforeItShootsAtABody(long score, long cost, bool shoots)
        => Assert.Equal(shoots, Decide(View(score, cost, [Body(850)])).Shoot);

    [Theory]
    [InlineData(6, 1, true)]
    [InlineData(6, 2, false)]
    [InlineData(10, 4, true)]
    [InlineData(10, 6, false)]
    public void ShotCost_AtAHead_ABotThatCannotSpareTheMassOfThePullHoldsFire(long score, long cost, bool shoots)
        => Assert.Equal(shoots, Decide(View(score, cost, [Head(850)])).Shoot);

    [Fact]
    public void ShotCost_ABotThatCannotPayForAPull_NeverLinesAShotUp()
    {
        var decision = Decide(View(score: 8, shotCost: 9, [Head(850)]));

        Assert.False(decision.ShotLinedUp);
        Assert.False(decision.Shoot);
    }

    [Fact]
    public void ShotCost_AtTheVault_ADearPullRaisesWhatItKeepsToo()
    {
        var brain = new BotBrain(new BotOptions { ObjectiveShotChance = 1, SlipChance = 0, MaxAimErrorDegrees = 0, MinScoreForObjectives = 25 });
        var set = new BotGoal(BotGoalKind.Vault, new Point(750, 500), Now.AddHours(1), Bias: 1);
        var vault = new BotTarget(set.Target, 60);

        BotDecision Think(long cost)
        {
            var dice = new BotDice(1);
            return brain.Think(View(13, cost, [], vault: vault), Sharp, BotMemory.Fresh(0) with { Goal = set }, ref dice).Decision;
        }

        Assert.True(Think(1).Shoot);
        Assert.False(Think(3).Shoot);
    }

    [Fact]
    public void ShotCost_ABigBotWithATripleShot_StillShoots_ItsMassIsFarAboveWhatTheVolleyTakes()
    {
        // Mass 2000, three shots at 10 each: 30 a pull. It keeps 6 and 29 more, and has 2000.
        Assert.True(Decide(View(2000, 30, [Body(850)])).Shoot);
    }

    [Fact]
    public void BoostTrail_FoodRightBehindATail_IsNoBait_TheBotKeepsOutOfTheBodyItWouldReachFirst()
    {
        // A snake lies along the way, tail toward the bot; what its boost dropped lies just behind the tail, where the bot would arrive.
        var body = new[] { Body(700), Body(715), Body(730), Body(745), Body(760) };
        var trail = new BotFood(new Point(688, 500), 1);

        var toTheTrail = Decide(View(30, 1, body, [trail]), new BotGoal(BotGoalKind.Feed, trail.At, Now.AddHours(1)));
        var control = Decide(View(30, 1, [], [trail]), new BotGoal(BotGoalKind.Feed, trail.At, Now.AddHours(1)));

        Assert.Equal(0, control.Angle, 9);
        Assert.NotEqual(0, toTheTrail.Angle, 3);
        Assert.False(Math.Abs(toTheTrail.Angle) < 0.05, "it steers straight at the tail of a snake for a pellet");
    }
}
