using Domain.Game.Entities;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Microsoft.Extensions.Options;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Tests;

/// <summary>Half of the mass a boost spends is left behind the tail as food in the snake's colour.</summary>
public sealed partial class GameStateServiceTests
{
    private const int TicksPerBoostMass = 30;

    private GameStateService WithTrail(double share, PerkRules? perks = null, ServerConfiguration? server = null)
    {
        var options = new SnakeRulesOptions { BoostTrailShare = share };
        return new GameStateService(
            Options.Create(server ?? new ServerConfiguration()),
            Options.Create(new SnakeConfiguration
                { Speed = 15, HeadSize = HeadSize, InitialSnakeSize = InitialLength - 1 }),
            _playerService, _playerRooms, _roomsService, _states, new TrackableIdGeneratorService(),
            _knownDirections, _axes, _tickRate, _obstacleService, new SnakeSizeRules(options), new SnakeCollisionRules(), new DeathDropRules(options),
            new SnakeBodyRules(), new BodyShotRules(), new BoostRules(options), _damage, options, new ShotCooldownRules(options),
            new HeadingRules(options), perks ?? _perks, _clock);
    }

    private Player Boosting(string name, long mass, double y = 500)
    {
        var player = AddPlayer(name, 500, y, score: mass);
        player.IsBoosting = true;
        return player;
    }

    private async Task Boost(GameStateService service, IPlayer player, int ticks)
    {
        for (var tick = 0; tick < ticks; tick++) await service.MovePlayer(_state, player);
    }

    private IFood[] Trail() => _state.Foods.Values.ToArray();

    [Fact]
    public async Task BoostTrail_HalfOfWhatABoostSpends_FallsAsFoodAtTheTailInTheSnakesColour()
    {
        var service = WithTrail(0.5);
        var player = Boosting("a", mass: 20);

        await Boost(service, player, 2 * TicksPerBoostMass);

        Assert.Equal(18, player.Score);
        var pellet = Assert.Single(Trail());
        Assert.Equal(1, pellet.Value);
        Assert.Same(player.BackgroundColor, pellet.Color);
        Assert.Equal((int)player.Path[0].X, pellet.Position.X, 3);
        Assert.Equal((int)player.Path[0].Y, pellet.Position.Y, 3);
    }

    [Fact]
    public async Task BoostTrail_ThePartsCarryOverBetweenTicks_NothingFallsUntilAWholeMassIsOwed()
    {
        var service = WithTrail(0.5);
        var player = Boosting("a", mass: 20);

        await Boost(service, player, TicksPerBoostMass);
        Assert.Equal(19, player.Score);
        Assert.Empty(Trail());
        Assert.Equal(0.5, player.BoostTrailOwed, 9);

        await Boost(service, player, TicksPerBoostMass);
        Assert.Single(Trail());
        Assert.Equal(0, player.BoostTrailOwed, 9);
    }

    [Fact]
    public async Task BoostTrail_ALongBoost_LeavesAboutHalfOfWhatItSpent()
    {
        var service = WithTrail(0.5);
        var player = Boosting("a", mass: 100);

        await Boost(service, player, 20 * TicksPerBoostMass);

        Assert.Equal(80, player.Score);
        Assert.Equal(10, Trail().Sum(food => food.Value));
    }

    [Fact]
    public async Task BoostTrail_ShareZero_LeavesNoTrail()
    {
        var service = WithTrail(0);
        var player = Boosting("a", mass: 100);

        await Boost(service, player, 10 * TicksPerBoostMass);

        Assert.Equal(90, player.Score);
        Assert.Empty(Trail());
    }

    [Fact]
    public async Task BoostTrail_ShareOne_LeavesAllOfWhatItSpent_OnePelletPerMass()
    {
        var service = WithTrail(1);
        var player = Boosting("a", mass: 100);

        await Boost(service, player, 4 * TicksPerBoostMass);

        Assert.Equal(96, player.Score);
        Assert.Equal(4, Trail().Length);
        Assert.Equal(4, Trail().Sum(food => food.Value));
    }

