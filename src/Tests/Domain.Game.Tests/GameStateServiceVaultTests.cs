using Domain.Game.Entities;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>The vault in <see cref="Services.GameStateService"/>: shots open it, the last one wins the prize, the damage shares the pot.</summary>
public sealed partial class GameStateServiceTests
{
    private WorldVault AddVault(double x = 800, double y = 400, int hp = 3, long pot = 100, string? perk = null, int credit = 0, PerkReward? reward = null)
    {
        var vault = new WorldVault
        {
            Id = Guid.NewGuid(), X = x, Y = y, Size = 60, Hp = hp, MaxHp = hp, PotMass = pot, GrantsPerk = perk, FoodsCredit = credit, Reward = reward,
            EndsAt = _clock.GetUtcNow().AddSeconds(60)
        };
        _state.Vault = vault;
        return vault;
    }

    [Fact]
    public async Task ResolveVaultHits_AShotThatReachesIt_TakesOneHitPoint_IsSpent_AndCountsForItsSnake()
    {
        var vault = AddVault();
        var shooter = AddPlayer("shooter", 100, 100);
        AddShot(shooter, 810, 410);

        await _service.ResolveVaultHits(_state);

        Assert.Equal(2, vault.Hp);
        Assert.Empty(_state.Obstacles);
        Assert.Equal(1, vault.Damage[shooter.Guid]);
        var hit = Assert.Single(_state.Hits);
        Assert.Equal((shooter.Guid, vault.Id, DamageKind.Hit, 1.0), (hit.ShooterGuid, hit.TargetGuid, hit.Kind, hit.Damage));
    }

    [Fact]
    public async Task ResolveVaultHits_AShotThatMisses_ChangesNothing()
    {
        var vault = AddVault();
        var shooter = AddPlayer("shooter", 100, 100);
        AddShot(shooter, 200, 410);

        await _service.ResolveVaultHits(_state);

        Assert.Equal(3, vault.Hp);
        Assert.Single(_state.Obstacles);
        Assert.Empty(_state.Hits);
    }

    [Fact]
    public async Task ResolveVaultHits_APiercingShot_HitsItOnceAndGoesOn_LikeOnTheTurret()
    {
        var vault = AddVault();
        var shooter = AddPlayer("shooter", 100, 100);
        AddShot(shooter, 810, 410).Piercing = true;

        await _service.ResolveVaultHits(_state);
        await _service.ResolveVaultHits(_state);

        Assert.Equal(2, vault.Hp);
        Assert.Single(_state.Obstacles);
    }

    [Fact]
    public async Task ResolveVaultHits_TheShotsOfTheTurret_PassIt_OnlySnakesOpenIt()
    {
        var vault = AddVault();
        AddBossShot(AddBoss(1500, 900), 810, 410);

        await _service.ResolveVaultHits(_state);

        Assert.Equal(3, vault.Hp);
        Assert.Single(_state.Obstacles);
    }

    [Fact]
    public async Task ResolveVaultHits_TheVaultOfTheDefaultConfig_GivesItsOpenerAPowerUp()
    {
        AddVault(hp: 1, reward: GameplayConfig.Defaults.WorldEvents.Vault.RewardFor(null));
        var opener = AddPlayer("opener", 100, 100);
        AddShot(opener, 810, 410);

        await _service.ResolveVaultHits(_state);

        Assert.Equal(["FasterReload"], opener.PowerUps.Select(powerUp => powerUp.Effect));
    }

    [Fact]
    public async Task ResolveVaultHits_TheLastShot_OpensIt_AndItsSnakeGetsThePrize()
    {
        AddVault(hp: 1, pot: 40, perk: "twin", credit: 6, reward: new PerkReward { BonusMass = 7 });
        var shooter = AddPlayer("shooter", 100, 100, score: 10);
        AddShot(shooter, 810, 410);

        await _service.ResolveVaultHits(_state);

        Assert.Null(_state.Vault);
        Assert.Equal(DamageKind.Kill, Assert.Single(_state.Hits).Kind);
        Assert.Equal(10 + 40 + 7, shooter.Score);
        Assert.Equal(6, shooter.FoodsEaten);
        Assert.Contains("twin", shooter.GrantedPerks);
        Assert.Contains("twin", shooter.Perks);
        Assert.Empty(_state.Foods);
    }

    [Fact]
    public async Task ResolveVaultHits_ThePot_IsSharedByTheDamageEachDid_AndOnlyTheLastHitterGetsThePrize()
    {
        AddVault(hp: 4, pot: 100, perk: "twin", credit: 6);
        var hurter = AddPlayer("hurter", 100, 100);
        var finisher = AddPlayer("finisher", 100, 300);
        foreach (var _ in Enumerable.Range(0, 3))
        {
            AddShot(hurter, 810, 410);
            await _service.ResolveVaultHits(_state);
        }
        AddShot(finisher, 810, 410);

        await _service.ResolveVaultHits(_state);

        Assert.Null(_state.Vault);
        Assert.Equal((75L, 25L), (hurter.Score, finisher.Score));
        Assert.DoesNotContain("twin", hurter.GrantedPerks);
        Assert.Equal((0, 6), (hurter.FoodsEaten, finisher.FoodsEaten));
        Assert.Contains("twin", finisher.GrantedPerks);
    }

