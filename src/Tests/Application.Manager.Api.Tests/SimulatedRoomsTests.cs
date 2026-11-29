using Application.Manager.Api.Rooms;

namespace Application.Manager.Api.Tests;

public sealed class SimulatedRoomsTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static SimulatedRooms Rooms(Func<SimulatedRoomsOptions, SimulatedRoomsOptions>? change = null)
    {
        var options = new SimulatedRoomsOptions { Enabled = true, MinRooms = 3, MaxRooms = 6, MinPlayers = 4, MaxPlayers = 8, RoomCapacity = 30 };
        return new SimulatedRooms(change?.Invoke(options) ?? options);
    }

    private static IEnumerable<DateTimeOffset> ADay(TimeSpan every)
        => Enumerable.Range(0, (int)(TimeSpan.FromDays(1) / every)).Select(step => Start + every * step);

    [Fact]
    public void At_SwitchedOff_ThereAreNone()
        => Assert.Empty(Rooms(options => options with { Enabled = false }).At(Start));

    [Fact]
    public void At_ByDefault_IsSwitchedOff()
        => Assert.Empty(new SimulatedRooms(new SimulatedRoomsOptions()).At(Start));

    [Fact]
    public void At_AllDayLong_TheRoomsAndTheirPlayersStayWithinWhatTheSettingsSay()
    {
        var rooms = Rooms();

        foreach (var moment in ADay(TimeSpan.FromMinutes(1)))
        {
            var now = rooms.At(moment);
            Assert.InRange(now.Count, 3, 6);
            Assert.All(now, room => Assert.InRange(room.Players, 4, 8));
            Assert.All(now, room => Assert.Equal((null, 30), (room.Name, room.MaxPlayers)));
        }
    }

    [Fact]
    public void At_TheSameMoment_IsTheSameForEveryoneThatAsks()
        => Assert.Equal(Rooms().At(Start.AddMinutes(17)), Rooms().At(Start.AddMinutes(17)));

    [Fact]
    public void At_OverADay_TheNumbersChange()
    {
        var rooms = Rooms();
        var seen = ADay(TimeSpan.FromMinutes(5)).Select(moment => rooms.At(moment)).ToArray();

        Assert.True(seen.Select(now => now.Count).Distinct().Count() > 1);
        Assert.True(seen.Select(now => now.Sum(room => room.Players)).Distinct().Count() > 3);
    }

    [Fact]
    public void At_FromOneAskOfTheLobbyToTheNext_ARoomChangesByOnePlayerAtMost()
    {
        var rooms = Rooms(options => options with { MinRooms = 4, MaxRooms = 4 });

        foreach (var moment in ADay(TimeSpan.FromSeconds(10)).Take(2000))
        {
            var (before, after) = (rooms.At(moment), rooms.At(moment.AddSeconds(10)));
            Assert.All(before.Zip(after), pair => Assert.InRange(Math.Abs(pair.First.Players - pair.Second.Players), 0, 1));
        }
    }

    [Fact]
    public void At_SettingsThatMakeNoSense_GiveNothingBelowZero()
    {
        var now = Rooms(options => options with { MinRooms = 2, MaxRooms = 1, MinPlayers = -3, MaxPlayers = -5, RoomCapacity = -1 }).At(Start);

        Assert.Equal(2, now.Count);
        Assert.All(now, room => Assert.Equal((0, 0), (room.Players, room.MaxPlayers)));
    }
}
