using Domain.Game.Entities;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Microsoft.Extensions.Options;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Tests;

/// <summary>What shooting costs: each shot, by the mass before the volley, and a snake fires only the shots it can pay for.</summary>
public sealed partial class GameStateServiceTests
{
    private const int ShotsInAVolleyOfOne = 1;

    private GameStateService WithShots(int extraShots, int burstExtra = 0)
    {
        var perks = new List<PerkDefinition>();
        if (extraShots > 0) perks.Add(new() { Id = "volley", Name = "Volley", FoodsRequired = 1, Effect = PerkEffect.ExtraShots, Amount = extraShots });
        if (burstExtra > 0) perks.Add(new() { Id = "burst", Name = "Burst", FoodsRequired = 1, Effect = PerkEffect.BurstShot, Amount = burstExtra });
        return Build(new PerkRules(new PerkOptions { ShotSpreadDegrees = 10, BurstIntervalMilliseconds = 80, Perks = perks }));
    }

    private async Task<(Player Player, int Shots)> ShootOnce(GameStateService service, long mass)
    {
        var player = AddPlayer("shooter", 500, 500, score: mass);
        player.FoodsEaten = 1;
        await service.Shoot(_state, _room, player);
        return (player, _state.Obstacles.Count);
    }

    /// <summary>Plays out a burst: shoots, then ticks until the burst is over.</summary>
    private async Task<(Player Player, int Shots)> ShootBurst(GameStateService service, long mass)
    {
        var (player, _) = await ShootOnce(service, mass);
        for (var tick = 0; tick < 40; tick++) await service.MovePlayer(_state, player);
        return (player, _state.Obstacles.Count);
    }

    [Theory]
    [InlineData(50, 49)]
    [InlineData(399, 398)]
    [InlineData(400, 398)]
    [InlineData(2000, 1990)]
    public async Task ShotCost_ASingleShot_CostsOneMassOrAHalfPercent(long mass, long left)
    {
        var (player, shots) = await ShootOnce(WithShots(0), mass);

        Assert.Equal(ShotsInAVolleyOfOne, shots);
        Assert.Equal(left, player.Score);
    }

    [Theory]
    [InlineData(50, 48)]
    [InlineData(400, 396)]
    [InlineData(2000, 1980)]
    public async Task ShotCost_ADoubleShot_CostsTwiceTheCostOfOne(long mass, long left)
    {
        var (player, shots) = await ShootOnce(WithShots(1), mass);

        Assert.Equal(2, shots);
        Assert.Equal(left, player.Score);
    }

    [Theory]
    [InlineData(50, 47)]
    [InlineData(400, 394)]
    [InlineData(2000, 1970)]
    public async Task ShotCost_ATripleShot_CostsThreeTimesTheCostOfOne(long mass, long left)
    {
        var (player, shots) = await ShootOnce(WithShots(2), mass);

        Assert.Equal(3, shots);
        Assert.Equal(left, player.Score);
    }

    [Theory]
    [InlineData(50, 47)]
    [InlineData(400, 396)]
    [InlineData(2000, 1972)]
    public async Task ShotCost_ABurstOfThreeVolleys_PaysEachVolleyAtThePriceOfTheMassItHasThen(long mass, long left)
    {
        var (player, shots) = await ShootBurst(WithShots(0, burstExtra: 2), mass);

        Assert.Equal(3, shots);
        Assert.Equal(left, player.Score);
        Assert.Equal(0, player.BurstRemaining);
    }

    [Fact]
    public async Task ShotCost_ATripleShotInABurst_EveryVolleyPaysForItsThreeShots()
    {
        var (player, shots) = await ShootBurst(WithShots(2, burstExtra: 2), 50);

        Assert.Equal(9, shots);
        Assert.Equal(41, player.Score);
    }

    [Fact]
    public async Task ShotCost_ATripleShotInABurst_ABigSnakePaysByTheMassOfEachVolley()
    {
        var (player, shots) = await ShootBurst(WithShots(2, burstExtra: 2), 2000);

        // 2000 pays 10 a shot (30), then 1970 pays 9 (27), then 1943 pays 9 (27).
        Assert.Equal(9, shots);
        Assert.Equal(2000 - 30 - 27 - 27, player.Score);
    }

    [Fact]
    public async Task ShotCost_NotEnoughMassForAllTheShots_FiresOnlyTheOnesItPaysFor_LaidOutForThatMany()
    {
        var (player, shots) = await ShootOnce(WithShots(2), 2);

        Assert.Equal(2, shots);
        Assert.Equal(0, player.Score);
        var fired = _state.Obstacles.Values.OrderBy(shot => shot.CurrentPosition.Y).ToArray();
        // A volley of two, side by side a shot apart and centred on the aim: not two shots of a volley of three.
        Assert.Equal(500.0 - HeadSize / 2.0, fired[0].CurrentPosition.Y, 6);
        Assert.Equal(500.0 + HeadSize / 2.0, fired[1].CurrentPosition.Y, 6);
        Assert.True(fired[0].Direction.Axis.Y < 0);
        Assert.True(fired[1].Direction.Axis.Y > 0);
    }

