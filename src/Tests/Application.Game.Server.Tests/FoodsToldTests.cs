using Application.Game.Server.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;

namespace Application.Game.Server.Tests;

public sealed class FoodsToldTests
{
    private readonly FoodsTold _told = new();
    private readonly Dictionary<Guid, SnapshotFood> _now = new();
    private int _signature;

    private Guid Add(int x, int y, string color = "#12ab34")
    {
        var guid = Guid.NewGuid();
        _now[guid] = new SnapshotFood { X = x, Y = y, Color = color };
        _signature++;
        return guid;
    }

    private void Remove(Guid guid)
    {
        _now.Remove(guid);
        _signature++;
    }

    private FoodsEvent? News(bool asChanges = true, string connection = "c1")
        => _told.News(connection, _signature, () => new Dictionary<Guid, SnapshotFood>(_now), asChanges);

    private void Fill(int count)
    {
        for (var i = 0; i < count; i++) Add(i * 10, 5);
    }

    [Fact]
    public void News_TheFirstTime_IsEveryFood()
    {
        Add(10, 20);
        Add(30, 40);

        var news = News();

        Assert.Equal(new[] { 10, 30 }, news!.Foods!.Select(food => food.X).Order());
        Assert.Null(news.Add);
        Assert.Null(news.Del);
    }

    [Fact]
    public void News_WhenNothingChanged_IsNone()
    {
        Add(10, 20);
        News();

        Assert.Null(News());
    }

    [Fact]
    public void News_WhenNothingChanged_DoesNotLookAtTheFoods()
    {
        Add(10, 20);
        News();

        Assert.Null(_told.News("c1", _signature, () => throw new InvalidOperationException("looked"), true));
    }

    [Fact]
    public void News_AfterAFoodAppeared_IsThatFoodOnly()
    {
        Fill(10);
        News();
        Add(500, 600, "#ff0000");

        var news = News();

        Assert.Null(news!.Foods);
        Assert.Null(news.Del);
        Assert.Equal(new SnapshotFood { X = 500, Y = 600, Color = "#ff0000" }, Assert.Single(news.Add!));
    }

    [Fact]
    public void News_AfterAFoodWasEaten_IsWhereItWas()
    {
        Fill(10);
        var eaten = Add(500, 600);
        News();
        Remove(eaten);

        var news = News();

        Assert.Null(news!.Foods);
        Assert.Null(news.Add);
        Assert.Equal(new[] { 500, 600 }, news.Del);
    }

    [Fact]
    public void News_AfterAFoodMoved_TakesItFromWhereItWasAndPutsItWhereItIs()
    {
        Fill(10);
        var pulled = Add(500, 600);
        News();
        _now[pulled] = new SnapshotFood { X = 510, Y = 600, Color = "#12ab34" };
        _signature++;

        var news = News();

        Assert.Equal(new[] { 500, 600 }, news!.Del);
        Assert.Equal(510, Assert.Single(news.Add!).X);
    }

    [Fact]
    public void News_WhenMostOfTheFoodsChanged_IsEveryFood()
    {
        var first = Add(10, 20);
        var second = Add(30, 40);
        News();
        Remove(first);
        Remove(second);
        Add(50, 60);

        var news = News();

        Assert.Equal(50, Assert.Single(news!.Foods!).X);
        Assert.Null(news.Add);
        Assert.Null(news.Del);
    }

    [Fact]
    public void News_ForAConnectionThatDoesNotTakeChanges_IsEveryFoodEachTime()
    {
        Fill(10);
        News(asChanges: false);
        Add(500, 600);

        var news = News(asChanges: false);

        Assert.Equal(11, news!.Foods!.Count);
        Assert.Null(news.Add);
    }

    [Fact]
    public void News_IsKeptForEachConnection()
    {
        Fill(10);
        News(connection: "c1");
        Add(500, 600);

        Assert.Equal(11, News(connection: "c2")!.Foods!.Count);
        Assert.Single(News(connection: "c1")!.Add!);
    }

    [Fact]
    public void Forget_MakesTheNextNewsEveryFood()
    {
        Fill(10);
        News();

        _told.Forget("c1");

        Assert.Equal(10, News()!.Foods!.Count);
    }

    private static SnapshotFood Food(int x, int y) => new() { X = x, Y = y, Color = "#12ab34" };

    [Fact]
    public void Merged_AListAfterAnything_IsTheList()
    {
        var waiting = new FoodsEvent { Add = [Food(1, 1)] };
        var next = new FoodsEvent { Foods = [Food(2, 2)] };

        Assert.Same(next, FoodsTold.Merged(waiting, next));
    }

    [Fact]
    public void Merged_ChangesAfterAList_IsTheListWithTheChangesDone()
    {
        var waiting = new FoodsEvent { Foods = [Food(1, 1), Food(2, 2)] };
        var next = new FoodsEvent { Add = [Food(3, 3)], Del = [1, 1] };

        var merged = FoodsTold.Merged(waiting, next);

        Assert.Equal(new[] { Food(2, 2), Food(3, 3) }, merged.Foods);
        Assert.Null(merged.Add);
        Assert.Null(merged.Del);
    }

    [Fact]
    public void Merged_ChangesAfterChanges_AreBothInOrder()
    {
        var waiting = new FoodsEvent { Add = [Food(1, 1)], Del = [9, 9] };
        var next = new FoodsEvent { Add = [Food(2, 2)], Del = [8, 8] };

        var merged = FoodsTold.Merged(waiting, next);

        Assert.Null(merged.Foods);
        Assert.Equal(new[] { Food(1, 1), Food(2, 2) }, merged.Add);
        Assert.Equal(new[] { 9, 9, 8, 8 }, merged.Del);
    }

    [Fact]
    public void Merged_AFoodThatCameAndWentWhileWaiting_IsNotToldOf()
    {
        var waiting = new FoodsEvent { Add = [Food(1, 1), Food(2, 2)] };
        var next = new FoodsEvent { Del = [1, 1] };

        var merged = FoodsTold.Merged(waiting, next);

        Assert.Equal(new[] { Food(2, 2) }, merged.Add);
        Assert.Null(merged.Del);
    }
}
