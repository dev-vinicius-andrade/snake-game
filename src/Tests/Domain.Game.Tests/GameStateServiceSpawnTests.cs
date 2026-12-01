using Domain.Game.Entities;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>Being born in <see cref="Services.GameStateService"/>: a safe spot, a way into the open, and a few seconds nothing can hurt.</summary>
public sealed partial class GameStateServiceTests
{
    private bool _joinsArranged;

    private void ArrangeJoins()
    {
        if (_joinsArranged) return;
        _joinsArranged = true;
        var ways = new Dictionary<int, KeyValuePair<Direction, IPointAxis>>
        {
            [0] = new(Direction.Left, At(-1, 0)),
            [1] = new(Direction.Up, At(0, -1)),
            [2] = new(Direction.Right, At(1, 0)),
            [3] = new(Direction.Down, At(0, 1))
        };
        _knownDirections.Count.Returns(ways.Count);
        _knownDirections.Knows(Arg.Any<int>()).Returns(call => ways.ContainsKey(call.Arg<int>()));
        _knownDirections.Get(Arg.Any<int>()).Returns(call =>
            ways.TryGetValue(call.Arg<int>(), out var way) ? way : (KeyValuePair<Direction, IPointAxis>?)null);
        _roomsService.GetRoom(Arg.Any<ITrackableId>()).Returns(_room);
        _playerRooms.ConnectPlayer(Arg.Any<IPlayer>(), Arg.Any<IRoom?>()).Returns(true);
        _playerService.Create(default!, default!, default!, default!, default!, default).ReturnsForAnyArgs(call =>
        {
            var path = call.ArgAt<IList<IPointAxis>>(5);
            return new Player(Guid.NewGuid(), call.ArgAt<string>(1))
            {
                Id = call.ArgAt<string>(0),
                BackgroundColor = call.ArgAt<IColor>(2),
                Direction = call.ArgAt<IMovementDirection>(3),
                CurrentPosition = call.ArgAt<IPointAxis>(4),
                Path = path,
                SegmentHealth = path.Select(_ => 1.0).ToList()
            };
        });
    }

    private async Task<IPlayer> Join(string name)
    {
        ArrangeJoins();
        var player = await _service.CreatePlayerInRoom(name, name, _room.Guid);
        Assert.NotNull(player);
        return player!;
    }

