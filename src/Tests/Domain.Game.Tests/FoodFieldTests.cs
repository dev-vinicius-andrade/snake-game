using Domain.Game.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Tests;

/// <summary>The foods of a room filed by where they lie: a look near a point finds what is there, whatever was added, removed or moved.</summary>
public sealed class FoodFieldTests
{
    private readonly FoodField _field = new();

    private Food Add(double x, double y)
    {
        var food = new Food(Guid.NewGuid()) { Position = new PointAxis { X = x, Y = y }, Color = new Color("#fff", "#fff") };
        _field.Add(food.Guid, food);
        return food;
    }

    private List<IFood> Near(double x, double y, double reach)
    {
        var found = new List<IFood>();
        _field.Near(x, y, reach, found);
        return found;
    }

    [Fact]
    public void Near_FindsEveryFoodWithinReach_AlsoAcrossCells()
    {
        var here = Add(100, 100);
        var nextCell = Add(FoodField.Cell + 5, 100);
        var far = Add(2000, 2000);

        var found = Near(FoodField.Cell - 5, 100, 30);

        Assert.Contains(here, found);
        Assert.Contains(nextCell, found);
        Assert.DoesNotContain(far, found);
    }

    [Fact]
    public void Near_FindsFoodsAtNegativePositions()
    {
        var food = Add(-10, -10);

        Assert.Contains(food, Near(5, 5, 30));
    }

    [Fact]
    public void Near_AReachLargerThanTheRoom_FindsEverything()
    {
        var foods = new[] { Add(0, 0), Add(3000, 100), Add(5700, 3200) };

        Assert.Equal(foods.OrderBy(food => food.Guid), Near(2000, 1000, 1e9).OrderBy(food => food.Guid));
    }

    [Fact]
    public void Remove_TakesTheFoodOutOfTheGridToo()
    {
        var food = Add(100, 100);

        Assert.True(_field.Remove(food.Guid));

        Assert.Empty(Near(100, 100, 30));
        Assert.False(_field.ContainsKey(food.Guid));
        Assert.False(_field.Remove(food.Guid));
    }

    [Fact]
    public void Remove_AFoodThatWasMovedWithoutTelling_IsStillTakenOut()
    {
        var food = Add(100, 100);
        food.Position = new PointAxis { X = 3000, Y = 3000 };

        _field.Remove(food.Guid);

        Assert.Empty(Near(100, 100, 30));
        Assert.Empty(Near(3000, 3000, 30));
    }

    [Fact]
    public void Moved_FilesTheFoodWhereItIsNow()
    {
        var food = Add(100, 100);
        food.Position = new PointAxis { X = 3000, Y = 3000 };

        _field.Moved(food);

        Assert.Empty(Near(100, 100, 30));
        Assert.Contains(food, Near(3000, 3000, 30));
    }

    [Fact]
    public void Moved_AFoodThatIsNotInTheRoom_IsNotBroughtBack()
    {
        var food = Add(100, 100);
        _field.Remove(food.Guid);

        _field.Moved(food);

        Assert.Empty(Near(100, 100, 30));
        Assert.Empty(_field);
    }

    [Fact]
    public void Clear_EmptiesTheGridToo()
    {
        Add(100, 100);
        Add(900, 900);

        _field.Clear();

        Assert.Empty(_field);
        Assert.Empty(Near(500, 500, 1e6));
    }

    [Fact]
    public void Add_TheSameIdTwice_Throws_AndTheIndexerReplaces()
    {
        var food = Add(100, 100);
        var other = new Food(food.Guid) { Position = new PointAxis { X = 900, Y = 900 }, Color = new Color("#fff", "#fff") };

        Assert.Throws<ArgumentException>(() => _field.Add(food.Guid, other));
        _field[food.Guid] = other;

        Assert.Single(_field);
        Assert.Empty(Near(100, 100, 30));
        Assert.Contains(other, Near(900, 900, 30));
    }

    [Fact]
    public async Task AddAndRemoveFromSeveralThreads_KeepsTheGridAndTheDictionaryTheSame()
    {
        var kept = new List<Food>();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            var random = new Random(worker);
            for (var step = 0; step < 500; step++)
            {
                var food = new Food(Guid.NewGuid()) { Position = new PointAxis { X = random.Next(5760), Y = random.Next(3240) }, Color = new Color("#fff", "#fff") };
                _field.Add(food.Guid, food);
                if (step % 2 == 0) _field.Remove(food.Guid);
                else lock (kept) kept.Add(food);
            }
        })));

        Assert.Equal(kept.Count, _field.Count);
        Assert.Equal(kept.Select(food => food.Guid).Order(), Near(0, 0, 1e9).Select(food => food.Guid).Order());
    }
}
