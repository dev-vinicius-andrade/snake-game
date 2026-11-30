using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

/// <summary>A reward that gives a power-up: an effect for a while, checked, compared and combined with the rest of the reward.</summary>
public sealed class PerkRewardPowerUpTests
{
    private static PerkReward PowerUp(string? effect, double amount = 0.5, int seconds = 10)
        => new() { PowerUpEffect = effect, PowerUpAmount = amount, PowerUpSeconds = seconds };

    [Fact]
    public void AReward_WithOnlyAPowerUp_IsNotEmpty()
    {
        Assert.True(PowerUp("ShotSpeed").HasPowerUp);
        Assert.False(PowerUp("ShotSpeed").IsEmpty);
    }

    [Fact]
    public void AnAmountAndSeconds_WithoutAnEffect_AreNoPowerUp_AndNoProblem()
    {
        var reward = PowerUp(null, amount: 3, seconds: 500);

        Assert.False(reward.HasPowerUp);
        Assert.True(reward.IsEmpty);
        Assert.Null(reward.Problem());
        Assert.True(PowerUp("  ").IsEmpty);
    }

    [Theory]
    [InlineData("ShotSpeed", 0.5)]
    [InlineData("BoostSpeed", 1)]
    [InlineData("FasterReload", 0.3)]
    [InlineData("ExtraShots", 2)]
    [InlineData("Armor", 0.5)]
    [InlineData("Regeneration", 10)]
    [InlineData("Magnet", 200)]
    [InlineData("PiercingShot", 1)]
    [InlineData("AutoFire", 1)]
    [InlineData("Precision", 0.4)]
    [InlineData("Invulnerable", 1)]
    public void Problem_EveryEffectAPowerUpCanHave_IsAccepted(string effect, double amount)
        => Assert.Null(PowerUp(effect, amount).Problem());

    [Fact]
    public void Problem_TheEffectIsReadWhateverItsCase()
        => Assert.Null(PowerUp("shotSpeed").Problem());

    [Theory]
    [InlineData("Teleport")]
    [InlineData("ExtraLife")]
    [InlineData("ShieldBurst")]
    [InlineData("EventResistance")]
    public void Problem_AnEffectAPowerUpCannotHave_IsRefused(string effect)
        => Assert.NotNull(PowerUp(effect).Problem());

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(PerkReward.MaxPowerUpSeconds + 1)]
    public void Problem_SecondsOutOfRange_AreRefused(int seconds)
        => Assert.NotNull(PowerUp("Magnet", 100, seconds).Problem());

    [Theory]
    [InlineData(1)]
    [InlineData(PerkReward.MaxPowerUpSeconds)]
    public void Problem_SecondsAtTheEdges_AreAccepted(int seconds)
        => Assert.Null(PowerUp("Magnet", 100, seconds).Problem());

    [Theory]
    [InlineData("Armor", 1)]
    [InlineData("FasterReload", 1.5)]
    [InlineData("Precision", 0)]
    [InlineData("Magnet", 0)]
    [InlineData("Magnet", -5)]
    [InlineData("Magnet", 1001)]
    [InlineData("ExtraShots", 11)]
    [InlineData("ShotSpeed", 10.5)]
    public void Problem_AnAmountOutOfRangeForItsEffect_IsRefused(string effect, double amount)
        => Assert.NotNull(PowerUp(effect, amount).Problem());

    [Theory]
    [InlineData("AutoFire")]
    [InlineData("PiercingShot")]
    [InlineData("Invulnerable")]
    public void Problem_ASwitch_DoesNotReadItsAmount(string effect)
        => Assert.Null(PowerUp(effect, 0).Problem());

    [Fact]
    public void Equals_ThePowerUpIsPartOfTheReward()
    {
        Assert.Equal(PowerUp("Magnet", 100, 10), PowerUp("Magnet", 100, 10));
        Assert.Equal(PowerUp("Magnet", 100, 10).GetHashCode(), PowerUp("Magnet", 100, 10).GetHashCode());
        Assert.NotEqual(PowerUp("Magnet", 100, 10), PowerUp("Armor", 100, 10));
        Assert.NotEqual(PowerUp("Magnet", 100, 10), PowerUp("Magnet", 200, 10));
        Assert.NotEqual(PowerUp("Magnet", 100, 10), PowerUp("Magnet", 100, 20));
    }

    [Fact]
    public void Combine_APowerUp_IsKeptWithTheRest()
    {
        var combined = PerkReward.Combine([new PerkReward { BonusMass = 10 }, PowerUp("Magnet", 100, 10)]);

        Assert.Equal((10L, "Magnet", 100.0, 10), (combined.BonusMass, combined.PowerUpEffect, combined.PowerUpAmount, combined.PowerUpSeconds));
        Assert.Empty(combined.Alongside);
    }

    [Fact]
    public void Combine_TwoPowerUps_BothAreGiven()
    {
        var combined = PerkReward.Combine([PowerUp("Magnet", 100, 10), PowerUp("Armor", 0.5, 20)]);

        Assert.Equal(("Magnet", 100.0, 10), (combined.PowerUpEffect, combined.PowerUpAmount, combined.PowerUpSeconds));
        var other = Assert.Single(combined.Alongside);
        Assert.Equal(("Armor", 0.5, 20), (other.PowerUpEffect, other.PowerUpAmount, other.PowerUpSeconds));
        Assert.False(other.HasTierSurge);
    }

    [Fact]
    public void Combine_APowerUpAndATierSurgeInTheSameReward_StayTogether()
    {
        var both = PowerUp("Magnet", 100, 10) with { TierSurgeMin = 1, TierSurgeMax = 1 };

        var combined = PerkReward.Combine([both]);

        Assert.Equal(both, combined);
    }

    [Fact]
    public void Problem_LooksAtThePowerUpsAlongsideToo()
        => Assert.NotNull(new PerkReward { Alongside = [PowerUp("Teleport")] }.Problem());
}
