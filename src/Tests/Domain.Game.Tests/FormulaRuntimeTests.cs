using Domain.Game.Rules;
using Domain.Game.Settings;
using Domain.Game.Settings.Formulas;

namespace Domain.Game.Tests;

/// <summary>How the rules run their formulas: a change applies on the next call, a bad result falls back to the default, results stay in range.</summary>
public sealed class FormulaRuntimeTests
{
    [Fact]
    public void AChangedFormula_ChangesTheRuleOnTheNextCall()
    {
        var settings = new LiveSettings<SnakeRulesOptions>(new SnakeRulesOptions());
        var shots = new ShotCostRules(settings);
        var sizes = new SnakeSizeRules(settings);
        var drops = new DeathDropRules(settings);
        var boost = new BoostRules(settings);
        Assert.Equal(1, shots.CostPerShot(100));

        settings.Reconfigure(settings.Current with
        {
            ShotCostFormula = "7", LengthFormula = "initialLength + mass", WidthFormula = "2.5", DeathPelletsFormula = "3", BoostTicksPerMassFormula = "5"
        });

        Assert.Equal(7, shots.CostPerShot(100));
        Assert.Equal(106, sizes.Size(6, 100));
        Assert.Equal(2.5, sizes.WidthScale(100));
        Assert.Equal(3, drops.Plan(100, [new Point(0, 0)]).Count);
        Assert.Equal(1, boost.Step(true, 4, 10).MassSpent);
        Assert.Equal(0, boost.Step(true, 3, 10).MassSpent);
    }

    [Fact]
    public void AChangedDamageFormula_ChangesTheRuleOnTheNextCall()
    {
        var settings = new LiveSettings<MassDamageOptions>(new MassDamageOptions());
        var rules = new MassDamageRules(settings);
        Assert.Equal(8, rules.MassLost(HitPart.Body, 10, 10, 100));

        settings.Reconfigure(settings.Current with { BodyDamageFormula = "mass / 2", HeadDamageFormula = "mass", HealFormula = "min(1e9, bodyHit + points)" });

        Assert.Equal(50, rules.MassLost(HitPart.Body, 10, 10, 100));
        Assert.Equal(25, rules.MassLost(HitPart.Body, 10, 10, 100, factor: 0.5));
        Assert.True(rules.Kills(HitPart.Head, 1, 10, 100));
        Assert.Equal(100, rules.MendMass(100));
        Assert.Equal(53, rules.HealMass(3, 100));
    }

    [Fact]
    public void TheRulesKeepTheirInvariants_WhateverTheFormulaSays()
    {
        var rules = new MassDamageRules(new MassDamageOptions { BodyDamageFormula = "0.01", HeadDamageFormula = "1000000000" });

        Assert.Equal(1, rules.MassLost(HitPart.Body, 10, 10, 100));
        Assert.Equal(100, rules.MassLost(HitPart.Head, 10, 10, 100));
        Assert.Equal(0, rules.MassLost(HitPart.Head, 10, 10, 0));
        Assert.Equal(0, rules.MassLost(HitPart.Head, 10, 10, 100, factor: 0));

        var drops = new DeathDropRules(new SnakeRulesOptions { DeathPelletsFormula = "10000" }).Plan(7, [new Point(0, 0), new Point(1, 0)]);
        Assert.Equal(7, drops.Count);
        Assert.Equal(7, drops.Sum(pellet => pellet.Value));
    }

    [Theory]
    [InlineData("mass / 0 * 0")]
    [InlineData("sqrt(-1)")]
    [InlineData("1 / (mass - mass)")]
    [InlineData("log(mass - mass)")]
    public void ANanOrInfiniteResult_FallsBackToTheDefaultFormula(string text)
    {
        // Such a formula fails the sample grid, so a settings record holding it is refused (and never reaches a rule); the run-time fallback is the net
        // for the points the grid does not look at, run here the way the rule runs it.
        var options = new SnakeRulesOptions { ShotCostFormula = text };
        Assert.ThrowsAny<ArgumentException>(options.EnsureValid);
        var reference = new ShotCostRules(new SnakeRulesOptions());

        foreach (var mass in new long[] { 0, 1, 399, 400, 2000, 50_000 })
            Assert.Equal(reference.CostPerShot(mass), (long)SnakeRulesFormulas.ShotCost.Evaluate(options, new ShotCostInputs(mass)));
    }

    [Fact]
    public void ANanOffTheGrid_FallsBackToTheDefault_ForARecordThatPassedTheGrid()
    {
        // Not a number only at mass 7, which the grid does not take: accepted, and the default answers there.
        var options = new SnakeRulesOptions { ShotCostFormula = "if(mass == 7, sqrt(-1), 3)" };
        options.EnsureValid();
        var rules = new ShotCostRules(options);

        Assert.Equal(3, rules.CostPerShot(8));
        Assert.Equal(new ShotCostRules(new SnakeRulesOptions()).CostPerShot(7), rules.CostPerShot(7));
    }

    [Fact]
    public void ANanDamage_FallsBackToTheDefault()
    {
        var options = new MassDamageOptions { BodyDamageFormula = "sqrt(shooterSize - 1000)" };
        Assert.ThrowsAny<ArgumentException>(options.EnsureValid);
        var reference = new MassDamageOptions();

        Assert.Equal(MassDamageFormulas.BodyDamage.Evaluate(reference, new DamageInputs(400, 20, 30)),
            MassDamageFormulas.BodyDamage.Evaluate(options, new DamageInputs(400, 20, 30)));
    }

