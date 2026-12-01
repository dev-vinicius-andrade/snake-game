using Domain.Game.Entities;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;

namespace Domain.Game.Tests;

/// <summary>The tally of a life for the HUD (<see cref="LifeTally"/>): kept for every snake, guests included, and clean at every new life.</summary>
public sealed partial class GameStateServiceTests
{
    [Fact]
    public void TallyOf_ANewSnake_IsEmpty()
    {
        var player = AddPlayer("fresh", 100, 100);

        Assert.True(_service.TallyOf(player).IsEmpty);
    }

    [Fact]
    public async Task TallyOf_AKill_CountsForAGuest_AndForNobodyElse()
    {
        var killer = AddPlayer("guest", 100, 900);
        var bystander = AddPlayer("bystander", 1900, 100);

        await KillAsync(_service, killer, AddPlayer("target", 500, 500, length: 11, score: 5));

        Assert.Equal(new LifeTally(1, 0, 0, 0, 0), _service.TallyOf(killer));
        Assert.True(_service.TallyOf(bystander).IsEmpty);
    }

    [Fact]
    public async Task TallyOf_AKill_AgreesWithTheStatsOfASignedInSnake()
    {
        var (service, reports) = Reporting();
        var killer = AddAccountPlayer(service, AccountA, "vini", 100, 900);

        await KillAsync(service, killer, AddPlayer("target", 500, 500, length: 11, score: 5));
        var tally = service.TallyOf(killer);
        await service.DisconnectPlayer(_room, killer);

        Assert.Equal(ReportOf(reports, AccountA).Counters[StatKeys.Kills], tally.Kills);
    }

    [Fact]
    public async Task TallyOf_TheLastShotOnTheTurret_CountsOnlyForItsShooter()
    {
        var hurter = AddPlayer("hurter", 100, 100);
        var finisher = AddPlayer("finisher", 1500, 100);
        AddBoss(800, 400, hp: 2);
        AddShot(hurter, 810, 410);
        await _service.ResolveBossHits(_state);
        AddShot(finisher, 810, 410);
        await _service.ResolveBossHits(_state);

        Assert.Equal(0, _service.TallyOf(hurter).Turrets);
        Assert.Equal(new LifeTally(0, 1, 0, 0, 0), _service.TallyOf(finisher));
    }

    [Fact]
    public async Task TallyOf_TheLastShotOnTheVault_CountsOnlyForItsShooter()
    {
        var hurter = AddPlayer("hurter", 100, 100);
        var finisher = AddPlayer("finisher", 1500, 100);
        AddVault(hp: 2);
        AddShot(hurter, 810, 410);
        await _service.ResolveVaultHits(_state);
        AddShot(finisher, 810, 410);
        await _service.ResolveVaultHits(_state);

        Assert.Equal(0, _service.TallyOf(hurter).Vaults);
        Assert.Equal(new LifeTally(0, 0, 1, 0, 0), _service.TallyOf(finisher));
    }

    [Fact]
    public async Task TallyOf_APrize_Counts_AndPlainFoodDoesNot()
    {
        var player = AddPlayer("guest", 100, 900);
        var prize = new Food(Guid.NewGuid()) { Position = At(300, 300), Color = player.BackgroundColor, Kind = FoodKind.Prize, PrizeId = "gold" };
        var plain = new Food(Guid.NewGuid()) { Position = At(700, 700), Color = player.BackgroundColor };
        _state.Foods.Add(prize.Guid, prize);
        _state.Foods.Add(plain.Guid, plain);

        await EatAsync(_service, player, plain);
        await EatAsync(_service, player, prize);

        Assert.Equal(new LifeTally(0, 0, 0, 1, 0), _service.TallyOf(player));
    }

    [Fact]
    public async Task TallyOf_KillingTheWantedSnake_CountsABountyAndTheKill()
    {
        var killer = AddPlayer("guest", 100, 900);
        var target = AddPlayer("target", 500, 500, length: 11, score: 5);
        _state.Bounty = new WorldBounty(target.Guid, _clock.GetUtcNow().AddMinutes(1), 10, 0);

        await KillAsync(_service, killer, target);

        Assert.Equal(new LifeTally(1, 0, 0, 0, 1), _service.TallyOf(killer));
    }

    [Fact]
    public async Task TallyOf_ADeadSnake_HasNothing()
    {
        var killer = AddPlayer("guest", 100, 900);
        await KillAsync(_service, killer, AddPlayer("target", 500, 500, length: 11, score: 5));
        Assert.Equal(1, _service.TallyOf(killer).Kills);

        killer.IsAlive = false;

        Assert.True(_service.TallyOf(killer).IsEmpty);
    }

    [Fact]
    public async Task TallyOf_ASnakeThatDiedLandingTheLastShot_StartsNoLifeForItself()
    {
        var finisher = AddPlayer("finisher", 100, 100);
        AddVault(hp: 1);
        AddShot(finisher, 810, 410);
        finisher.IsAlive = false;

        await _service.ResolveVaultHits(_state);
        finisher.IsAlive = true;

        Assert.True(_service.TallyOf(finisher).IsEmpty);
    }
}
