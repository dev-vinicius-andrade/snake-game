using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class BotAimTests
{
    private static readonly BotSkill Sharp = new(Lookahead: 250, SenseRadius: 600, Aggression: 1, ReactionMilliseconds: 100, Aim: 1);
    private static readonly BotSkill Clumsy = Sharp with { Aim = 0 };
    private readonly BotAim _aim = new(new BotOptions { MaxAimErrorDegrees = 8 });

    private static BotView View() => new(new Point(500, 500), 0, 20, 15, 2000, 2000, [], [], []) { ShotRange = 900 };

    /// <summary>A snake 400 ahead going down the screen: a shot gets there in 0.89 s, when it is 200 further on.</summary>
    private static readonly BotRival Crossing = new(Guid.NewGuid(), new Point(900, 500), Math.PI / 2, 20, 15);

    private static double Degrees(double radians) => radians * 180 / Math.PI;

    [Fact]
    public void Error_OfTheClumsiest_IsTheMost_AtHalfTheRange()
        => Assert.Equal(8, Degrees(_aim.Error(Clumsy, 450, 900, 0)), 9);

    [Fact]
    public void Error_ShrinksWithSkill_ToAboutASeventh()
    {
        Assert.Equal(1.2, Degrees(_aim.Error(Sharp, 450, 900, 0)), 9);
        Assert.True(_aim.Error(Sharp with { Aim = 0.5 }, 450, 900, 0) < _aim.Error(Clumsy, 450, 900, 0));
    }

    [Fact]
    public void Error_GrowsWithTheDistance()
        => Assert.True(_aim.Error(Sharp, 800, 900, 0) > 1.5 * _aim.Error(Sharp, 200, 900, 0));

    [Fact]
    public void Error_GrowsWithHowFastTheTargetTurns()
        => Assert.Equal(2 * _aim.Error(Sharp, 450, 900, 0), _aim.Error(Sharp, 450, 900, Math.PI), 9);

    [Fact]
    public void AngleAt_TheSharpestAim_LeadsAMovingHeadByAboutTheRightAmount()
    {
        var angles = Enumerable.Range(1, 400).Select(seed =>
        {
            var dice = new BotDice((ulong)seed);
            return _aim.AngleAt(View(), Crossing, 0, Sharp, ref dice);
        }).ToArray();

        Assert.InRange(Degrees(angles.Average()), Degrees(Math.Atan2(200, 400)) - 0.5, Degrees(Math.Atan2(200, 400)) + 0.5);
        Assert.InRange(angles.Max() - angles.Min(), 0.01, 0.15);
    }

    [Fact]
    public void AngleAt_AClumsyAim_LeadsTooLittle_AndIsOffByMore()
    {
        var angles = Enumerable.Range(1, 400).Select(seed =>
        {
            var dice = new BotDice((ulong)seed);
            return _aim.AngleAt(View(), Crossing, 0, Clumsy, ref dice);
        }).ToArray();

        // It leads by 0.4 of the right amount on average: 80 of the 200.
        Assert.InRange(Degrees(angles.Average()), Degrees(Math.Atan2(80, 400)) - 1.5, Degrees(Math.Atan2(80, 400)) + 1.5);
        Assert.True(angles.Max() - angles.Min() > 0.3);
    }

    [Fact]
    public void AngleAt_ABoostingSnake_IsLedFarther()
    {
        var dice = new BotDice(1);
        var calm = _aim.AngleAt(View(), Crossing, 0, Sharp, ref dice);
        dice = new BotDice(1);
        var boosting = _aim.AngleAt(View(), Crossing with { Boosting = true }, 0, Sharp, ref dice);

        Assert.True(boosting > calm + 0.2);
    }

    [Fact]
    public void AngleAt_ABoostingSnake_IsLedByTheBoostSpeedInForce()
    {
        var dice = new BotDice(1);
        var usual = _aim.AngleAt(View(), Crossing with { Boosting = true }, 0, Sharp, ref dice);
        dice = new BotDice(1);
        var faster = _aim.AngleAt(View() with { BoostSpeed = 3 }, Crossing with { Boosting = true }, 0, Sharp, ref dice);

        Assert.True(faster > usual + 0.1);
    }
}
