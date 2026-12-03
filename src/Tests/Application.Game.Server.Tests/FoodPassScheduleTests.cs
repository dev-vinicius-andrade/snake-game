using Application.Game.Server.Workers;

namespace Application.Game.Server.Tests;

public sealed class FoodPassScheduleTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static TimeSpan Ms(double milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    [Fact]
    public void WithTheDefaultInterval_BothPassesAreDueTogether_OnceASecond()
    {
        var schedule = new FoodPassSchedule(TimeSpan.Zero);

        Assert.Equal(Second, schedule.Wait(TimeSpan.Zero, Second));
        Assert.Equal((false, false), schedule.Due(Ms(999), Second));
        Assert.Equal((true, true), schedule.Due(Second, Second));
        Assert.Equal(Second, schedule.Wait(Second, Second));
        Assert.Equal((true, true), schedule.Due(Ms(2000), Second));
    }

    [Fact]
    public void AShorterInterval_FeedsMoreOften_WhileTheWorldPassStaysASecond()
    {
        var schedule = new FoodPassSchedule(TimeSpan.Zero);
        var interval = Ms(250);
        var (world, food) = (0, 0);

        var now = TimeSpan.Zero;
        while (true)
        {
            now += schedule.Wait(now, interval);
            if (now > Ms(2000)) break;
            var due = schedule.Due(now, interval);
            world += due.World ? 1 : 0;
            food += due.Food ? 1 : 0;
        }

        Assert.Equal(2, world);
        Assert.Equal(8, food);
    }

    [Fact]
    public void ALongerInterval_FeedsLessOften()
    {
        var schedule = new FoodPassSchedule(TimeSpan.Zero);
        var interval = Ms(3000);

        Assert.Equal((true, false), schedule.Due(Second, interval));
        Assert.Equal((true, false), schedule.Due(Ms(2000), interval));
        Assert.Equal(Second, schedule.Wait(Ms(2000), interval));
        Assert.Equal((true, true), schedule.Due(Ms(3000), interval));
    }

    [Fact]
    public void AChangedInterval_CountsFromTheLastFoodPass()
    {
        var schedule = new FoodPassSchedule(TimeSpan.Zero);
        Assert.Equal((true, true), schedule.Due(Second, Second));

        Assert.Equal(Ms(500), schedule.Wait(Second, Ms(500)));
        Assert.Equal((false, true), schedule.Due(Ms(1500), Ms(500)));
    }
}
