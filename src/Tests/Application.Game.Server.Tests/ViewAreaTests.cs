using Application.Game.Server.Services;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Application.Game.Server.Tests;

public sealed class ViewAreaTests
{
    private static IRoom Room(int width = 6000, int height = 3000)
    {
        var room = Substitute.For<IRoom>();
        room.Width.Returns(width);
        room.Height.Returns(height);
        return room;
    }

    private static IPlayer PlayerAt(params (double X, double Y)[] path)
    {
        var player = Substitute.For<IPlayer>();
        var points = path.Select(at =>
        {
            var point = Substitute.For<IPointAxis>();
            point.X.Returns(at.X);
            point.Y.Returns(at.Y);
            return point;
        }).ToList();
        player.Path.Returns(points);
        return player;
    }

    [Fact]
    public void Of_IsTheScreenAroundTheHeadAndAMargin()
    {
        var area = ViewArea.Of(PlayerAt((10, 10), (3000, 1500)), new ViewSize(1000, 600), Room())!.Value;

        Assert.True(area.Sees(3000 + 500 + ViewArea.Margin, 1500));
        Assert.False(area.Sees(3000 + 500 + ViewArea.Margin + 1, 1500));
        Assert.True(area.Sees(3000, 1500 - 300 - ViewArea.Margin));
        Assert.False(area.Sees(3000, 1500 - 300 - ViewArea.Margin - 1));
    }

    [Fact]
    public void Of_APlayerThatNeverSaidWhatItSees_IsNoArea()
    {
        Assert.Null(ViewArea.Of(PlayerAt((3000, 1500)), null, Room()));
    }

    [Fact]
    public void Of_APlayerWithoutASnake_IsNoArea()
    {
        Assert.Null(ViewArea.Of(PlayerAt(), new ViewSize(1000, 600), Room()));
    }

    [Fact]
    public void Sees_AcrossTheEdgeOfTheWorld_TheShortWayRound()
    {
        var area = ViewArea.Of(PlayerAt((20, 20)), new ViewSize(1000, 600), Room())!.Value;

        Assert.True(area.Sees(5900, 2950));
        Assert.False(area.Sees(3000, 20));
        Assert.False(area.Sees(20, 1500));
    }

    [Fact]
    public void Sees_AScreenAsLargeAsTheRoom_Everything()
    {
        var area = ViewArea.Of(PlayerAt((20, 20)), new ViewSize(3000, 3000), Room(2000, 1000))!.Value;

        Assert.True(area.Sees(1000, 500));
        Assert.True(area.Sees(1999, 999));
    }

    [Fact]
    public void SnappedTo_StaysTheSameWhileTheHeadMovesWithinACell()
    {
        var first = ViewArea.Of(PlayerAt((3010, 1500)), new ViewSize(1000, 600), Room())!.Value.SnappedTo(240);
        var second = ViewArea.Of(PlayerAt((3090, 1530)), new ViewSize(1000, 600), Room())!.Value.SnappedTo(240);

        Assert.Equal(first, second);
    }

    [Fact]
    public void SnappedTo_HoldsAllOfTheAreaItCameFrom()
    {
        var area = ViewArea.Of(PlayerAt((3100, 1600)), new ViewSize(1000, 600), Room())!.Value;
        var snapped = area.SnappedTo(240);

        Assert.True(snapped.Sees(3100 + area.HalfWidth, 1600 + area.HalfHeight));
        Assert.True(snapped.Sees(3100 - area.HalfWidth, 1600 - area.HalfHeight));
    }
}
