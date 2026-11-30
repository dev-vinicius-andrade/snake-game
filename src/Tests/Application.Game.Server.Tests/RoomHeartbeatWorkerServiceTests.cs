using Application.Game.Server.Workers;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Application.Game.Server.Tests;

public sealed class RoomHeartbeatWorkerServiceTests
{
    private readonly IRoomsService _rooms = Substitute.For<IRoomsService>();
    private readonly IPlayerRoomService _playerRooms = Substitute.For<IPlayerRoomService>();
    private readonly IManagementApiService _management = Substitute.For<IManagementApiService>();
    private IReadOnlyCollection<RoomSnapshot> _sent = [];

    public RoomHeartbeatWorkerServiceTests()
        => _management.SendHeartbeatAsync(default!).ReturnsForAnyArgs(call =>
        {
            _sent = call.Arg<IReadOnlyCollection<RoomSnapshot>>();
            return Task.FromResult(true);
        });

    private IRoom Room(int people, bool isPrivate = false)
    {
        var room = Substitute.For<IRoom>();
        room.Guid.Returns(Guid.NewGuid());
        room.IsPrivate.Returns(isPrivate);
        _playerRooms.CountPlayers(room).Returns(people);
        return room;
    }

    private RoomHeartbeatWorkerService Worker(BotOptions options)
    {
        var bots = new BotRunner(options, new BotBrain(options), Substitute.For<IGameStateService>(), _playerRooms,
            Microsoft.Extensions.Options.Options.Create(new SnakeConfiguration { HeadSize = 15 }), TimeProvider.System);
        return new RoomHeartbeatWorkerService(_rooms, _playerRooms, _management, Substitute.For<Serilog.ILogger>(), bots);
    }

    [Fact]
    public async Task Send_TellsThePeople_AndTheSnakesAPersonThatJoinsPlaysWith()
    {
        var (empty, busy) = (Room(0), Room(3));
        _rooms.GetRooms().Returns(new[] { empty, busy });

        await Worker(new BotOptions { TargetSnakes = 8, MaxBotsPerRoom = 8 }).SendAsync();

        Assert.Equal(new[] { (0, (int?)8), (3, (int?)8) }, _sent.Select(room => (room.Players, room.Snakes)));
    }

    [Fact]
    public async Task Send_ARoomBotsDoNotGoTo_HasItsPeopleOnly()
    {
        var room = Room(2, isPrivate: true);
        _rooms.GetRooms().Returns(new[] { room });

        await Worker(new BotOptions { TargetSnakes = 8, MaxBotsPerRoom = 8 }).SendAsync();

        Assert.Equal((2, (int?)2), (_sent.Single().Players, _sent.Single().Snakes));
    }

    [Fact]
    public async Task Send_APrivateRoomWhoseHostAskedForBots_CountsThemWithItsPeople_AndKeepsTheChoice()
    {
        var room = Room(2, isPrivate: true);
        room.Gameplay.Returns(new RoomGameplay { Bots = 3, BotDifficulty = BotDifficulty.Hard });
        _playerRooms.CapacityOf(room).Returns(8);
        _rooms.GetRooms().Returns(new[] { room });

        await Worker(new BotOptions { TargetSnakes = 8, MaxBotsPerRoom = 8 }).SendAsync();

        var sent = _sent.Single();
        Assert.Equal((2, (int?)5), (sent.Players, sent.Snakes));
        Assert.Equal(("3", "hard"), (sent.Room.GameplayOf().ToMap()["bots"], sent.Room.GameplayOf().ToMap()["botDifficulty"]));
    }

    [Fact]
    public async Task Send_TellsTheMostPeopleTheRoomTakes()
    {
        var room = Room(1);
        _playerRooms.CapacityOf(room).Returns(30);
        _rooms.GetRooms().Returns(new[] { room });

        await Worker(new BotOptions()).SendAsync();

        Assert.Equal((int?)30, _sent.Single().Capacity);
    }

    [Fact]
    public async Task Send_WithBotsOff_TheSnakesAreThePeople()
    {
        var room = Room(1);
        _rooms.GetRooms().Returns(new[] { room });

        await Worker(new BotOptions { Enabled = false }).SendAsync();

        Assert.Equal((int?)1, _sent.Single().Snakes);
    }
}
