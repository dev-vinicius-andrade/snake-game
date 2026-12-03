using System.Text.Json;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Domain.Game.Tests;

public sealed class LiveSettingsTests
{
    private readonly LiveSettings<SnakeRulesOptions> _snakeRules = new(new SnakeRulesOptions());
    private readonly LiveSettings<MassDamageOptions> _massDamage = new(new MassDamageOptions());

    [Fact]
    public void Reconfigure_SwapsWhatCurrentGives()
    {
        var next = new SnakeRulesOptions { ShotCostMass = 7 };

        _snakeRules.Reconfigure(next);

        Assert.Same(next, _snakeRules.Current);
    }

    [Fact]
    public void Reconfigure_RefusesOptionsThatDoNotHold_AndKeepsTheOld()
    {
        var before = _snakeRules.Current;

        Assert.ThrowsAny<ArgumentException>(() => _snakeRules.Reconfigure(new SnakeRulesOptions { ShotCostMass = 0, ShotCostShare = 0 }));

        Assert.Same(before, _snakeRules.Current);
    }

    [Fact]
    public void ShotCostRules_GivesTheNewCostRightAfterReconfigure()
    {
        var rules = new ShotCostRules(_snakeRules);
        Assert.Equal(1, rules.CostPerShot(100));

        _snakeRules.Reconfigure(new SnakeRulesOptions { ShotCostMass = 3 });

        Assert.Equal(3, rules.CostPerShot(100));
        Assert.Equal(2, rules.ShotsPaidBy(7, 5));
    }

    [Fact]
    public void MassDamageRules_GivesTheNewDamageRightAfterReconfigure()
    {
        var rules = new MassDamageRules(_massDamage);
        Assert.Equal(8, rules.MassLost(HitPart.Body, 10, 10, 100));

        _massDamage.Reconfigure(new MassDamageOptions { BodyShare = 0.1 });

        Assert.Equal(10, rules.MassLost(HitPart.Body, 10, 10, 100));
    }

    [Fact]
    public void TheOtherSnakeRules_FollowAReconfigure()
    {
        var boost = new BoostRules(_snakeRules);
        var heading = new HeadingRules(_snakeRules);
        var cooldown = new ShotCooldownRules(_snakeRules);
        var size = new SnakeSizeRules(_snakeRules);
        var drops = new DeathDropRules(_snakeRules);
        var tick = TimeSpan.FromMilliseconds(1000.0 / 60);

        _snakeRules.Reconfigure(new SnakeRulesOptions
        {
            BoostSpeedMultiplier = 2.5, TurnRateDegreesPerSecond = 720, ShotCooldownMilliseconds = 500, MaxLength = 50, MaxDeathPellets = 2
        });

        Assert.Equal(2.5, boost.Step(true, 0, 10).SpeedMultiplier);
        Assert.Equal(720 * Math.PI / 180 * tick.TotalSeconds, heading.MaxTurn(tick), 12);
        Assert.Equal(30, cooldown.CooldownTicks(tick));
        Assert.Equal(50, size.FullLength(3));
        Assert.Equal(2, drops.Plan(10, [new Point(0, 0), new Point(1, 0)]).Count);
    }

    [Fact]
    public void ADefaultConfig_GivesTodaysNumbers()
    {
        var config = new GameplayConfig();
        _snakeRules.Reconfigure(config.SnakeRules);
        _massDamage.Reconfigure(config.MassDamage);
        var tick = TimeSpan.FromMilliseconds(1000.0 / 60);

        Assert.Equal(1, new ShotCostRules(_snakeRules).CostPerShot(399));
        Assert.Equal(10, new ShotCostRules(_snakeRules).CostPerShot(2000));
        Assert.Equal(1.8, new BoostRules(_snakeRules).Step(true, 0, 10).SpeedMultiplier);
        Assert.Equal(new BoostResult(true, 0, 1, 1.8), new BoostRules(_snakeRules).Step(true, 29, 10));
        Assert.Equal(15, new ShotCooldownRules(_snakeRules).CooldownTicks(tick));
        Assert.Equal(360 * Math.PI / 180 * tick.TotalSeconds, new HeadingRules(_snakeRules).MaxTurn(tick), 12);
        Assert.Equal(192, new SnakeSizeRules(_snakeRules).FullLength(3));
        Assert.Equal(2, new SnakeSizeRules(_snakeRules).WidthScale(100));
        Assert.Equal(8, new MassDamageRules(_massDamage).MassLost(HitPart.Body, 10, 10, 100));
        Assert.Equal(25, new MassDamageRules(_massDamage).MassLost(HitPart.Head, 10, 10, 100));
        Assert.Equal(3, new SnakeRulesOptions().SpawnProtectionSeconds);
        Assert.Equal(900, config.SnakeRules.ShotRange);
    }

    [Fact]
    public void AConfigWrittenBeforeTheRules_ReadsWithTheDefaults()
    {
        var config = JsonSerializer.Deserialize<GameplayConfig>("""{ "perks": { "enabled": true }, "prize": {} }""", GameplayConfig.Json)!;

        Assert.Equal(new SnakeRulesOptions(), config.SnakeRules);
        Assert.Equal(new MassDamageOptions(), config.MassDamage);
        config.EnsureValid();
    }

    [Fact]
    public void GameplayConfig_EnsureValid_ChecksTheRules()
    {
        Assert.ThrowsAny<ArgumentException>(new GameplayConfig { SnakeRules = new SnakeRulesOptions { MaxLength = 1 } }.EnsureValid);
        Assert.ThrowsAny<ArgumentException>(new GameplayConfig { MassDamage = new MassDamageOptions { HealMost = 0 } }.EnsureValid);
    }
}
