using System.Collections.Concurrent;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>What the size of a room changes for the snakes in it: how long they get, how far they shoot, how much food lies about.</summary>
public sealed partial class GameStateServiceTests
{
    private void SizeRoom(int width, int height)
    {
        _room.Width = width;
        _room.Height = height;
    }

    [Fact]
    public async Task MovePlayer_InARoomForTwo_ASnakeGetsNoLongerThanHalfTheWidthOfTheRoom()
    {
        SizeRoom(2280, 1320);
        var player = AddPlayer("a", 500, 500, score: 500);

        foreach (var _ in Enumerable.Range(0, 120)) await _service.MovePlayer(_state, player);

        Assert.Equal(76, player.Path.Count);
    }

    [Fact]
    public async Task MovePlayer_OnTheFullMap_ASnakeGetsAsLongAsTheRulesSay()
    {
        SizeRoom(5760, 3240);
        var player = AddPlayer("a", 500, 500, score: 500);

        foreach (var _ in Enumerable.Range(0, 220)) await _service.MovePlayer(_state, player);

        Assert.Equal(new SnakeRulesOptions().MaxLength, player.Path.Count);
    }

    [Theory]
    // In a room 2280 wide a snake is at most 76 long: one of 76 with 700 of mass is at its full length and counts for 706, so a shot of a
    // new snake takes 5 of it. On the full map the same snake can still get longer: it counts for its 76 segments, and loses 16.
    [InlineData(2280, 1320, 695)]
    [InlineData(5760, 3240, 684)]
    public async Task CheckObstacleCollision_ASnakeAtTheFullLengthOfASmallRoom_CountsForItsMass_AndLosesLessOfIt(int width, int height, long left)
    {
        SizeRoom(width, height);
        var target = AddPlayer("target", 1200, 500, length: 76, score: 700);
        var shooter = AddPlayer("shooter", 1500, 100);
        AddShot(shooter, target.Path[9].X - 0.1, 500);

        await _service.CheckObstacleCollision(_state, target);

        Assert.True(target.IsAlive);
        Assert.Equal(left, target.Score);
    }

    [Theory]
    [InlineData(2280, 1320, 528)]
    [InlineData(3000, 1680, 672)]
    [InlineData(5760, 3240, 900)]
    public async Task Shoot_AShotFliesNoFartherThanTheRoomAllows(int width, int height, double range)
    {
        SizeRoom(width, height);
        var player = AddPlayer("shooter", 500, 500, score: 5);

        await _service.Shoot(_state, _room, player);

        _obstacleService.Received(1).Create(
            Arg.Any<ITrackableId>(), Arg.Any<IRoom>(), Arg.Any<IPointAxis>(), Arg.Any<IMovementDirection>(), Arg.Any<int>(), Arg.Any<ITrackableId>(), range);
    }

    [Fact]
    public void FireTurret_ItsShotsFlyNoFartherThanTheRoomAllows()
    {
        SizeRoom(2280, 1320);
        _state.Boss = new WorldBoss { Id = Guid.NewGuid(), X = 900, Y = 500 };

        _service.FireTurret(_state, [0]);

        _obstacleService.Received(1).Create(
            Arg.Any<ITrackableId>(), Arg.Any<IRoom>(), Arg.Any<IPointAxis>(), Arg.Any<IMovementDirection>(), Arg.Any<int>(), Arg.Any<ITrackableId>(), 528.0);
    }

    [Theory]
    [InlineData(5760, 3240, true)]
    [InlineData(2280, 1320, false)]
    public void CanGenerateFood_ASmallRoomKeepsFewerFoods(int width, int height, bool expected)
    {
        SizeRoom(width, height);
        var service = BuildWithRooms(new RoomsConfiguration { MaxFoods = 450, Width = 5760, Height = 3240 });
        foreach (var index in Enumerable.Range(0, 100)) AddFood(10 + index * 15, 100, 1);

        Assert.Equal(expected, service.CanGenerateFood(_state));
    }

    [Fact]
    public void FoodsToGenerate_ARoomForTwo_IsToppedUpToItsShareOfTheFoods()
    {
        SizeRoom(2280, 1320);
        var service = BuildWithRooms(new RoomsConfiguration { MaxFoods = 450, Width = 5760, Height = 3240 });
        foreach (var index in Enumerable.Range(0, 72)) AddFood(10 + index * 15, 100, 1);

        Assert.Equal(1, service.FoodsToGenerate(_state));
    }

    private GameStateService BuildWithRooms(RoomsConfiguration rooms)
        => new(
            Options.Create(new ServerConfiguration { RoomsConfiguration = rooms }),
            Options.Create(new SnakeConfiguration { Speed = 15, HeadSize = HeadSize, InitialSnakeSize = InitialLength - 1 }),
            _playerService, _playerRooms, _roomsService, _states, new TrackableIdGeneratorService(), _knownDirections, _axes, _tickRate,
            _obstacleService, new SnakeSizeRules(_rules), new SnakeCollisionRules(), new DeathDropRules(_rules), new SnakeBodyRules(),
            new BodyShotRules(), new BoostRules(_rules), _damage, _rules, new ShotCooldownRules(_rules),
            new HeadingRules(_rules), _perks, _clock);
}
