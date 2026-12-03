using Domain.Game.Rules;

namespace Domain.Game.Tests;

/// <summary>
/// The default formulas give exactly what the rules gave before formulas: the old code is copied here as the reference and compared over a grid of
/// inputs and of options.
/// </summary>
public sealed class FormulaRulesParityTests
{
    private static readonly SnakeRulesOptions[] SnakeOptions =
    [
        new SnakeRulesOptions(),
        new SnakeRulesOptions { ShotCostMass = 3, ShotCostShare = 0.02, MassPerSegment = 2, WidthDoublesAtMass = 50, MaxWidthScale = 3, MaxDeathPellets = 10, BoostTicksPerMass = 17 },
        new SnakeRulesOptions { ShotCostMass = 0, ShotCostShare = 0.1, MassPerSegment = 0.3, WidthDoublesAtMass = 1, MaxWidthScale = 20, MaxDeathPellets = 500, BoostTicksPerMass = 1 },
    ];

    private static readonly MassDamageOptions[] DamageOptions =
    [
        new MassDamageOptions(),
        new MassDamageOptions { BodyShare = 0.1, BodyMinimum = 0, BodyMaxShare = 0.5, HeadShare = 0.3, HeadMinimum = 1, HeadMaxShare = 1, SizeRatioExponent = 1.5, HealPointsPerBodyHit = 7, HealMost = 13 },
        new MassDamageOptions { BodyShare = 0.001, BodyMinimum = 50, BodyMaxShare = 0.001, HeadShare = 1, HeadMinimum = 0, HeadMaxShare = 1, SizeRatioExponent = 0 },
    ];

    private static readonly long[] Masses = [.. Enumerable.Range(0, 2101).Select(mass => (long)mass), 2500, 3999, 4000, 9999, 12345, 89_999, 90_000, 99_999, 100_000, 999_999, 1_000_000];

    private static readonly int[] Sizes = [1, 2, 5, 6, 7, 20, 50, 192, 500, 5000];

    private static readonly long[] DamageMasses = [0, 1, 2, 3, 5, 10, 37, 99, 100, 101, 399, 400, 1000, 2000, 12345, 99_999, 1_000_000];