    [Theory]
    [InlineData("-5", 0)]
    [InlineData("1e9", 1_000_000)]
    [InlineData("2.5", 3)]
    [InlineData("2.4", 2)]
    public void TheResult_IsKeptInRange_ThenRounded(string text, long expected)
        => Assert.Equal(expected, (long)SnakeRulesFormulas.ShotCost.Evaluate(new SnakeRulesOptions { ShotCostFormula = text }, new ShotCostInputs(100)));

    [Theory]
    [InlineData("-5")]
    [InlineData("1e9")]
    public void AResultOutOfRangeOnTheGrid_IsRefused(string text)
        => Assert.Equal(nameof(SnakeRulesOptions.ShotCostFormula),
            Assert.ThrowsAny<ArgumentException>(new SnakeRulesOptions { ShotCostFormula = text }.EnsureValid).ParamName);

    [Fact]
    public void OtherResults_AreKeptInTheirRanges()
    {
        Assert.Equal(1, SnakeRulesFormulas.Length.Evaluate(new SnakeRulesOptions { LengthFormula = "0.4" }, new LengthInputs(6, 100)));
        Assert.Equal(1_000_000, SnakeRulesFormulas.Length.Evaluate(new SnakeRulesOptions { LengthFormula = "1e12" }, new LengthInputs(6, 100)));
        Assert.Equal(100, SnakeRulesFormulas.Width.Evaluate(new SnakeRulesOptions { WidthFormula = "1000" }, new WidthInputs(100)));
        Assert.Equal(1.25, new SnakeSizeRules(new SnakeRulesOptions { WidthFormula = "1.25" }).WidthScale(100));
        Assert.Equal(0, MassDamageFormulas.Heal.Evaluate(new MassDamageOptions { HealFormula = "-1" }, new HealInputs(40, 100, 8)));
    }

    [Fact]
    public void Inputs_AreKeptInTheirRangesBeforeTheFormulaRuns()
    {
        var options = new SnakeRulesOptions { ShotCostFormula = "mass" };

        Assert.Equal(0, SnakeRulesFormulas.ShotCost.Evaluate(options, new ShotCostInputs(-5)));
        Assert.Equal(1_000_000, SnakeRulesFormulas.ShotCost.Evaluate(options, new ShotCostInputs(5e6)));
        Assert.Equal(0, SnakeRulesFormulas.ShotCost.Evaluate(options, new ShotCostInputs(double.NaN)));
        Assert.Equal(16, SnakeRulesFormulas.BoostTicksPerMass.Evaluate(new SnakeRulesOptions { BoostTicksPerMassFormula = "boostLengthFactor" }, new BoostTicksInputs(1, 100)));
    }

    [Fact]
    public void ATextThatDoesNotParse_RunsTheDefault()
    {
        var options = new SnakeRulesOptions { ShotCostFormula = "mass +" };

        Assert.Equal(2, (long)SnakeRulesFormulas.ShotCost.Evaluate(options, new ShotCostInputs(400)));
        Assert.Equal(2, (long)SnakeRulesFormulas.ShotCost.Evaluate(options with { ShotCostFormula = null! }, new ShotCostInputs(400)));
    }

    /// <summary>Texts tried in a calculator can empty the cache; the formula the game runs is kept apart, so a tick never parses it again.</summary>
    [Fact]
    public void RunningAChangedFormula_AfterTheCacheEmptied_AllocatesNothing()
    {
        var shots = new ShotCostRules(new SnakeRulesOptions { ShotCostFormula = "max(1, floor(mass * 0.01))" });
        var sum = Run(1_000);
        for (var index = 0; index < FormulaCache.Most + 10; index++) FormulaCache.Get("tests.flood", $"x + {index}", ["x"]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        sum += Run(1_000);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(20, shots.CostPerShot(2000));
        Assert.True(sum > 0);

        long Run(int times)
        {
            long total = 0;
            for (var index = 0; index < times; index++) total += shots.CostPerShot(index);
            return total;
        }
    }

    /// <summary>A first round warms up the runtime (tiered compilation allocates once); the measured round then allocates nothing.</summary>
    [Fact]
    public void RunningTheRules_AllocatesNothing()
    {
        var snake = new LiveSettings<SnakeRulesOptions>(new SnakeRulesOptions());
        var damage = new LiveSettings<MassDamageOptions>(new MassDamageOptions());
        var shots = new ShotCostRules(snake);
        var sizes = new SnakeSizeRules(snake);
        var boost = new BoostRules(snake);
        var hits = new MassDamageRules(damage);
        var sum = Run(20_000);

        var before = GC.GetAllocatedBytesForCurrentThread();
        sum += Run(20_000);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.True(sum > 0);

        long Run(int times)
        {
            long total = 0;
            for (var index = 0; index < times; index++)
            {
                total += shots.CostPerShot(index);
                total += sizes.Size(6, index);
                total += (long)sizes.WidthScale(index);
                total += boost.Step(true, 3, 10, 0, 1.5).BoostTicks;
                total += hits.MassLost(HitPart.Body, 20, 30, index + 1);
                total += hits.HealMass(40, index);
                total += hits.MendMass(index);
            }
            return total;
        }
    }
}
