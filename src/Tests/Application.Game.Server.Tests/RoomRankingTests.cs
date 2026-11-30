using Application.Game.Server.Services;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Application.Game.Server.Tests;

public sealed class RoomRankingTests
{
    private static IPlayer Snake(string name, long score, string? badge = null)
    {
        var player = Substitute.For<IPlayer>();
        player.Name.Returns(name);
        player.Score = score;
        player.Badge = badge;
        return player;
    }

    private static IPlayer[] Room(int snakes)
        => Enumerable.Range(1, snakes).Select(place => Snake($"s{place}", 1000 - place)).ToArray();

    [Fact]
    public void Ordered_PutsTheBiggestFirst()
    {
        var (small, big, middle) = (Snake("a", 3), Snake("b", 90), Snake("c", 40));

        Assert.Equal(new[] { big, middle, small }, RoomRanking.Ordered([small, big, middle]));
    }

    [Fact]
    public void For_EveryRowSaysItsPlace_AndTheRowOfTheViewerIsMarked()
    {
        var room = Room(4);

        var ranking = RoomRanking.For(room, room[2]);

        Assert.Equal(new[] { 1, 2, 3, 4 }, ranking.Select(row => row.Rank));
        Assert.Equal(new[] { false, false, true, false }, ranking.Select(row => row.Me));
        Assert.Equal("s3", ranking[2].Nickname);
    }

    [Fact]
    public void For_AViewerBelowTheBiggest_GetsItsOwnRowAfterThem_WithItsRealPlace()
    {
        var room = Room(25);

        var ranking = RoomRanking.For(room, room[17]);

        Assert.Equal(RoomRanking.Top + 1, ranking.Count);
        Assert.Equal((18, "s18", true), (ranking[^1].Rank, ranking[^1].Nickname, ranking[^1].Me));
        Assert.DoesNotContain(ranking.Take(RoomRanking.Top), row => row.Me);
    }

    [Fact]
    public void For_TheLastOfTheBiggest_IsNotShownTwice()
    {
        var room = Room(25);

        var ranking = RoomRanking.For(room, room[RoomRanking.Top - 1]);

        Assert.Equal(RoomRanking.Top, ranking.Count);
        Assert.True(ranking[^1].Me);
    }

    [Fact]
    public void For_AViewerThatIsNotInTheRoom_GetsTheBiggestAndNoRowOfItsOwn()
    {
        var ranking = RoomRanking.For(Room(12), Snake("gone", 5));

        Assert.Equal(RoomRanking.Top, ranking.Count);
        Assert.DoesNotContain(ranking, row => row.Me);
    }

    [Fact]
    public void For_CarriesTheScoreAndTheBadge()
    {
        var crowned = Snake("ana", 50, "game-icons:crown");
        crowned.BadgeId = "champion";

        var row = RoomRanking.For([crowned], crowned).Single();

        Assert.Equal((50L, "game-icons:crown", "champion"), (row.CurrentScore, row.Badge, row.BadgeId));
    }

    [Fact]
    public void Signature_ChangesWithThePlaceTheScoreTheBadgeAndWhoseRowItIs()
    {
        var room = Room(3);
        var before = RoomRanking.Signature(RoomRanking.For(room, room[0]));

        Assert.Equal(before, RoomRanking.Signature(RoomRanking.For(room, room[0])));
        Assert.NotEqual(before, RoomRanking.Signature(RoomRanking.For(room, room[1])));
        room[2].Badge = "game-icons:crown";
        Assert.NotEqual(before, RoomRanking.Signature(RoomRanking.For(room, room[0])));
    }
}