    [Fact]
    public async Task ResolveVaultHits_TheShareOfASnakeThatIsGoneOrDead_FallsAsFoodWhereTheVaultStood()
    {
        var vault = AddVault(hp: 3, pot: 90);
        var gone = AddPlayer("gone", 100, 100);
        var dead = AddPlayer("dead", 100, 300);
        var finisher = AddPlayer("finisher", 100, 500);
        vault.Damage[gone.Guid] = 1;
        vault.Damage[dead.Guid] = 1;
        vault.Hp = 1;
        _state.Players.Remove(gone.Guid);
        dead.IsAlive = false;
        AddShot(finisher, 810, 410);

        await _service.ResolveVaultHits(_state);

        Assert.Equal(30, finisher.Score);
        Assert.Equal(0, dead.Score);
        Assert.Equal(60, _state.Foods.Values.Sum(food => food.Value));
        Assert.All(_state.Foods.Values, food => Assert.InRange(Math.Abs(food.Position.X - 800), 0, 100));
    }

    [Fact]
    public async Task ResolveVaultHits_ALastShotOfASnakeThatDiedMeanwhile_GivesNoPrize_AndItsShareFalls()
    {
        AddVault(hp: 1, pot: 20, perk: "twin", credit: 6);
        var shooter = AddPlayer("shooter", 100, 100);
        AddShot(shooter, 810, 410);
        shooter.IsAlive = false;

        await _service.ResolveVaultHits(_state);

        Assert.Null(_state.Vault);
        Assert.Equal((0L, 0), (shooter.Score, shooter.FoodsEaten));
        Assert.DoesNotContain("twin", shooter.GrantedPerks);
        Assert.Equal(20, _state.Foods.Values.Sum(food => food.Value));
    }

    [Fact]
    public async Task ResolveVaultHits_AnEmptyPot_StillGivesThePrize()
    {
        AddVault(hp: 1, pot: 0, credit: 4);
        var shooter = AddPlayer("shooter", 100, 100);
        AddShot(shooter, 810, 410);

        await _service.ResolveVaultHits(_state);

        Assert.Equal((0L, 4), (shooter.Score, shooter.FoodsEaten));
        Assert.Empty(_state.Foods);
    }

    [Fact]
    public async Task ResolveVaultHits_WithoutAVault_DoesNothing()
    {
        var shooter = AddPlayer("shooter", 100, 100);
        AddShot(shooter, 810, 410);

        await _service.ResolveVaultHits(_state);

        Assert.Single(_state.Obstacles);
        Assert.Empty(_state.Hits);
    }

    [Fact]
    public async Task ResolveVaultHits_TheLastShot_CountsTheFeatOfTheMazePrize_AHurtingOneDoesNot()
    {
        var (service, reports) = Reporting();
        var hurter = AddAccountPlayer(service, AccountA, "hurter", 100, 100);
        var finisher = AddAccountPlayer(service, AccountB, "finisher", 1500, 100);
        AddVault(hp: 2);
        AddShot(hurter, 810, 410);
        await service.ResolveVaultHits(_state);
        AddShot(finisher, 810, 410);
        await service.ResolveVaultHits(_state);

        await service.DisconnectPlayer(_room, hurter);
        await service.DisconnectPlayer(_room, finisher);

        Assert.Null(_state.Vault);
        Assert.Equal(0, ReportOf(reports, AccountA).Counters[StatKeys.MazePrizes]);
        Assert.Equal(1, ReportOf(reports, AccountB).Counters[StatKeys.MazePrizes]);
    }

    [Fact]
    public async Task ResolveVaultHits_InAPrivateRoomWithOpenBots_OpeningItStillCounts_TheVaultIsNoBot()
    {
        _room.IsPrivate.Returns(true);
        _room.Gameplay.Returns(new RoomGameplay { Bots = 3 });
        var (service, reports) = Reporting();
        var opener = AddAccountPlayer(service, AccountA, "opener", 100, 100);
        AddVault(hp: 1);
        AddShot(opener, 810, 410);

        await service.ResolveVaultHits(_state);
        await service.DisconnectPlayer(_room, opener);

        Assert.Equal(1, ReportOf(reports, AccountA).Counters[StatKeys.MazePrizes]);
    }

    [Fact]
    public async Task ResolveBossHits_LeavesTheVaultAlone_AndResolveVaultHitsTheBoss()
    {
        var boss = AddBoss(300, 400);
        var vault = AddVault(800, 400);
        var shooter = AddPlayer("shooter", 100, 100);
        AddShot(shooter, 810, 410);
        AddShot(shooter, 310, 410);

        await _service.ResolveBossHits(_state);
        await _service.ResolveVaultHits(_state);

        Assert.Equal((2.0, 2), (boss.Hp, vault.Hp));
        Assert.Empty(_state.Obstacles);
    }
}
