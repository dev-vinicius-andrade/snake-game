using Application.Game.Server.Services;
using Domain.Game.Entities;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>
/// The foods a player is told of are looked up on the grid of the room, not by walking every food. Whatever the view, the answer must be
/// the one the walk gives: the foods in the view, the short way round the world, and every prize.
/// </summary>
public sealed class FoodsOfAViewTests
{
    private const int Width = 5760;
    private const int Height = 3240;

    private readonly IGameState _state;
    private readonly IRoom _room;
    private readonly Random _random = new(7);

    public FoodsOfAViewTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddSingleton(TimeProvider.System);
        services.AddGameServices(worldEventOptions: new WorldEventOptions { Enabled = false }, botOptions: new BotOptions { Enabled = false });
        services.AddGameState();
        services.AddRooms();
        services.AddPlayers();
        services.AddPlayerRooms();
        services.AddSingleton(Substitute.For<IManagementApiService>());
        services.Configure<ServerConfiguration>(server => server.RoomsConfiguration = new RoomsConfiguration
        {
            MaxRooms = 2, MaxPlayersPerRoom = 20, MaxFoods = 450, Width = Width, Height = Height
        });
        var provider = services.BuildServiceProvider();
        var games = provider.GetRequiredService<IGameStateService>();
        _room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        _state = games.GetGameState(_room)!;
        for (var index = 0; index < 450; index++) games.GenerateFood(_room);
        // On the edges and a little past them, where a view that wraps has to find them, and two prizes far from everything.
        foreach (var (x, y) in new[] { (0, 0), (Width, Height), (Width - 1, 5), (3, Height - 2), (-8, 100), (Width + 6, 1500), (2000, -4), (2000, Height + 9) })
            Add(x, y, FoodKind.Normal);
        Add(100, 100, FoodKind.Prize);
        Add(4000, 2500, FoodKind.Prize);
    }

    private void Add(double x, double y, FoodKind kind)
    {
        var food = Substitute.For<IFood>();
        food.Guid.Returns(Guid.NewGuid());
        food.Kind.Returns(kind);
        food.Value.Returns(1);
        var position = Substitute.For<IPointAxis>();
        position.X.Returns(x);
        position.Y.Returns(y);
        food.Position.Returns(position);
        var color = Substitute.For<IColor>();
        color.FillColor.Returns("#ffffff");
        food.Color.Returns(color);
        _state.Foods.Add(food.Guid, food);
    }

    /// <summary>The same room with its foods in a plain dictionary: what the builder then does is walk them all.</summary>
    private IGameState Walked()
    {
        var walked = Substitute.For<IGameState>();
        walked.Room.Returns(_room);
        walked.Foods.Returns(new Dictionary<Guid, IFood>(_state.Foods));
        return walked;
    }

    private static IEnumerable<Guid> Expected(IGameState state, ViewArea area)
        => state.Foods.Values.Where(food => food.Kind == FoodKind.Prize || area.Sees(food.Position.X, food.Position.Y)).Select(food => food.Guid).Order();

    public static TheoryData<double, double, double, double> Views() => new()
    {
        { 2880, 1620, 800, 560 },   // the middle of the room
        { 10, 10, 800, 560 },       // over the top left corner
        { Width - 10, Height - 10, 800, 560 }, // over the bottom right corner
        { 0, 1620, 800, 560 },      // over the left edge
        { 2880, Height, 800, 560 }, // over the bottom edge
        { 2880, 1620, 3000, 560 },  // wider than the room
        { 2880, 1620, 800, 1700 },  // higher than the room
        { 2880, 1620, 150, 150 },   // smaller than a cell
    };

    [Theory]
    [MemberData(nameof(Views))]
    public void TheFoodsOfAView_AreTheOnesAWalkOfEveryFoodFinds(double centerX, double centerY, double halfWidth, double halfHeight)
    {
        Assert.IsType<FoodField>(_state.Foods);
        var area = new ViewArea(centerX, centerY, halfWidth, halfHeight, Width, Height);

        Assert.Equal(Expected(_state, area), SnapshotBuilder.FoodsById(_state, area).Keys.Order());
        Assert.Equal(SnapshotBuilder.FoodsSignature(Walked(), area), SnapshotBuilder.FoodsSignature(_state, area));
        Assert.Equal(SnapshotBuilder.BuildFoods(Walked(), area).Foods!.Count, SnapshotBuilder.BuildFoods(_state, area).Foods!.Count);
    }

    [Fact]
    public void TheFoodsOfAView_AreTheOnesAWalkFinds_ForManyRandomViews()
    {
        var walked = Walked();
        for (var round = 0; round < 300; round++)
        {
            var area = new ViewArea(
                _random.NextDouble() * Width, _random.NextDouble() * Height, 200 + _random.NextDouble() * 1500, 200 + _random.NextDouble() * 1000, Width, Height)
                .SnappedTo(240);

            Assert.Equal(Expected(_state, area), SnapshotBuilder.FoodsById(_state, area).Keys.Order());
            Assert.Equal(SnapshotBuilder.FoodsSignature(walked, area), SnapshotBuilder.FoodsSignature(_state, area));
        }
    }

    [Fact]
    public void WithoutAView_EveryFoodIsToldOf()
    {
        Assert.Equal(_state.Foods.Count, SnapshotBuilder.FoodsById(_state).Count);
        Assert.Equal(SnapshotBuilder.FoodsSignature(Walked()), SnapshotBuilder.FoodsSignature(_state));
    }

    [Fact]
    public void APrizeThatIsEaten_IsNoLongerToldOf()
    {
        var area = new ViewArea(2880, 1620, 300, 300, Width, Height);
        var prize = _state.Foods.Values.First(food => food.Kind == FoodKind.Prize);
        Assert.Contains(prize.Guid, SnapshotBuilder.FoodsById(_state, area).Keys);

        _state.Foods.Remove(prize.Guid);

        Assert.DoesNotContain(prize.Guid, SnapshotBuilder.FoodsById(_state, area).Keys);
    }
}
