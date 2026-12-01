using System.Text.Json;
using Application.Game.Server.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>The heads of the snakes of a room as the coarse, sorted list the minimap is drawn from (docs/GAME_DESIGN.md, the minimap).</summary>
public sealed class MinimapHeadsTests
{
    private static readonly JsonSerializerOptions Options = GameJsonOptions.Create();
    private readonly IGameState _state = Substitute.For<IGameState>();
    private readonly Dictionary<Guid, IPlayer> _players = new();

    public MinimapHeadsTests()
    {
        var room = Substitute.For<IRoom>();
        room.Guid.Returns(Guid.NewGuid());
        room.Width.Returns(6400);
        room.Height.Returns(3600);
        _state.Room.Returns(room);
        _state.Players.Returns(_players);
        _state.Foods.Returns(new Dictionary<Guid, IFood>());
        _state.Obstacles.Returns(new Dictionary<Guid, IObstacle>());
    }

    private static IPointAxis Point(double x, double y)
    {
        var point = Substitute.For<IPointAxis>();
        point.X.Returns(x);
        point.Y.Returns(y);
        return point;
    }

    private void Add(string id, double headX, double headY, bool alive = true, bool protectedNow = false, string name = "n")
    {
        var player = Substitute.For<IPlayer>();
        player.Guid.Returns(Guid.NewGuid());
        player.Id.Returns(id);
        player.Name.Returns(name);
        player.IsAlive.Returns(alive);
        DateTimeOffset? until = protectedNow ? DateTimeOffset.UtcNow.AddSeconds(3) : null;
        player.ProtectedUntil.Returns(until);
        var path = new List<IPointAxis> { Point(headX - 30, headY), Point(headX - 15, headY), Point(headX, headY) };
        player.Path.Returns(path);
        _players[player.Guid] = player;
    }

    /// <summary>The cells in the list, in the order it has them: the first number is the columns, the rest steps up from 0.</summary>
    private static List<int> Cells(List<int> list)
    {
        var cells = new List<int>();
        var at = 0;
        foreach (var step in list.Skip(1))
        {
            at += step;
            cells.Add(at);
        }
        return cells;
    }

    [Fact]
    public void Of_NobodyAlive_SaysNothing()
    {
        Add("c1", 100, 100, alive: false);

        Assert.Null(MinimapHeads.Of(_state));
    }

    [Fact]
    public void Of_StartsWithTheColumnsOfTheGrid_AndHasOneEntryPerLivingSnake()
    {
        Add("c1", 100, 100);
        Add("c2", 3000, 2000);
        Add("c3", 6000, 3500);
        Add("c4", 50, 50, alive: false);

        var list = MinimapHeads.Of(_state)!;

        Assert.Equal(MinimapHeads.Columns, list[0]);
        Assert.Equal(1 + 3, list.Count);
    }

    [Fact]
    public void Of_PutsAHeadInTheCellOfAGridAsWideAsTheRoomOver64()
    {
        // 6400 wide: a cell is 100 units across, and as high.
        Add("c1", 250, 130);

        var cells = Cells(MinimapHeads.Of(_state)!);

        Assert.Equal([1 * MinimapHeads.Columns + 2], cells);
    }

    [Fact]
    public void Of_WrapsAHeadThatIsPastTheEdgeOfTheRoom()
    {
        Add("c1", 6400 + 250, -70);

        var cells = Cells(MinimapHeads.Of(_state)!);

        // x 250 is column 2; y -70 wraps to 3530, row 35.
        Assert.Equal([35 * MinimapHeads.Columns + 2], cells);
    }

    [Fact]
    public void Of_KeepsEveryCellInsideTheGrid()
    {
        Add("c1", 6399.9, 3599.9);
        Add("c2", 0, 0);

        var cells = Cells(MinimapHeads.Of(_state)!);

        Assert.All(cells, cell => Assert.InRange(cell, 0, MinimapHeads.Columns * 36 - 1));
    }

    [Fact]
    public void Of_ListsTheCellsInOrderWhoeverComesFirst_SoTheOrderTellsNothing()
    {
        Add("bot:7", 5000, 3000);
        Add("conn-a", 100, 100);
        Add("bot:2", 3000, 1500);
        var first = MinimapHeads.Of(_state)!;

        // The same snakes joined the other way round.
        var again = new Dictionary<Guid, IPlayer>(_players.Reverse());
        _state.Players.Returns(again);
        var second = MinimapHeads.Of(_state)!;

        Assert.Equal(first, second);
        Assert.Equal(Cells(first).OrderBy(c => c), Cells(first));
    }