    [Fact]
    public void ShotCost_IsTodaysNumbers_AtTheKnownPoints()
    {
        var rules = new ShotCostRules(new SnakeRulesOptions());

        Assert.Equal(1, rules.CostPerShot(0));
        Assert.Equal(1, rules.CostPerShot(399));
        Assert.Equal(2, rules.CostPerShot(400));
        Assert.Equal(2, rules.CostPerShot(599));
        Assert.Equal(3, rules.CostPerShot(600));
        Assert.Equal(10, rules.CostPerShot(2000));
        Assert.Equal(1, rules.CostPerShot(-50));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ShotCost_MatchesTheOldCode(int which)
    {
        var options = SnakeOptions[which];
        var rules = new ShotCostRules(options);

        foreach (var mass in Masses) Assert.Equal(OldCostPerShot(options, mass), rules.CostPerShot(mass));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Length_MatchesTheOldCode(int which)
    {
        var options = SnakeOptions[which];
        var rules = new SnakeSizeRules(options);

        foreach (var initialLength in new[] { 1, 6, 31 })
        foreach (var mass in Masses.Where(mass => mass <= 90_000))
            Assert.Equal(OldSize(options, initialLength, mass), rules.Size(initialLength, mass));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Width_MatchesTheOldCode(int which)
    {
        var options = SnakeOptions[which];
        var rules = new SnakeSizeRules(options);

        foreach (var mass in Masses.Append(-3)) Assert.Equal(OldWidthScale(options, mass), rules.WidthScale(mass));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void DeathPellets_MatchTheOldCode_AndStillAddUpToTheMass(int which)
    {
        var options = SnakeOptions[which];
        var rules = new DeathDropRules(options);
        var body = Enumerable.Range(0, 60).Select(index => new Point(index, 0)).ToArray();

        foreach (var mass in Masses.Where(mass => mass <= 5000))
        {
            var plan = rules.Plan(mass, body);
            Assert.Equal(mass <= 0 ? 0 : (int)Math.Min(mass, options.MaxDeathPellets), plan.Count);
            Assert.Equal(Math.Max(0, mass), plan.Sum(pellet => pellet.Value));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void BoostTicksPerMass_MatchTheOldCode(int which)
    {
        var options = SnakeOptions[which];
        var rules = new BoostRules(options);

        foreach (var factor in new[] { 0.0, 0.5, 1.0, 1.15, 1.5, 2.0, 3.3, 4.0, 16.0 })
        {
            var ticksPerMass = (int)Math.Ceiling(options.BoostTicksPerMass * Math.Max(1.0, factor));
            if (ticksPerMass > 1) Assert.Equal(0, rules.Step(true, ticksPerMass - 2, 10, boostLengthFactor: factor).MassSpent);
            Assert.Equal(1, rules.Step(true, ticksPerMass - 1, 10, boostLengthFactor: factor).MassSpent);
            Assert.Equal(ticksPerMass, (int)SnakeRulesFormulas.BoostTicksPerMass.Evaluate(options, new BoostTicksInputs(10, factor)));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void MassLost_MatchesTheOldCode(int which)
    {
        var options = DamageOptions[which];
        var rules = new MassDamageRules(options);

        foreach (var part in new[] { HitPart.Body, HitPart.Head })
        foreach (var shooter in Sizes)
        foreach (var target in Sizes)
        foreach (var mass in DamageMasses)
        foreach (var factor in new[] { 1, 0.5, 0.25, 0, 1.7 })
            Assert.Equal(OldMassLost(options, part, shooter, target, mass, factor), rules.MassLost(part, shooter, target, mass, factor));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void HealAndMend_MatchTheOldCode(int which)
    {
        var options = DamageOptions[which];
        var rules = new MassDamageRules(options);

        foreach (var mass in Masses.Append(-10))
        {
            Assert.Equal(OldMendMass(options, mass), rules.MendMass(mass));
            foreach (var points in new[] { 0, 1, 7, 20, 40, 80, 120.5, 1000 })
                Assert.Equal(OldHealMass(options, points, mass), rules.HealMass(points, mass));
        }
    }

    private static long OldCostPerShot(SnakeRulesOptions options, long mass)
    {
        var share = (long)Math.Floor(Math.Max(0, mass) * options.ShotCostShare + 1e-9);
        return Math.Max(options.ShotCostMass, share);
    }

    private static int OldSize(SnakeRulesOptions options, int initialLength, long mass)
        => (int)Math.Min(int.MaxValue, initialLength + Math.Floor(Math.Max(mass, 0) / options.MassPerSegment));

    private static double OldWidthScale(SnakeRulesOptions options, long mass)
        => Math.Min(options.MaxWidthScale, 1 + Math.Sqrt(Math.Max(mass, 0) / options.WidthDoublesAtMass));

    private static long OldMassLost(MassDamageOptions options, HitPart part, int shooterSize, int targetSize, long mass, double factor)
    {
        var (baseShare, minimum, most) = part == HitPart.Head
            ? (options.HeadShare, options.HeadMinimum, options.HeadMaxShare)
            : (options.BodyShare, options.BodyMinimum, options.BodyMaxShare);
        var share = Math.Min(most, baseShare * Math.Pow((double)shooterSize / targetSize, options.SizeRatioExponent));
        if (mass <= 0) return 0;
        var taken = Math.Max(minimum, share * mass) * factor;
        if (taken <= 0) return 0;
        return Math.Min(mass, Math.Max(1, (long)Math.Round(taken, MidpointRounding.AwayFromZero)));
    }

    private static long OldHealMass(MassDamageOptions options, double points, long mass)
    {
        var bodyHit = Math.Max(options.BodyMinimum, options.BodyShare * Math.Max(mass, 0));
        var healed = (long)Math.Round(points / options.HealPointsPerBodyHit * bodyHit, MidpointRounding.AwayFromZero);
        return Math.Min(healed, options.HealMost);
    }

    private static long OldMendMass(MassDamageOptions options, long mass)
        => (long)Math.Round(Math.Max(options.HeadMinimum, options.HeadShare * Math.Max(mass, 0)), MidpointRounding.AwayFromZero);
}