    [Fact]
    public async Task BoostTrail_ARoundTripLosesMass_WhateverIsSpentAtMostHalfComesBack()
    {
        var service = WithTrail(0.5);
        var player = Boosting("a", mass: 100);
        const int spentMass = 30;

        await Boost(service, player, spentMass * TicksPerBoostMass);
        var spent = 100 - player.Score;
        var onTheFloor = Trail().Sum(food => food.Value);

        Assert.Equal(spentMass, spent);
        Assert.True(onTheFloor <= spent / 2.0);
        // Eating all of it back, the snake is still poorer than it was.
        Assert.True(player.Score + onTheFloor < 100);
    }

    [Fact]
    public async Task BoostTrail_AnEfficientBoostLastsLonger_SoTheTrailIsSparser()
    {
        var plain = WithTrail(0.5);
        var efficient = WithTrail(0.5, Only(PerkEffect.EfficientBoost, 0.5));
        var a = Boosting("a", mass: 100);
        var b = Boosting("b", mass: 100, y: 900);
        b.FoodsEaten = 1;

        await Boost(plain, a, 45 * TicksPerBoostMass);
        var plainTrail = Trail().Sum(food => food.Value);
        _state.Foods.Clear();
        await Boost(efficient, b, 45 * TicksPerBoostMass);
        var efficientTrail = Trail().Sum(food => food.Value);

        Assert.Equal(55, a.Score);
        Assert.Equal(70, b.Score);
        Assert.Equal(22, plainTrail);
        Assert.Equal(15, efficientTrail);
        Assert.True(efficientTrail < plainTrail);
    }

    [Fact]
    public async Task BoostTrail_ASugarRush_SpendsNothingSoLeavesNothing()
    {
        var service = WithTrail(0.5);
        _state.SugarRushEndsAt = _clock.GetUtcNow().AddSeconds(30);
        var player = Boosting("a", mass: 5);

        await Boost(service, player, 10 * TicksPerBoostMass);

        Assert.Equal(5, player.Score);
        Assert.Empty(Trail());
        Assert.Equal(0, player.BoostTrailOwed);
    }

    [Fact]
    public async Task BoostTrail_NotBoosting_LeavesNothing()
    {
        var service = WithTrail(0.5);
        var player = Boosting("a", mass: 20);
        player.IsBoosting = false;

        await Boost(service, player, 3 * TicksPerBoostMass);

        Assert.Equal(20, player.Score);
        Assert.Empty(Trail());
    }

    [Fact]
    public async Task BoostTrail_WhenTheSnakeDies_WhatIsOwedIsForgotten()
    {
        var service = WithTrail(0.5);
        var player = Boosting("a", mass: 20);
        await Boost(service, player, TicksPerBoostMass);
        Assert.Equal(0.5, player.BoostTrailOwed, 9);
        var shooter = AddPlayer("shooter", 1500, 100);
        player.CurrentPosition = At(900, 900);
        player.Path[^1] = player.CurrentPosition;
        AddShot(shooter, 900, 900);

        await service.CheckObstacleCollision(_state, player);

        Assert.False(player.IsAlive);
        Assert.Equal(0, player.BoostTrailOwed);
    }

    [Fact]
    public async Task BoostTrail_ATailAtTheEdgeOfTheRoom_DropsInsideIt()
    {
        var service = WithTrail(1);
        var player = Boosting("a", mass: 20, y: 500);
        player.Path[0].X = -3;
        player.Path[0].Y = _room.Height + 4;

        await Boost(service, player, TicksPerBoostMass);

        var pellet = Assert.Single(Trail());
        Assert.InRange(pellet.Position.X, 0, _room.Width);
        Assert.InRange(pellet.Position.Y, 0, _room.Height);
    }

    [Fact]
    public async Task BoostTrail_TheRoomsFoodLimitDoesNotStopIt_LikeTheMassLostToAShot()
    {
        var limit = new ServerConfiguration { RoomsConfiguration = new RoomsConfiguration { MaxFoods = 100, Width = 1920, Height = 1080 } };
        var service = WithTrail(1, server: limit);
        var player = Boosting("a", mass: 20);
        foreach (var index in Enumerable.Range(0, 300)) AddFood(10 + index % 1800, 10 + index / 2, 1);
        Assert.False(service.CanGenerateFood(_state));
        var before = _state.Foods.Count;

        await Boost(service, player, TicksPerBoostMass);

        Assert.Equal(before + 1, _state.Foods.Count);
    }
}
