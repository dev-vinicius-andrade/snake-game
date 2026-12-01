using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class MassDamageRulesTests
{
    private const int NewSnake = 6;
    private readonly MassDamageRules _rules = new(new MassDamageOptions());

    /// <summary>The size of a snake of this mass in the full room: its segments, or what its mass makes of it once it is at full length.</summary>
    private static int SizeOf(long mass) => NewSnake + (int)mass;

    [Theory]
    [InlineData(HitPart.Body, 0.08)]
    [InlineData(HitPart.Head, 0.25)]
    public void Share_SnakesOfTheSameSize_IsTheBaseShare(HitPart part, double expected)
        => Assert.Equal(expected, _rules.Share(part, 40, 40), 6);

    [Theory]
    [InlineData(HitPart.Body, 0.04)]
    [InlineData(HitPart.Head, 0.125)]
    public void Share_AShooterAQuarterTheSize_TakesHalfTheShare(HitPart part, double expected)
        => Assert.Equal(expected, _rules.Share(part, 6, 24), 6);

    [Theory]
    [InlineData(HitPart.Body, 0.20)]
    [InlineData(HitPart.Head, 0.60)]
    public void Share_AMuchBiggerShooter_IsHeldAtTheMost(HitPart part, double expected)
        => Assert.Equal(expected, _rules.Share(part, 2006, 26), 6);

    [Theory]
    [InlineData(20, 3, 10)]
    [InlineData(200, 16, 50)]
    [InlineData(2000, 160, 500)]
    public void MassLost_SnakesOfTheSameSize_BodyAndHeadTakeTheirShareOrTheirMinimum(long mass, long body, long head)
    {
        Assert.Equal(body, _rules.MassLost(HitPart.Body, SizeOf(mass), SizeOf(mass), mass));
        Assert.Equal(head, _rules.MassLost(HitPart.Head, SizeOf(mass), SizeOf(mass), mass));
    }

    [Fact]
    public void MassLost_ANewSnakeShootsOneOf2000_TakesLittle_TheHeadAboutThreeTimesTheBody()
    {
        Assert.Equal(9, _rules.MassLost(HitPart.Body, NewSnake, SizeOf(2000), 2000));
        Assert.Equal(27, _rules.MassLost(HitPart.Head, NewSnake, SizeOf(2000), 2000));
    }

    [Fact]
    public void MassLost_OneOf2000ShootsOneOf20_TakesTheMostShare_NeverLessThanTheMinimum()
    {
        Assert.Equal(4, _rules.MassLost(HitPart.Body, SizeOf(2000), SizeOf(20), 20));
        Assert.Equal(12, _rules.MassLost(HitPart.Head, SizeOf(2000), SizeOf(20), 20));
    }

    [Fact]
    public void MassLost_AMuchSmallerShooter_StillTakesTheMinimum()
    {
        Assert.Equal(3, _rules.MassLost(HitPart.Body, NewSnake, SizeOf(100), 100));
        Assert.Equal(10, _rules.MassLost(HitPart.Head, NewSnake, SizeOf(100), 100));
    }

    [Theory]
    [InlineData(HitPart.Body, 2)]
    [InlineData(HitPart.Head, 9)]
    public void MassLost_TheMinimumIsMoreThanTheMassLeft_TakesWhatIsLeft_AndKills(HitPart part, long mass)
    {
        Assert.Equal(mass, _rules.MassLost(part, SizeOf(mass), SizeOf(mass), mass));
        Assert.True(_rules.Kills(part, SizeOf(mass), SizeOf(mass), mass));
    }

    [Fact]
    public void Kills_AHitThatTakesExactlyTheMassLeft_Kills()
    {
        Assert.Equal(10, _rules.MassLost(HitPart.Head, SizeOf(10), SizeOf(10), 10));
        Assert.True(_rules.Kills(HitPart.Head, SizeOf(10), SizeOf(10), 10));
    }

    [Fact]
    public void Kills_AHitThatLeavesSomeMass_DoesNotKill()
    {
        Assert.False(_rules.Kills(HitPart.Body, SizeOf(4), SizeOf(4), 4));
        Assert.False(_rules.Kills(HitPart.Head, SizeOf(11), SizeOf(11), 11));
    }

    [Theory]
    [InlineData(HitPart.Body)]
    [InlineData(HitPart.Head)]
    public void Kills_ASnakeWithNoMass_DiesOfAnyHit_AndLosesNothing(HitPart part)
    {
        Assert.Equal(0, _rules.MassLost(part, 1, 10_000, 0));
        Assert.True(_rules.Kills(part, 1, 10_000, 0));
        Assert.True(_rules.Kills(part, 1, 10_000, 0, factor: 0.2));
    }

    [Fact]
    public void MassLost_ADamageFactor_MultipliesBodyAndHeadAlike()
    {
        Assert.Equal(12, _rules.MassLost(HitPart.Body, SizeOf(200), SizeOf(200), 200, factor: 0.75));
        Assert.Equal(38, _rules.MassLost(HitPart.Head, SizeOf(200), SizeOf(200), 200, factor: 0.75));
    }

    [Fact]
    public void MassLost_ADamageFactor_AlsoLowersTheMinimum_SoArmorCanSaveASmallSnake()
    {
        Assert.Equal(2, _rules.MassLost(HitPart.Body, SizeOf(20), SizeOf(20), 20, factor: 0.5));
        Assert.Equal(5, _rules.MassLost(HitPart.Head, SizeOf(9), SizeOf(9), 9, factor: 0.5));
        Assert.False(_rules.Kills(HitPart.Head, SizeOf(9), SizeOf(9), 9, factor: 0.5));
    }

    [Fact]
    public void MassLost_ATinyFactor_StillTakesOne_WhileThereIsMass()
        => Assert.Equal(1, _rules.MassLost(HitPart.Body, NewSnake, SizeOf(2000), 2000, factor: 0.01));

    [Fact]
    public void MassLost_AFactorOfNothing_TakesNothing()
        => Assert.Equal(0, _rules.MassLost(HitPart.Head, 40, 40, 100, factor: 0));

    [Fact]
    public void MassLost_HeadAgainstBody_IsAboutThreeTimes_BetweenSnakesOfTheSameSize()
    {
        var body = _rules.MassLost(HitPart.Body, SizeOf(1000), SizeOf(1000), 1000);
        var head = _rules.MassLost(HitPart.Head, SizeOf(1000), SizeOf(1000), 1000);

        Assert.Equal(80, body);
        Assert.Equal(250, head);
    }

    [Fact]
    public void MassLost_AFatSnakeAtFullLengthThatKeepsEating_LosesASmallerShareOfItsMass()
    {
        var sizes = new SnakeSizeRules(new SnakeRulesOptions());
        var thinner = sizes.SizeOf(NewSnake, 192, 1000);
        var fatter = sizes.SizeOf(NewSnake, 192, 2000);

        var shareOfThinner = _rules.MassLost(HitPart.Body, 206, thinner, 1000) / 1000.0;
        var shareOfFatter = _rules.MassLost(HitPart.Body, 206, fatter, 2000) / 2000.0;

        Assert.Equal(1006, thinner);
        Assert.Equal(2006, fatter);
        Assert.True(shareOfFatter < shareOfThinner);
    }

    [Theory]
    [InlineData(HitPart.Body, 20, 7)]
    [InlineData(HitPart.Head, 20, 2)]
    [InlineData(HitPart.Body, 200, 24)]
    [InlineData(HitPart.Head, 200, 7)]
    [InlineData(HitPart.Body, 2000, 34)]
    [InlineData(HitPart.Head, 2000, 10)]
    public void ShotsToKill_SnakesOfTheSameSize_TheHeadIsThreeTimesQuicker(HitPart part, long mass, int expected)
        => Assert.Equal(expected, ShotsToKill(part, mass, mass));

    [Theory]
    [InlineData(HitPart.Body, 7)]
    [InlineData(HitPart.Head, 2)]
    public void ShotsToKill_OneOf2000ShootingOneOf20_IsNeverOneShot(HitPart part, int expected)
        => Assert.Equal(expected, ShotsToKill(part, 2000, 20));

    [Theory]
    [InlineData(HitPart.Body, 381)]
    [InlineData(HitPart.Head, 120)]
    public void ShotsToKill_ANewSnakeShootingOneOf2000_TakesHundreds(HitPart part, int expected)
        => Assert.Equal(expected, ShotsToKill(part, 0, 2000));

    private int ShotsToKill(HitPart part, long shooterMass, long targetMass)
    {
        var mass = targetMass;
        for (var shots = 1; shots < 10_000; shots++)
        {
            if (_rules.Kills(part, SizeOf(shooterMass), SizeOf(mass), mass)) return shots;
            mass -= _rules.MassLost(part, SizeOf(shooterMass), SizeOf(mass), mass);
        }
        return int.MaxValue;
    }

    [Theory]
    [InlineData(3, 0.15)]
    [InlineData(6, 0.3)]
    [InlineData(0, 0)]
    public void RegenerationPerSecond_IsAFlatLittleMassForEachPoint(double points, double expected)
        => Assert.Equal(expected, _rules.RegenerationPerSecond(points), 6);

    [Theory]
    [InlineData(60, 0, 5)]
    [InlineData(60, 20, 5)]
    [InlineData(60, 200, 24)]
    [InlineData(40, 200, 16)]
    [InlineData(0, 200, 0)]
    public void HealMass_GivesBackWhatAHitOnTheBodyByASnakeOfItsSizeTakes_ForEach40Points(double points, long mass, long expected)
        => Assert.Equal(expected, _rules.HealMass(points, mass));

    [Theory]
    [InlineData(0, 10)]
    [InlineData(20, 10)]
    [InlineData(200, 50)]
    [InlineData(2000, 500)]
    public void MendMass_GivesBackWhatAHitOnTheHeadByASnakeOfItsSizeTakes(long mass, long expected)
        => Assert.Equal(expected, _rules.MendMass(mass));

    [Fact]
    public void MassLost_ASizeUnderOne_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _rules.MassLost(HitPart.Body, 0, 10, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => _rules.MassLost(HitPart.Body, 10, 0, 10));
    }

    [Fact]
    public void MassLost_ANegativeFactor_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => _rules.MassLost(HitPart.Body, 10, 10, 10, factor: -0.1));

    [Theory]
    [InlineData(60, 2000)]
    [InlineData(500, 200)]
    [InlineData(60, 100_000)]
    public void HealMass_IsNeverMoreThanTheMostAHealGives_SoABigSnakeDoesNotGrowByHealing(double points, long mass)
        => Assert.Equal(new MassDamageOptions().HealMost, _rules.HealMass(points, mass));

    [Fact]
    public void HealMass_BelowTheMost_IsNotCut()
        => Assert.True(_rules.HealMass(60, 200) < new MassDamageOptions().HealMost);

    [Fact]
    public void HealMass_NegativePoints_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => _rules.HealMass(-1, 10));

    public static TheoryData<MassDamageOptions> InvalidOptions => new()
    {
        new MassDamageOptions { BodyShare = 0 },
        new MassDamageOptions { BodyShare = 1.5, BodyMaxShare = 1 },
        new MassDamageOptions { BodyMaxShare = 0.05 },
        new MassDamageOptions { BodyMaxShare = 1.1 },
        new MassDamageOptions { BodyMinimum = -1 },
        new MassDamageOptions { HeadShare = 0 },
        new MassDamageOptions { HeadMaxShare = 0.2 },
        new MassDamageOptions { HeadMaxShare = 2 },
        new MassDamageOptions { HeadMinimum = -1 },
        new MassDamageOptions { SizeRatioExponent = -0.5 },
        new MassDamageOptions { RegenerationMassPerPoint = -0.1 },
        new MassDamageOptions { HealPointsPerBodyHit = 0 },
    };

    [Theory]
    [MemberData(nameof(InvalidOptions))]
    public void Constructor_OptionsThatCannotWork_Throws(MassDamageOptions options)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new MassDamageRules(options));

    [Fact]
    public void Constructor_AHeadThatAlwaysKills_IsAccepted()
        => Assert.True(new MassDamageRules(new MassDamageOptions { HeadShare = 1, HeadMaxShare = 1 }).Kills(HitPart.Head, 10, 10, 500));
}