    private double WrappedDistance(double x1, double y1, double x2, double y2)
    {
        var dx = Math.Abs(x1 - x2);
        var dy = Math.Abs(y1 - y2);
        dx = Math.Min(dx, _room.Width - dx);
        dy = Math.Min(dy, _room.Height - dy);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    [Fact]
    public async Task CreatePlayerInRoom_NextToAWallOfSnakes_IsBornClearOfIt()
    {
        var wall = Enumerable.Range(0, 18).Select(row => AddPlayer($"wall{row}", 945, row * 60, length: 64)).ToArray();

        for (var join = 0; join < 5; join++)
        {
            var newborn = await Join($"new{join}");

            var head = newborn.CurrentPosition;
            var nearest = wall.SelectMany(snake => snake.Path).Min(segment => WrappedDistance(segment.X, segment.Y, head.X, head.Y));
            Assert.True(nearest > 150, $"born {nearest} from the wall");
            Assert.All(newborn.Path, segment => Assert.True(
                wall.SelectMany(snake => snake.Path).All(other => WrappedDistance(other.X, other.Y, segment.X, segment.Y) > HeadSize)));
        }
    }

    [Fact]
    public async Task CreatePlayerInRoom_WhileAZoneIsOn_IsBornInsideTheCircleItWillEndAt()
    {
        _state.Zone = new WorldZone(1400, 300, 900, 160, WorldZonePhase.Closing, _clock.GetUtcNow().AddSeconds(10));

        var newborn = await Join("ana");

        var head = newborn.CurrentPosition;
        Assert.True(WrappedDistance(head.X + HeadSize / 2.0, head.Y + HeadSize / 2.0, 1400, 300) <= 160);
    }

    [Fact]
    public async Task CreatePlayerInRoom_KeepsOutOfAStrikeThatCoversMostOfTheRoom()
    {
        _state.Strikes[Guid.NewGuid()] = new WorldStrike(960, 540, 700, _clock.GetUtcNow().AddSeconds(1));

        var newborn = await Join("ana");

        var head = newborn.CurrentPosition;
        Assert.True(WrappedDistance(head.X + HeadSize / 2.0, head.Y + HeadSize / 2.0, 960, 540) > 700);
    }

    [Fact]
    public async Task CreatePlayerInRoom_LaysTheBodyBehindTheHead_GoingIntoTheOpen()
    {
        AddPlayer("wall", 1900, 540, length: 120);

        var newborn = await Join("ana");

        Assert.Equal(InitialLength, newborn.Path.Count);
        Assert.Same(newborn.CurrentPosition, newborn.Path[^1]);
        var axis = newborn.Direction.Axis;
        var behind = newborn.Path[^2];
        var expectedX = (newborn.CurrentPosition.X - axis.X * HeadSize + _room.Width) % _room.Width;
        var expectedY = (newborn.CurrentPosition.Y - axis.Y * HeadSize + _room.Height) % _room.Height;
        Assert.Equal(expectedX, behind.X, 6);
        Assert.Equal(expectedY, behind.Y, 6);
        Assert.Equal(HeadingOf(axis), newborn.Heading, 9);
        Assert.All(newborn.Path, segment => Assert.True(segment.X is >= 0 and < 1920 && segment.Y is >= 0 and < 1080));
    }

    private static double HeadingOf(IPointAxis axis) => Math.Atan2(axis.Y, axis.X);

    [Fact]
    public async Task CreatePlayerInRoom_ANewSnakeCannotBeHurtForThreeSeconds()
    {
        var shooter = AddPlayer("shooter", 1900, 1000, score: 50);
        var newborn = await Join("ana");
        Assert.Equal(_clock.GetUtcNow().AddSeconds(3), newborn.ProtectedUntil);

        AddShot(shooter, newborn.CurrentPosition.X, newborn.CurrentPosition.Y);
        await _service.CheckObstacleCollision(_state, newborn);
        _service.StrikeArea(_state, newborn.CurrentPosition.X, newborn.CurrentPosition.Y, 50);
        _service.ApplyZoneDamage(_state, newborn.CurrentPosition.X + 900, newborn.CurrentPosition.Y, 10, 4);
        Assert.True(newborn.IsAlive);

        _clock.Advance(TimeSpan.FromSeconds(3.01));
        AddShot(shooter, newborn.CurrentPosition.X, newborn.CurrentPosition.Y);
        await _service.CheckObstacleCollision(_state, newborn);

        Assert.False(newborn.IsAlive);
    }

    [Fact]
    public async Task CreatePlayerInRoom_ANewSnakeHasNoMass_SoOnceItsProtectionIsOver_AShotOnItsBodyKillsIt()
    {
        var shooter = AddPlayer("shooter", 1900, 1000, score: 50);
        var newborn = await Join("ana");
        var tail = newborn.Path[0];
        AddShot(shooter, tail.X, tail.Y);
        await AsShipped().CheckObstacleCollision(_state, newborn);
        Assert.True(newborn.IsAlive);

        _clock.Advance(TimeSpan.FromSeconds(3.01));
        AddShot(shooter, tail.X, tail.Y);
        await AsShipped().CheckObstacleCollision(_state, newborn);

        Assert.False(newborn.IsAlive);
    }

    [Fact]
    public async Task CreatePlayerInRoom_ABotIsBornProtectedTheSameWay()
    {
        var bot = await Join(BotIdentity.NewId());

        Assert.Equal(_clock.GetUtcNow().AddSeconds(3), bot.ProtectedUntil);
        Assert.Equal(_clock.GetUtcNow().AddSeconds(3), bot.SpawnProtectedUntil);
    }

    [Fact]
    public async Task Shoot_ByANewSnake_EndsItsProtectionAtOnce()
    {
        var shooter = AddPlayer("shooter", 1900, 1000, score: 50);
        var newborn = await Join("ana");
        newborn.Score = 3;

        await _service.Shoot(_state, _room, newborn);

        Assert.False(newborn.ProtectedUntil > _clock.GetUtcNow());
        Assert.Null(newborn.SpawnProtectedUntil);
        foreach (var shot in _state.Obstacles.Values.ToArray()) _state.Obstacles.Remove(shot.Guid);
        AddShot(shooter, newborn.CurrentPosition.X, newborn.CurrentPosition.Y);
        await _service.CheckObstacleCollision(_state, newborn);
        Assert.False(newborn.IsAlive);
    }

    [Fact]
    public async Task Shoot_ThatIsNotFired_LeavesTheProtection()
    {
        var newborn = await Join("ana");

        await _service.Shoot(_state, _room, newborn);

        Assert.Equal(_clock.GetUtcNow().AddSeconds(3), newborn.ProtectedUntil);
    }

    [Fact]
    public async Task ResolveSnakeCollisions_ANewSnake_NeitherDiesOnABodyNorKillsWhoRunsIntoIt()
    {
        var newborn = await Join("ana");
        var crossed = AddPlayer("crossed", 900, 900, length: 20);
        var intruder = AddPlayer("intruder", 300, 300);
        MoveHead(newborn, crossed.Path[5]);
        MoveHead(intruder, newborn.Path[1]);

        await _service.ResolveSnakeCollisions(_state);

        Assert.True(newborn.IsAlive);
        Assert.True(crossed.IsAlive);
        Assert.True(intruder.IsAlive);
    }

    [Fact]
    public async Task ResolveSnakeCollisions_OnceItsProtectionIsOver_ANewSnakeIsLikeAnyOther()
    {
        var newborn = await Join("ana");
        var crossed = AddPlayer("crossed", 900, 900, length: 20);
        MoveHead(newborn, crossed.Path[5]);
        _clock.Advance(TimeSpan.FromSeconds(3.01));

        await _service.ResolveSnakeCollisions(_state);

        Assert.False(newborn.IsAlive);
        Assert.True(crossed.IsAlive);
    }

    [Fact]
    public async Task ResolveSnakeCollisions_ASnakeProtectedByAShieldOrALife_StillKillsWhoRunsIntoIt()
    {
        var shielded = AddPlayer("shielded", 900, 900, length: 20);
        shielded.ProtectedUntil = _clock.GetUtcNow().AddSeconds(3);
        var intruder = AddPlayer("intruder", 300, 300);
        MoveHead(intruder, shielded.Path[5]);

        await _service.ResolveSnakeCollisions(_state);

        Assert.False(intruder.IsAlive);
        Assert.True(shielded.IsAlive);
    }

    private void MoveHead(IPlayer player, IPointAxis to)
    {
        player.CurrentPosition = At(to.X, to.Y);
        player.Path[^1] = player.CurrentPosition;
    }
}
