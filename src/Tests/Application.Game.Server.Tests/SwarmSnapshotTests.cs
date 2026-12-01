using System.Text.Json;
using Application.Game.Server.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>The swarm of a survival room on the wire (docs/SURVIVAL_MODE.md, section 6): the flat list <c>en</c>, and nothing of it in a normal room.</summary>
public sealed class SwarmSnapshotTests
{
    private static readonly JsonSerializerOptions Options = GameJsonOptions.Create();
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly IGameState _state = Substitute.For<IGameState>();
    private readonly Dictionary<Guid, IPlayer> _players = new();
    private readonly Dictionary<Guid, IFood> _foods = new();
    private readonly Dictionary<Guid, IObstacle> _obstacles = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, WorldStrike> _strikes = new();

    public SwarmSnapshotTests()
    {
        var room = Substitute.For<IRoom>();
        room.Guid.Returns(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        room.Width.Returns(1920);
        room.Height.Returns(1080);
        _state.Room.Returns(room);
        _state.Players.Returns(_players);
        _state.Foods.Returns(_foods);
        _state.Obstacles.Returns(_obstacles);
        _state.Strikes.Returns(_strikes);
    }

    private static IPointAxis Point(double x, double y)
    {
        var point = Substitute.For<IPointAxis>();
        point.X.Returns(x);
        point.Y.Returns(y);
        return point;
    }

    private IPlayer AddPlayer(string guid, string name, params (double X, double Y)[] path)
    {
        var player = Substitute.For<IPlayer>();
        player.Guid.Returns(Guid.Parse(guid));
        player.Id.Returns("conn-" + name);
        player.Name.Returns(name);
        player.IsAlive.Returns(true);
        var colour = Substitute.For<IColor>();
        colour.FillColor.Returns("#aa5500");
        player.BackgroundColor.Returns(colour);
        player.CurrentDirection.Returns(Direction.Right);
        player.Perks.Returns(new List<string>());
        player.Score.Returns(12);
        var points = path.Select(p => Point(p.X, p.Y)).ToList();
        player.Path.Returns(points);
        _players[player.Guid] = player;
        return player;
    }

    private void AddShot(string guid, IPlayer owner, double x, double y)
    {
        var shot = Substitute.For<IObstacle>();
        shot.Guid.Returns(Guid.Parse(guid));
        var position = Point(x, y);
        shot.CurrentPosition.Returns(position);
        shot.Size.Returns(15);
        var ownerGuid = owner.Guid;
        var by = Substitute.For<ITrackableId>();
        by.Guid.Returns(ownerGuid);
        shot.CreatedyBy.Returns(by);
        _obstacles[shot.Guid] = shot;
    }

    /// <summary>A room of today, as a player with a screen is sent it: pinned to the byte, so the swarm changes nothing of it.</summary>
    [Fact]
    public void ANormalRoom_IsSentByteForByteAsBefore()
    {
        var me = AddPlayer("22222222-2222-2222-2222-222222222222", "ana", (100, 100), (115, 100), (130, 100));
        AddPlayer("33333333-3333-3333-3333-333333333333", "rui", (300, 200), (315, 200));
        AddShot("44444444-4444-4444-4444-444444444444", me, 160.25, 100.5);
        var whole = SnapshotBuilder.Build(_state, Now, includeFoods: false, gameMs: 4000);

        var mine = SnapshotBuilder.ForViewer(whole, _state, me, new ViewArea(130, 100, 650, 450, 1920, 1080));

        Assert.Equal(NormalRoomJson, JsonSerializer.Serialize(mine, Options));
    }

    /// <summary>Written by the code of before the swarm (commit 64f81c4), and never to be changed by it.</summary>
    private const string NormalRoomJson =
        """{"room":{"guid":"11111111-1111-1111-1111-111111111111","width":1920,"height":1080},"snakes":[{"guid":"22222222-2222-2222-2222-222222222222","id":"conn-ana","name":"ana","score":12,"color":"#aa5500","direction":"right","pd":[1000,1000,150,0,150,0]},{"guid":"33333333-3333-3333-3333-333333333333","id":"conn-rui","name":"rui","score":12,"color":"#aa5500","direction":"right","pd":[3000,2000,150,0]}],"shots":[{"guid":"44444444-4444-4444-4444-444444444444","x":160.3,"y":100.5,"size":15,"owner":"22222222-2222-2222-2222-222222222222"}],"t":4000}""";
}
