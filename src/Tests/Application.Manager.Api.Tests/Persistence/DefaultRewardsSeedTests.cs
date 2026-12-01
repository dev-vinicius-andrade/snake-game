using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Persistence;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Persistence;

public sealed class DefaultRewardsSeedTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => _host.Dispose();

    private EfGameplayConfigStore Store(Func<GameplayConfig>? seed = null) => new(_host.Factory, _time, seed);

    private static GameplayConfig OldConfig() => DefaultRewards.Without(GameplayConfig.Defaults);

    [Fact]
    public void AFreshDatabase_StartsWithTheDefaultRewardsLinked()
    {
        var config = Store().Current.Config;

        Assert.Equal(DefaultRewards.Catalog.Select(reward => reward.Id), config.Rewards.Select(reward => reward.Id));
        Assert.Equal("Invulnerable", config.WorldEvents.Turret.Reward.PowerUpEffect);
        Assert.Equal("FasterReload", config.WorldEvents.Vault.Reward.PowerUpEffect);
        Assert.Equal("BoostSpeed", config.WorldEvents.Bounty.Reward.PowerUpEffect);
        Assert.Equal("Magnet", config.Prize.Prizes.Single().Reward.PowerUpEffect);
    }

    [Fact]
    public void ADatabaseWithNoRewards_GetsTheDefaults_OnceAtStartup_AndTheyAreStored()
    {
        var store = Store(OldConfig);
        Assert.Empty(store.Current.Config.Rewards);

        Assert.True(DefaultRewardsSeed.Run(store));
        Assert.False(DefaultRewardsSeed.Run(store));

        var fresh = new EfGameplayConfigStore(_host.Factory, _time).Current.Config;
        Assert.Equal(DefaultRewards.Catalog.Count, fresh.Rewards.Count);
        Assert.Equal([DefaultRewards.TurretId], fresh.WorldEvents.Turret.RewardIds);
        Assert.Equal([DefaultRewards.PrizeId], fresh.Prize.Prizes.Single().RewardIds);
    }

    [Fact]
    public void ADatabaseWhoseCatalogHasAReward_IsLeftAlone()
    {
        var made = OldConfig() with { Rewards = [new RewardDefinition { Id = "mine", Name = "Mine", Reward = new PerkReward { ExtraLives = 1 } }] };
        var store = Store(() => made);
        var revision = store.Current.Revision;

        Assert.False(DefaultRewardsSeed.Run(store));

        Assert.Equal(revision, store.Current.Revision);
        Assert.Equal(["mine"], store.Current.Config.Rewards.Select(reward => reward.Id));
    }

    [Fact]
    public void ADatabaseWhereAnEventAlreadyGivesAReward_IsLeftAlone()
    {
        var old = OldConfig();
        var linked = old with { WorldEvents = old.WorldEvents with { Turret = old.WorldEvents.Turret with { Reward = new PerkReward { BonusMass = 30 } } } };
        var store = Store(() => linked);
        var revision = store.Current.Revision;

        Assert.False(DefaultRewardsSeed.Run(store));

        Assert.Equal(revision, store.Current.Revision);
        Assert.DoesNotContain(store.Current.Config.Rewards, reward => reward.Id == DefaultRewards.TurretId);
    }
}
