using Application.Game.Server.Services;
using Domain.Game.Entities;
using Domain.Game.Extensions;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;
using Library.Commons.Game.Server.Extensions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>
/// A player is told of the foods of its view from the changes the room keeps (<see cref="FoodsTold.NewsOf"/>). Whatever happens to the
/// foods and wherever the view goes, a client that does what the messages say must end up with exactly the foods of its view.
/// </summary>
public sealed class FoodsNewsTests
{
    private const int Width = 5760;
    private const int Height = 3240;
    private const string Connection = "conn";

    private readonly IGameState _state;
    private readonly FoodField _field;
    private readonly FoodsTold _told = new();
    private readonly Random _random = new(11);
    /// <summary>What the client shows: the places of its foods, as the site keeps them (a food is known by its place).</summary>
    private readonly List<(int X, int Y)> _client = new();

    public FoodsNewsTests()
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
        var room = provider.GetRequiredService<IRoomsService>().CreateRoom();
        _state = provider.GetRequiredService<IGameStateService>().GetGameState(room)!;
        _field = Assert.IsType<FoodField>(_state.Foods);
    }

    private static IPointAxis At(double x, double y)
    {
        var position = Substitute.For<IPointAxis>();
        position.X.Returns(x);
        position.Y.Returns(y);
        return position;
    }

    private IFood Add(double x, double y, FoodKind kind = FoodKind.Normal)
    {
        var food = Substitute.For<IFood>();
        food.Guid.Returns(Guid.NewGuid());
        food.Kind.Returns(kind);
        food.Value.Returns(1);
        food.Position = At(x, y);
        var color = Substitute.For<IColor>();
        color.FillColor.Returns("#ffffff");
        food.Color.Returns(color);
        _state.Foods.Add(food.Guid, food);
        return food;
    }

    private static double Wrapped(double value, double size) => (value % size + size) % size;

    private void Move(IFood food, double x, double y)
    {
        food.Position = At(x, y);
        _field.Moved(food);
    }

    private static ViewArea View(double x, double y, double halfWidth = 800, double halfHeight = 560)
        => new ViewArea(x, y, halfWidth, halfHeight, Width, Height).SnappedTo(240);

    /// <summary>Does to the client's foods what the site does with a message: every food, or the ones that went and then the ones that came.</summary>
    private void Deliver(FoodsEvent? news)
    {
        if (news is null) return;
        if (news.Foods is not null)
        {
            _client.Clear();
            _client.AddRange(news.Foods.Select(food => (food.X, food.Y)));
            return;
        }
        var del = news.Del ?? [];
        for (var index = 0; index + 1 < del.Count; index += 2)
            Assert.True(_client.Remove((del[index], del[index + 1])), $"Told that a food went from {del[index]},{del[index + 1]}, where the client has none.");
        _client.AddRange((news.Add ?? []).Select(food => (food.X, food.Y)));
    }

    private IEnumerable<(int X, int Y)> Expected(ViewArea view)
        => _state.Foods.Values
            .Where(food => food.Kind == FoodKind.Prize || view.Sees(food.Position.X, food.Position.Y))
            .Select(food => ((int)Math.Round(food.Position.X), (int)Math.Round(food.Position.Y)))
            .Order();

    private void TellAndCheck(ViewArea view)
    {
        Deliver(_told.NewsOf(Connection, _state, view, asChanges: true));
        Assert.Equal(Expected(view), _client.Order());
    }

    [Fact]
    public void TheFirstTime_EveryFoodOfTheViewIsTold_AndThenNothingUntilSomethingChanges()
    {
        Add(2800, 1600);
        Add(100, 100);
        var view = View(2880, 1620);

        var first = _told.NewsOf(Connection, _state, view, asChanges: true);

        Assert.Equal(new[] { (2800, 1600) }, first!.Foods!.Select(food => (food.X, food.Y)));
        Assert.Null(_told.NewsOf(Connection, _state, view, asChanges: true));
    }

    [Fact]
    public void AFoodThatAppearsOrGoesInTheView_IsToldAsAChange_AndOneOutsideItIsNot()
    {
        var eaten = Add(2800, 1600);
        var view = View(2880, 1620);
        _told.NewsOf(Connection, _state, view, asChanges: true);

        Add(2900, 1700);
        Add(100, 100);
        _state.Foods.Remove(eaten.Guid);
        var news = _told.NewsOf(Connection, _state, view, asChanges: true)!;

        Assert.Null(news.Foods);
        Assert.Equal(new[] { 2800, 1600 }, news.Del);
        Assert.Equal(new[] { (2900, 1700) }, news.Add!.Select(food => (food.X, food.Y)));

        Add(200, 200);
        Assert.Null(_told.NewsOf(Connection, _state, view, asChanges: true));
    }

    [Fact]
    public void AFoodMovedSeveralTimesBetweenTwoMessages_IsToldOnce_FromWhereThePlayerHasItToWhereItIs()
    {
        var food = Add(2800, 1600);
        var view = View(2880, 1620);
        _told.NewsOf(Connection, _state, view, asChanges: true);

        Move(food, 2806, 1600);
        Move(food, 2812, 1600);
        Move(food, 2818, 1600);
        var news = _told.NewsOf(Connection, _state, view, asChanges: true)!;

        Assert.Equal(new[] { 2800, 1600 }, news.Del);
        Assert.Equal(new[] { (2818, 1600) }, news.Add!.Select(told => (told.X, told.Y)));
    }

    [Fact]
    public void AFoodThatAppearsAndIsEatenBetweenTwoMessages_IsNotToldAtAll()
    {
        var view = View(2880, 1620);
        _told.NewsOf(Connection, _state, view, asChanges: true);

        var food = Add(2800, 1600);
        _state.Foods.Remove(food.Guid);

        Assert.Null(_told.NewsOf(Connection, _state, view, asChanges: true));
    }

    [Fact]
    public void APrize_IsToldWhereverItLies_AndWhenItGoes()
    {
        var view = View(2880, 1620);
        _told.NewsOf(Connection, _state, view, asChanges: true);

        var prize = Add(100, 100, FoodKind.Prize);
        var came = _told.NewsOf(Connection, _state, view, asChanges: true)!;
        _state.Foods.Remove(prize.Guid);
        var went = _told.NewsOf(Connection, _state, view, asChanges: true)!;

        Assert.Equal(1, Assert.Single(came.Add!).Kind);
        Assert.Equal(new[] { 100, 100 }, went.Del);
    }

    [Fact]
    public void WhenTheViewMoves_TheFoodsThatCameIntoItAndWentOutOfItAreTold_TheOnesInBothAreNot()
    {
        Add(2200, 1600); // only in the first view
        Add(3000, 1600); // in both
        Add(3900, 1600); // only in the second
        var first = View(2400, 1620);
        var second = View(3400, 1620);
        TellAndCheck(first);

        var news = _told.NewsOf(Connection, _state, second, asChanges: true)!;

        Assert.Null(news.Foods);
        Assert.Equal(new[] { 2200, 1600 }, news.Del);
        Assert.Equal(new[] { (3900, 1600) }, news.Add!.Select(food => (food.X, food.Y)));
    }

    [Fact]
    public void WhenTheFoodsAreAllCleared_OrTooMuchHappenedSinceTheLastMessage_EveryFoodIsToldAgain()
    {
        var view = View(2880, 1620);
        Add(2800, 1600);
        TellAndCheck(view);

        _state.Foods.Clear();
        Add(2900, 1700);
        var afterClear = _told.NewsOf(Connection, _state, view, asChanges: true)!;
        Assert.Equal(new[] { (2900, 1700) }, afterClear.Foods!.Select(food => (food.X, food.Y)));

        for (var change = 0; change <= FoodField.ChangesKept; change++) _state.Foods.Remove(Add(50, 50).Guid);
        Add(3000, 1500);
        var afterMany = _told.NewsOf(Connection, _state, view, asChanges: true)!;
        Assert.Equal(new[] { (2900, 1700), (3000, 1500) }, afterMany.Foods!.Select(food => (food.X, food.Y)).Order());
    }

    [Fact]
    public void AConnectionThatWasForgotten_IsToldEveryFoodAgain()
    {
        Add(2800, 1600);
        var view = View(2880, 1620);
        _told.NewsOf(Connection, _state, view, asChanges: true);

        _told.Forget(Connection);

        Assert.NotNull(_told.NewsOf(Connection, _state, view, asChanges: true)!.Foods);
    }

    [Fact]
    public void AConnectionThatDoesNotTakeChanges_OrHasNoView_IsToldTheOlderWay()
    {
        Add(2800, 1600);
        Add(100, 100);

        Assert.Equal(2, _told.NewsOf("no-view", _state, null, asChanges: true)!.Foods!.Count);
        Assert.Single(_told.NewsOf("whole-lists", _state, View(2880, 1620), asChanges: false)!.Foods!);
        Add(2900, 1700);
        Assert.Equal(2, _told.NewsOf("whole-lists", _state, View(2880, 1620), asChanges: false)!.Foods!.Count);
    }

    [Fact]
    public void WhateverHappensToTheFoodsAndTheView_AClientThatFollowsTheMessagesHasTheFoodsOfItsView()
    {
        var foods = new List<IFood>();
        for (var index = 0; index < 400; index++) foods.Add(Add(_random.Next(Width), _random.Next(Height)));
        foods.Add(Add(300, 300, FoodKind.Prize));
        var (centerX, centerY) = (2880.0, 1620.0);
        FoodsEvent? waiting = null;

        for (var round = 0; round < 3000; round++)
        {
            // A head that runs through the room, over its edges, with foods eaten, dropped and pulled around it.
            centerX = (centerX + 37) % Width;
            centerY = (centerY + 23) % Height;
            for (var change = _random.Next(6); change > 0; change--)
            {
                var pick = foods.Count > 0 ? foods[_random.Next(foods.Count)] : null;
                switch (_random.Next(10))
                {
                    case < 3:
                        // Around the head, the short way round: a food lies in the room.
                        foods.Add(Add(Wrapped(centerX + _random.Next(-1200, 1200), Width), Wrapped(centerY + _random.Next(-900, 900), Height), _random.Next(40) == 0 ? FoodKind.Prize : FoodKind.Normal));
                        break;
                    case < 5 when pick is not null:
                        _state.Foods.Remove(pick.Guid);
                        foods.Remove(pick);
                        break;
                    case < 9 when pick is not null:
                        Move(pick, pick.Position.X + _random.Next(-6, 7), pick.Position.Y + _random.Next(-6, 7));
                        break;
                    case 9 when round % 500 == 499:
                        _state.Foods.Clear();
                        foods.Clear();
                        break;
                }
            }
            var view = View(centerX, centerY);
            var news = _told.NewsOf(Connection, _state, view, asChanges: true);
            // A slow connection: a message waits and the next one is merged into it, as the sender does.
            if (round % 7 == 3)
            {
                waiting = waiting is null || news is null ? waiting ?? news : FoodsTold.Merged(waiting, news);
                continue;
            }
            if (waiting is not null && news is not null) news = FoodsTold.Merged(waiting, news);
            Deliver(news ?? waiting);
            waiting = null;
            Assert.Equal(Expected(view), _client.Order());
        }
    }
}
