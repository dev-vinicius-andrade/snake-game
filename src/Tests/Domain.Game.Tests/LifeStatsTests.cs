using Domain.Game.Stats;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;

namespace Domain.Game.Tests;

public sealed class LifeStatsTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid ReportId = Guid.NewGuid();

    private static LifeStatsReport Finish(LifeStats stats, double seconds = 0) => stats.Finish(Start.AddSeconds(seconds), ReportId);

    [Fact]
    public void Finish_AFreshLife_CountsOneGameAndKeepsTheStartingSize()
    {
        var report = Finish(LifeStats.Begin(Start, 3, 6));

        Assert.Equal(StatKeys.Counters.Order(), report.Counters.Keys.Order());
        Assert.Equal(StatKeys.Maxima.Order(), report.Maxima.Keys.Order());
        Assert.Equal(1, report.Counters[StatKeys.Games]);
        Assert.All(report.Counters.Where(counter => counter.Key != StatKeys.Games), counter => Assert.Equal(0, counter.Value));
        Assert.Equal((3L, 6L, 0L), (report.Maxima[StatKeys.BestScore], report.Maxima[StatKeys.LongestSnake], report.Maxima[StatKeys.BestKillsInLife]));
    }

    [Fact]
    public void Finish_CountsTheFeatsOfEvents()
    {
        var stats = LifeStats.Begin(Start, 0, 6);
        stats.ClaimedBounty();
        stats.TookMazePrize();
        stats.TookMazePrize();
        stats.SurvivedZone();
        stats.AteWholeSnake();
        stats.AteWholeSnake();
        stats.AteWholeSnake();

        var counters = Finish(stats).Counters;

        Assert.Equal((1L, 2L, 1L, 3L),
            (counters[StatKeys.Bounties], counters[StatKeys.MazePrizes], counters[StatKeys.ZonesSurvived], counters[StatKeys.SnakesEaten]));
    }

    [Fact]
    public void Finish_AVaultOpened_CountsUnderTheStatOfTheMazePrize_SoItsAchievementsStayReachable()
    {
        var stats = LifeStats.Begin(Start, 0, 6);
        stats.OpenedVault();
        stats.TookMazePrize();
        stats.OpenedVault();

        Assert.Equal(3L, Finish(stats).Counters[StatKeys.MazePrizes]);
    }

    [Fact]
    public void Finish_ALifeWithNoFeat_ReportsThemAsZero()
    {
        var counters = Finish(LifeStats.Begin(Start, 0, 6)).Counters;

        Assert.Equal((0L, 0L, 0L, 0L),
            (counters[StatKeys.Bounties], counters[StatKeys.MazePrizes], counters[StatKeys.ZonesSurvived], counters[StatKeys.SnakesEaten]));
    }

    [Fact]
    public void Finish_GivesTheReportId()
    {
        Assert.Equal(ReportId, Finish(LifeStats.Begin(Start, 0, 6)).ReportId);
    }

    [Fact]
    public void Ate_CountsEveryFood_AndPrizesApart()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.Ate(FoodKind.Normal);
        stats.Ate(FoodKind.Normal);
        stats.Ate(FoodKind.Prize);

        var report = Finish(stats);
        Assert.Equal((3L, 1L), (report.Counters[StatKeys.Foods], report.Counters[StatKeys.Prizes]));
    }

    [Fact]
    public void Killed_CountsTheKills_AndTheirNumberIsTheBestOfTheLife()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.Killed(Start);
        stats.Killed(Start);

        var report = Finish(stats);
        Assert.Equal((2L, 2L), (report.Counters[StatKeys.Kills], report.Maxima[StatKeys.BestKillsInLife]));
    }

    [Fact]
    public void Killed_TheBestOfHalfAMinute_IsTheMostKillsWithin30Seconds()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        // Three within half a minute, a pause, then two.
        foreach (var second in new[] { 0, 10, 29, 100, 120 }) stats.Killed(Start.AddSeconds(second));

        var report = Finish(stats, 200);
        Assert.Equal(3, report.Maxima[StatKeys.BestKillsIn30s]);
        Assert.Equal(5, report.Maxima[StatKeys.BestKillsInLife]);
    }

    [Fact]
    public void Killed_AKillHalfAMinuteAfterAnother_IsNotInItsHalfMinute()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.Killed(Start);
        stats.Killed(Start.AddSeconds(30));
        stats.Killed(Start.AddSeconds(59.9));

        Assert.Equal(2, Finish(stats, 60).Maxima[StatKeys.BestKillsIn30s]);
    }

    [Fact]
    public void Killed_TheHalfMinuteSlides_SoTheBestRunNeedNotStartAtTheFirstKill()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        foreach (var second in new[] { 0, 25, 35, 40, 50 }) stats.Killed(Start.AddSeconds(second));

        Assert.Equal(4, Finish(stats, 60).Maxima[StatKeys.BestKillsIn30s]);
    }

    [Fact]
    public void Finish_ALifeWithNoKill_HasNoBestHalfMinute()
        => Assert.Equal(0, Finish(LifeStats.Begin(Start, 0, 6)).Maxima[StatKeys.BestKillsIn30s]);

    [Fact]
    public void Finish_TheBestOfOneLife_IsWhatTheLifeDid()
    {
        var stats = LifeStats.Begin(Start, 0, 6);
        for (var i = 0; i < 3; i++) stats.BroughtDownBoss();
        stats.Ate(FoodKind.Prize);
        stats.Ate(FoodKind.Prize);
        stats.ClaimedBounty();
        for (var i = 0; i < 4; i++) stats.AteWholeSnake();
        for (var i = 0; i < 6; i++) stats.ShotHit(2, 0.9);

        var maxima = Finish(stats).Maxima;

        Assert.Equal(3, maxima[StatKeys.BestBossKillsInLife]);
        Assert.Equal(2, maxima[StatKeys.BestPrizesInLife]);
        Assert.Equal(1, maxima[StatKeys.BestBountiesInLife]);
        Assert.Equal(4, maxima[StatKeys.BestSnakesEatenInLife]);
        Assert.Equal(5, maxima[StatKeys.BestSegmentsBrokenInLife]);
        Assert.Equal(6, maxima[StatKeys.BestShotsHitInLife]);
    }

    [Fact]
    public void BroughtDownBoss_CountsABossKill()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.BroughtDownBoss();

        Assert.Equal(1, Finish(stats).Counters[StatKeys.BossKills]);
    }

    [Fact]
    public void Struck_CountsLightningAndMeteorsApart()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.Struck(WorldStrikeKind.Lightning);
        stats.Struck(WorldStrikeKind.Meteor);
        stats.Struck(WorldStrikeKind.Meteor);

        var report = Finish(stats);
        Assert.Equal((1L, 2L), (report.Counters[StatKeys.LightningHits], report.Counters[StatKeys.MeteorHits]));
    }

    [Fact]
    public void Died_IsOneDeath_HoweverOftenItIsSaid()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.Died();
        stats.Died();

        Assert.Equal(1, Finish(stats).Counters[StatKeys.Deaths]);
    }

    [Fact]
    public void Observe_KeepsThePeaks_NotTheLastValues()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.Observe(120, 30);
        stats.Observe(40, 45);
        stats.Observe(10, 8);

        var report = Finish(stats);
        Assert.Equal((120L, 45L), (report.Maxima[StatKeys.BestScore], report.Maxima[StatKeys.LongestSnake]));
    }

    [Theory]
    [InlineData(90.7, 90)]
    [InlineData(0.4, 0)]
    [InlineData(-5, 0)]
    public void Finish_PlaySeconds_AreTheWholeSecondsFromBeginToEnd(double seconds, long expected)
    {
        Assert.Equal(expected, Finish(LifeStats.Begin(Start, 0, 6), seconds).Counters[StatKeys.PlaySeconds]);
    }

    [Fact]
    public void Finish_AValueAboveWhatOneReportMayCarry_IsCapped()
    {
        var stats = LifeStats.Begin(Start, 5_000_000, 6);

        var report = Finish(stats, 30 * 24 * 3600);

        Assert.Equal(LifeStats.MaxReportedValue, report.Maxima[StatKeys.BestScore]);
        Assert.Equal(LifeStats.MaxReportedValue, report.Counters[StatKeys.PlaySeconds]);
    }

    [Fact]
    public void Finish_NegativeScores_AreReportedAsZero()
    {
        Assert.Equal(0, Finish(LifeStats.Begin(Start, -4, 6)).Maxima[StatKeys.BestScore]);
    }

    [Fact]
    public void ShotFired_AndShotHit_CountShotsHitsAndTheMassTheyTook()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.ShotFired();
        stats.ShotFired();
        stats.ShotFired();
        stats.ShotHit(3, 3);
        stats.ShotHit(0, 0);

        var report = Finish(stats);
        Assert.Equal((3L, 2L, 3L), (report.Counters[StatKeys.ShotsFired], report.Counters[StatKeys.ShotsHit], report.Counters[StatKeys.DamageDealt]));
    }

    [Fact]
    public void ShotHit_CountsTheSegmentsTheMassTakenWasWorth_AddingUpTheParts()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.ShotHit(16, 1.5);
        stats.ShotHit(16, 1.5);
        stats.ShotHit(5, 0.4);

        var report = Finish(stats);
        Assert.Equal(3, report.Counters[StatKeys.SegmentsBroken]);
        Assert.Equal(3, report.Maxima[StatKeys.BestSegmentsBrokenInLife]);
        Assert.Equal(37, report.Counters[StatKeys.DamageDealt]);
    }

    [Fact]
    public void ShotHit_NothingNegativeCounts()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.ShotHit(-4, -2);

        var report = Finish(stats);
        Assert.Equal((1L, 0L, 0L), (report.Counters[StatKeys.ShotsHit], report.Counters[StatKeys.DamageDealt], report.Counters[StatKeys.SegmentsBroken]));
    }

    [Fact]
    public void Boosted_AddsUpTheTimeSpentBoosting_InWholeSeconds()
    {
        var stats = LifeStats.Begin(Start, 0, 6);

        stats.Boosted(TimeSpan.FromMilliseconds(400));
        stats.Boosted(TimeSpan.FromMilliseconds(400));
        stats.Boosted(TimeSpan.FromMilliseconds(400));

        Assert.Equal(1, Finish(stats).Counters[StatKeys.BoostSeconds]);
    }

    [Fact]
    public void Finish_TheLengthOfTheLifeAndTheFoodsOfItAreItsBests()
    {
        var stats = LifeStats.Begin(Start, 0, 6);
        stats.Ate(FoodKind.Normal);
        stats.Ate(FoodKind.Normal);
        stats.Ate(FoodKind.Prize);

        var report = Finish(stats, seconds: 125);

        Assert.Equal((125L, 3L), (report.Maxima[StatKeys.LongestLife], report.Maxima[StatKeys.BestFoodsInLife]));
        Assert.Equal(125, report.Counters[StatKeys.PlaySeconds]);
    }

    [Fact]
    public void Finish_EveryNewValueIsCapped_LikeTheOthers()
    {
        var stats = LifeStats.Begin(Start, 0, 6);
        for (var shot = 0; shot < 5; shot++) stats.ShotHit(1_000_000, 1_000_000);

        Assert.Equal(LifeStats.MaxReportedValue, Finish(stats).Counters[StatKeys.DamageDealt]);
        Assert.Equal(LifeStats.MaxReportedValue, Finish(stats).Counters[StatKeys.SegmentsBroken]);
    }
}