    [Fact]
    public void Of_ABotAndAPersonAtTheSamePlaceAreTheSameEntry()
    {
        Add("conn-person", 1234, 2345, name: "Ana");
        var person = MinimapHeads.Of(_state)!;
        _players.Clear();
        Add("bot:1", 1234, 2345, name: "Zed");
        var bot = MinimapHeads.Of(_state)!;

        Assert.Equal(person, bot);
    }

    [Fact]
    public void Of_ASnakeUnderBirthProtectionIsADotLikeAnyOther()
    {
        Add("conn-a", 1234, 2345, protectedNow: true);
        var shielded = MinimapHeads.Of(_state)!;
        _players.Clear();
        Add("conn-a", 1234, 2345);

        Assert.Equal(MinimapHeads.Of(_state), shielded);
    }

    [Fact]
    public void Of_MixedKinds_HasOneEntryPerLivingSnakeAndNothingElseAboutIt()
    {
        Add("conn-a", 100, 100, name: "Ana");
        Add("bot:1", 3000, 100, name: "Bia");
        Add("bot:2", 3000, 100, name: "Caio", protectedNow: true);
        Add("conn-b", 5000, 3000, name: "Dani", alive: false);

        var list = MinimapHeads.Of(_state)!;

        // The columns and one whole number a snake: three snakes, so four numbers, two of them in the same cell.
        Assert.Equal(4, list.Count);
        var json = JsonSerializer.Serialize(list);
        Assert.DoesNotContain("bot", json);
        Assert.DoesNotContain("Ana", json);
        Assert.Contains(0, Cells(list).Zip(Cells(list).Skip(1), (a, b) => b - a));
    }

    [Fact]
    public void ASnapshotWithoutIt_IsWhatItAlwaysWas()
    {
        Add("conn-a", 100, 100);
        var plain = JsonSerializer.Serialize(SnapshotBuilder.Build(_state, gameMs: 1000), Options);

        Assert.DoesNotContain("\"mm\"", plain);
        var with = JsonSerializer.Serialize(SnapshotBuilder.Build(_state, gameMs: 1000) with { Mm = MinimapHeads.Of(_state) }, Options);
        Assert.Contains("\"mm\":[64,", with);
        // Without the field, what is left is the same bytes.
        var stripped = with.Replace(",\"mm\":" + JsonSerializer.Serialize(MinimapHeads.Of(_state)), "");
        Assert.Equal(plain, stripped);
    }

    [Fact]
    public void AViewerSnapshotKeepsTheList()
    {
        Add("conn-a", 100, 100);
        var viewer = _players.Values.First();
        var whole = SnapshotBuilder.Build(_state) with { Mm = MinimapHeads.Of(_state) };
        var area = new ViewArea(100, 100, 960, 540, 6400, 3600);

        var mine = SnapshotBuilder.ForViewer(whole, _state, viewer, area);

        Assert.Same(whole.Mm, mine.Mm);
    }

    [Fact]
    public void TheGate_OpensAboutTwiceASecond_ForEachRoomOnItsOwn()
    {
        var gate = new MinimapGate();
        var room = Guid.NewGuid();
        var other = Guid.NewGuid();

        Assert.True(gate.IsDue(room, 1000));
        Assert.False(gate.IsDue(room, 1033));
        Assert.False(gate.IsDue(room, 1466));
        Assert.True(gate.IsDue(room, 1500));
        Assert.False(gate.IsDue(room, 1533));
        Assert.True(gate.IsDue(other, 1033));
    }

    [Fact]
    public void TheGate_ForgetsAClosedRoom()
    {
        var gate = new MinimapGate();
        var room = Guid.NewGuid();
        Assert.True(gate.IsDue(room, 1000));

        gate.Forget(room);

        Assert.True(gate.IsDue(room, 1010));
    }

    [Fact]
    public void ThirtySnakes_AreAboutOneHundredAndTwentyBytesOfJson()
    {
        var random = new Random(7);
        for (var i = 0; i < 30; i++) Add(i % 3 == 0 ? $"bot:{i}" : $"conn-{i}", random.NextDouble() * 6400, random.NextDouble() * 3600);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(MinimapHeads.Of(_state)).Length;

        Assert.InRange(bytes, 60, 200);
    }
}
