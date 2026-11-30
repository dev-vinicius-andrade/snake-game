using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

/// <summary>Power-ups: which are on at a moment, what giving one more does, and what they add to the perk effects.</summary>
public sealed class PowerUpRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static ActivePowerUp On(string effect, double amount, double secondsLeft) => new(effect, amount, Now.AddSeconds(secondsLeft));

    [Fact]
    public void Give_AddsOneThatWearsOffAfterItsSeconds()
    {
        var given = PowerUpRules.Give([], "Magnet", 100, 15, Now);

        Assert.Equal([new ActivePowerUp("Magnet", 100, Now.AddSeconds(15))], given);
    }

    [Fact]
    public void Give_TheSameEffectAgain_StartsItsTimeOver_InsteadOfStacking()
    {
        var given = PowerUpRules.Give([On("Magnet", 100, 3)], "Magnet", 150, 10, Now);

        Assert.Equal([new ActivePowerUp("Magnet", 150, Now.AddSeconds(10))], given);
    }

    [Fact]
    public void Give_AnotherEffect_IsKeptAlongside()
    {
        var given = PowerUpRules.Give([On("Magnet", 100, 3)], "Armor", 0.5, 10, Now);

        Assert.Equal([On("Magnet", 100, 3), new ActivePowerUp("Armor", 0.5, Now.AddSeconds(10))], given);
    }

    [Fact]
    public void Give_DropsTheOnesThatAreOver()
    {
        var given = PowerUpRules.Give([On("Magnet", 100, -1), On("Armor", 0.2, 0)], "ShotSpeed", 1, 5, Now);

        Assert.Equal(["ShotSpeed"], given.Select(powerUp => powerUp.Effect));
    }

    [Fact]
    public void Give_KnowsTheEffectWhateverItsCase_AndKeepsItsOwnName()
    {
        var given = PowerUpRules.Give([On("Magnet", 100, 3)], "magnet", 150, 10, Now);

        Assert.Equal([new ActivePowerUp("Magnet", 150, Now.AddSeconds(10))], given);
    }

    [Theory]
    [InlineData("Teleport", 10)]
    [InlineData("Magnet", 0)]
    public void Give_AnEffectItCannotHave_OrNoTime_GivesNothing(string effect, int seconds)
        => Assert.Equal([On("Armor", 0.2, 3)], PowerUpRules.Give([On("Armor", 0.2, 3)], effect, 100, seconds, Now));

    [Fact]
    public void ActiveAt_KeepsOnlyTheOnesThatHaveTimeLeft()
        => Assert.Equal([On("Armor", 0.2, 0.5)], PowerUpRules.ActiveAt([On("Magnet", 100, 0), On("Armor", 0.2, 0.5), On("AutoFire", 1, -2)], Now));

    [Fact]
    public void Apply_WithNoPowerUps_ChangesNothing()
    {
        var effects = new PerkEffects { ExtraShots = 2, ShotSpeedFactor = 1.5 };

        Assert.Equal(effects, PowerUpRules.Apply(effects, [], Now));
    }

    [Fact]
    public void Apply_StrengthsAddUp_AsPerksOfTheSameEffectDo()
    {
        var effects = new PerkEffects { ExtraShots = 1, BoostSpeedBonus = 0.25, ShotSpeedFactor = 1.5, RegenPerSecond = 3, MagnetRadius = 60 };

        var powered = PowerUpRules.Apply(effects,
            [On("ExtraShots", 2.4, 5), On("BoostSpeed", 0.5, 5), On("ShotSpeed", 1, 5), On("Regeneration", 7, 5), On("Magnet", 40, 5)], Now);

        Assert.Equal(3, powered.ExtraShots);
        Assert.Equal(0.75, powered.BoostSpeedBonus, 6);
        Assert.Equal(2.5, powered.ShotSpeedFactor, 6);
        Assert.Equal(10, powered.RegenPerSecond, 6);
        Assert.Equal(100, powered.MagnetRadius, 6);
    }

    [Fact]
    public void Apply_SharesTakeTheirPartOfWhatIsLeft_AsPerksOfTheSameEffectDo()
    {
        var effects = new PerkEffects { ReloadFactor = 0.8, DamageFactor = 0.5, SpreadFactor = 0.6 };

        var powered = PowerUpRules.Apply(effects, [On("FasterReload", 0.5, 5), On("Armor", 0.5, 5), On("Precision", 0.5, 5)], Now);

        Assert.Equal(0.4, powered.ReloadFactor, 6);
        Assert.Equal(0.25, powered.DamageFactor, 6);
        Assert.Equal(0.3, powered.SpreadFactor, 6);
    }

    [Fact]
    public void Apply_SharesNeverGoPastTheFloorsOfThePerks()
    {
        var powered = PowerUpRules.Apply(PerkEffects.None, [On("FasterReload", 0.99, 5), On("Armor", 0.99, 5), On("Precision", 0.99, 5)], Now);

        Assert.Equal(0.2, powered.ReloadFactor, 6);
        Assert.Equal(0.2, powered.DamageFactor, 6);
        Assert.Equal(0.1, powered.SpreadFactor, 6);
    }

    [Fact]
    public void Apply_SwitchesTurnOn()
    {
        var powered = PowerUpRules.Apply(PerkEffects.None, [On("AutoFire", 0, 5), On("PiercingShot", 0, 5), On(PowerUpKind.Invulnerable, 0, 5)], Now);

        Assert.True(powered.AutoFire);
        Assert.True(powered.Piercing);
        Assert.True(powered.Invulnerable);
    }

    [Fact]
    public void Apply_APowerUpThatIsOver_AddsNothing()
        => Assert.Equal(PerkEffects.None, PowerUpRules.Apply(PerkEffects.None, [On("Magnet", 100, 0), On(PowerUpKind.Invulnerable, 0, -1)], Now));

    [Fact]
    public void Apply_EveryEffectAPowerUpCanHave_DoesSomething()
    {
        foreach (var kind in PerkReward.PowerUpKinds)
        {
            var amount = kind.IsShare ? 0.5 : kind.IsSwitch ? 0 : 1;
            Assert.NotEqual(PerkEffects.None, PowerUpRules.Apply(PerkEffects.None, [On(kind.Effect, amount, 5)], Now));
        }
    }
}
