using Domain.Game.Entities;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Tests;

/// <summary>The body of a snake kept as plain points and read as the list of positions it always was.</summary>
public sealed class PointPathTests
{
    private static PointPath Path(params (double X, double Y)[] points) => new(points.Select(point => new Point(point.X, point.Y)).ToArray());

    [Fact]
    public void ReadsLikeAListOfPositions()
    {
        IList<IPointAxis> path = Path((1, 2), (3, 4), (5, 6));

        Assert.Equal(3, path.Count);
        Assert.Equal((5, 6), (path[^1].X, path[^1].Y));
        Assert.Equal(new[] { (1.0, 2.0), (3.0, 4.0), (5.0, 6.0) }, path.Select(point => (point.X, point.Y)));
        Assert.Equal(1, path.IndexOf(new PointAxis { X = 3, Y = 4 }));
        Assert.DoesNotContain(new PointAxis { X = 9, Y = 9 }, path);
    }

    [Fact]
    public void APointCanBeReplaced_ButTheLengthCannotChange()
    {
        var path = Path((1, 2), (3, 4));

        path[1] = new PointAxis { X = 30, Y = 40 };

        Assert.Equal(new Point(30, 40), path.Points[1]);
        Assert.Throws<NotSupportedException>(() => path.Add(new PointAxis()));
        Assert.Throws<NotSupportedException>(() => path.RemoveAt(0));
        Assert.Throws<NotSupportedException>(() => path.Clear());
    }

    [Fact]
    public void Bounds_AreTheBoxAroundThePoints()
    {
        var path = Path((10, 50), (-5, 20), (40, 35));

        Assert.Equal(new PathBounds(-5, 20, 40, 50), path.Bounds);
    }

    [Fact]
    public void Bounds_FollowAPointThatWasReplaced()
    {
        var path = Path((0, 0), (10, 10));
        Assert.Equal(new PathBounds(0, 0, 10, 10), path.Bounds);

        path[1] = new PointAxis { X = 100, Y = -100 };

        Assert.Equal(new PathBounds(0, -100, 100, 0), path.Bounds);
    }

    [Fact]
    public void Bounds_OfAnEmptyPath_AreNone()
    {
        Assert.Null(Path().Bounds);
    }

    [Theory]
    [InlineData(5, 5, 0, true)]
    [InlineData(-3, 5, 3, true)]
    [InlineData(-3.1, 5, 3, false)]
    [InlineData(5, 13.1, 3, false)]
    [InlineData(13, 13, 3, true)]
    public void IsWithin_TellsWhetherAPointIsWithinReachOfTheBox(double x, double y, double reach, bool expected)
    {
        Assert.Equal(expected, new PathBounds(0, 0, 10, 10).IsWithin(x, y, reach));
    }
}
