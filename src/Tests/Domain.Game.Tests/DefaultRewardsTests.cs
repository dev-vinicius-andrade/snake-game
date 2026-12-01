using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

public sealed class DefaultRewardsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Defaults_HaveTheCatalog_AndItIsValid()
    {
        var config = GameplayConfig.Defaults;

        config.EnsureValid();
        Assert.Equal(DefaultRewards.Catalog.Select(reward => reward.Id), config.Rewards.Select(reward => reward.Id));
        Assert.All(config.Rewards, reward => Assert.Null(reward.Reward.Problem()));
        Assert.All(config.Rewards, reward => Assert.True(reward.Reward.HasPowerUp));
    }

    [Fact]
    public void Defaults_TheTurretTheVaultTheBountyAndThePrizeEachPickOne()
    {
        var config = GameplayConfig.Defaults;

        Assert.Equal([DefaultRewards.TurretId], config.WorldEvents.Turret.RewardIds);
        Assert.Equal([DefaultRewards.VaultId], config.WorldEvents.Vault.RewardIds);
        Assert.Equal([DefaultRewards.BountyId], config.WorldEvents.Bounty.RewardIds);
        Assert.Equal([DefaultRewards.PrizeId], config.Prize.Prizes.Single().RewardIds);
        Assert.Equal("Invulnerable", config.WorldEvents.Turret.RewardFor(null).PowerUpEffect);
        Assert.Equal("FasterReload", config.WorldEvents.Vault.RewardFor(null).PowerUpEffect);
        Assert.Equal("BoostSpeed", config.WorldEvents.Bounty.RewardFor(null).PowerUpEffect);
        Assert.Equal("Magnet", config.Prize.Prizes.Single().RewardFor(null).PowerUpEffect);
    }

    [Fact]
    public void Defaults_AreShortAndNeverMakeAShotTakeMore()
    {
        foreach (var reward in DefaultRewards.Catalog.Select(definition => definition.Reward))
        {
            var effects = PowerUpRules.Apply(new PerkEffects(), PowerUpRules.Give([], reward.PowerUpEffect!, reward.PowerUpAmount, reward.PowerUpSeconds, Now), Now);

            // A power-up can lessen the mass a shot takes from the snake, never raise what its own shots take: no extra shots, no piercing.
            Assert.True(effects.DamageFactor <= 1);
            Assert.Equal(0, effects.ExtraShots);
            Assert.False(effects.Piercing);
            Assert.True(reward.PowerUpSeconds is >= 1 and <= 20);
        }
    }

    [Fact]
    public void IsUntouched_AConfigWithNoRewardsAndNoLinks_IsTrue()
    {
        Assert.True(DefaultRewards.IsUntouched(Bare()));
        Assert.False(DefaultRewards.IsUntouched(GameplayConfig.Defaults));
    }

    [Fact]
    public void ApplyIfUntouched_OnABareConfig_PutsTheDefaultsIn()
    {
        var bare = Bare();

        var result = DefaultRewards.ApplyIfUntouched(bare);

        Assert.Equal(DefaultRewards.Catalog.Count, result.Rewards.Count);
        Assert.Equal([DefaultRewards.TurretId], result.WorldEvents.Turret.RewardIds);
        result.EnsureValid();
    }

    [Fact]
    public void ApplyIfUntouched_WhenTheCatalogHasAReward_ChangesNothing()
    {
        var made = Bare() with { Rewards = [new RewardDefinition { Id = "mine", Name = "Mine", Reward = new PerkReward { ExtraLives = 1 } }] };

        Assert.Same(made, DefaultRewards.ApplyIfUntouched(made));
    }

    [Fact]
    public void ApplyIfUntouched_WhenAnEventAlreadyGivesAReward_ChangesNothing()
    {
        var bare = Bare();
        var linked = bare with { WorldEvents = bare.WorldEvents with { Bounty = bare.WorldEvents.Bounty with { Reward = new PerkReward { BonusMass = 5 } } } };

        Assert.False(DefaultRewards.IsUntouched(linked));
        Assert.Same(linked, DefaultRewards.ApplyIfUntouched(linked));
    }

    private static GameplayConfig Bare() => DefaultRewards.Without(GameplayConfig.Defaults);
}