    [Fact]
    public async Task ShotCost_MassForOneOfThreeShots_FiresOneStraight()
    {
        var (player, shots) = await ShootOnce(WithShots(2), 1);

        Assert.Equal(1, shots);
        Assert.Equal(0, player.Score);
        Assert.Equal(500, Assert.Single(_state.Obstacles.Values).CurrentPosition.Y, 6);
    }

    [Fact]
    public async Task ShotCost_NoMass_DoesNotFire_AndTheTriggerPullCostsNothingAndStartsNoCooldown()
    {
        var service = WithShots(2, burstExtra: 2);
        var player = AddPlayer("shooter", 500, 500, score: 0);
        player.FoodsEaten = 1;

        await service.Shoot(_state, _room, player);

        Assert.Empty(_state.Obstacles);
        Assert.Equal(0, player.Score);
        Assert.Equal(0, player.ShotCooldownTicks);
        Assert.Equal(0, player.BurstRemaining);
    }

    [Fact]
    public async Task ShotCost_NoMass_DoesNotEndTheProtectionOfABornSnake()
    {
        var player = AddPlayer("newborn", 500, 500, score: 0);
        var until = _clock.GetUtcNow().AddSeconds(3);
        player.ProtectedUntil = player.SpawnProtectedUntil = until;

        await _service.Shoot(_state, _room, player);

        Assert.Equal(until, player.ProtectedUntil);
        Assert.Equal(until, player.SpawnProtectedUntil);
    }

    [Fact]
    public async Task ShotCost_ShootingStillEndsTheProtectionOfABornSnake()
    {
        var player = AddPlayer("newborn", 500, 500, score: 50);
        var until = _clock.GetUtcNow().AddSeconds(3);
        player.ProtectedUntil = player.SpawnProtectedUntil = until;

        await _service.Shoot(_state, _room, player);

        Assert.Null(player.ProtectedUntil);
        Assert.Null(player.SpawnProtectedUntil);
        Assert.Equal(49, player.Score);
    }

    [Fact]
    public async Task ShotCost_ABurstEndsWhenTheSnakeCannotPayForOneShot()
    {
        // Mass 2: the first volley and the second are paid, the third has nothing to pay with.
        var (player, shots) = await ShootBurst(WithShots(0, burstExtra: 2), 2);

        Assert.Equal(2, shots);
        Assert.Equal(0, player.Score);
        Assert.Equal(0, player.BurstRemaining);
    }

    [Fact]
    public async Task ShotCost_ABurstThatCanPayForPartOfAVolley_FiresThatPartThenEnds()
    {
        // Mass 4, volleys of three: 3 shots (mass 1 left), then 1 of 3 (mass 0), then none.
        var (player, shots) = await ShootBurst(WithShots(2, burstExtra: 2), 4);

        Assert.Equal(4, shots);
        Assert.Equal(0, player.Score);
        Assert.Equal(0, player.BurstRemaining);
    }

    [Fact]
    public async Task ShotCost_MassNeverGoesBelowZero()
    {
        var (player, _) = await ShootBurst(WithShots(2, burstExtra: 2), 5);

        Assert.True(player.Score >= 0);
        Assert.Equal(0, player.Score);
    }

    [Fact]
    public async Task ShotCost_FreeShots_StayFree_AndFireTheWholeVolleyAtAnyMass()
    {
        var service = Build(new PerkRules(new PerkOptions
        {
            Perks = [new() { Id = "scripted", Name = "Scripted", FoodsRequired = 1,
                Script = "function modify() { return { freeShots: true, extraShots: 2 }; }", Rooms = [_room.Guid.ToString()] }]
        }));

        var (rich, richShots) = await ShootOnce(service, 2000);
        _state.Obstacles.Clear();
        var (poor, poorShots) = await ShootOnce(service, 1);

        Assert.Equal(3, richShots);
        Assert.Equal(2000, rich.Score);
        Assert.Equal(3, poorShots);
        Assert.Equal(1, poor.Score);
    }

    [Fact]
    public async Task ShotCost_ABigSnakeWithATripleShot_ShootingKeepsCostingMoreThanASmallOne()
    {
        var service = WithShots(2);
        var (small, _) = await ShootOnce(service, 100);
        _state.Obstacles.Clear();
        var big = AddPlayer("big", 500, 900, score: 5000);
        big.FoodsEaten = 1;

        await service.Shoot(_state, _room, big);

        Assert.Equal(97, small.Score);
        Assert.Equal(5000 - 3 * 25, big.Score);
    }
}
