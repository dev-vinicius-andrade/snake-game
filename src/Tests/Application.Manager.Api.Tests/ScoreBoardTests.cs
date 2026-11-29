using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Tests.Persistence;
using Library.Commons.Api.Attributes.Filters;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;
using System.Reflection;
using System.Text.Json;

namespace Application.Manager.Api.Tests;

/// <summary>What both stores must do with the score boards.</summary>
public abstract class ScoreBoardStoreTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private const string Day = "2026-11-29";
    private static readonly string[] Live = [ScoreBoard.AllTime, Day, "2026-11-28"];

    protected abstract IScoreBoardStore Store();

    private static ScoreEntry Entry(string name, long score, string period = Day, int minutesLater = 0)
        => new(period, ScoreBoard.KeyOfName(name), name, score, Noon.AddMinutes(minutesLater));

    [Fact]
    public void Top_NothingReported_IsEmpty() => Assert.Empty(Store().Top(Day, 10));

    [Fact]
    public void Apply_KeepsTheBestOfEachKey_HighestFirst()
    {
        var store = Store();
        store.Apply([Entry("Ana", 50), Entry("Bia", 300)], Live);
        store.Apply([Entry("ana", 120, minutesLater: 1), Entry("Bia", 80, minutesLater: 1)], Live);

        Assert.Equal(new[] { ("Bia", 300L), ("ana", 120L) }, Store().Top(Day, 10).Select(entry => (entry.Name, entry.Score)));
    }

    [Fact]
    public void Apply_KeepsThePeriodsApart()
    {
        var store = Store();
        store.Apply([Entry("Ana", 50), Entry("Ana", 400, ScoreBoard.AllTime)], Live);

        Assert.Equal(50, Assert.Single(store.Top(Day, 10)).Score);
        Assert.Equal(400, Assert.Single(store.Top(ScoreBoard.AllTime, 10)).Score);
    }

    [Fact]
    public void Apply_DropsThePeriodsThatAreNotLiveAnyMore()
    {
        var store = Store();
        store.Apply([Entry("Ana", 50, "2026-11-28"), Entry("Ana", 60, ScoreBoard.AllTime)], Live);

        store.Apply([Entry("Bia", 10, "2026-11-30")], [ScoreBoard.AllTime, "2026-11-30", Day]);

        Assert.Empty(store.Top("2026-11-28", 10));
        Assert.Single(store.Top(ScoreBoard.AllTime, 10));
        Assert.Single(store.Top("2026-11-30", 10));
    }

    [Fact]
    public void Apply_ABoardKeepsOnlyItsBest()
    {
        var store = Store();
        store.Apply(Enumerable.Range(1, ScoreBoard.Kept + 20).Select(number => Entry($"p{number}", number)).ToList(), Live);

        var board = store.Top(Day, 1000);

        Assert.Equal(ScoreBoard.Kept, board.Count);
        Assert.Equal((ScoreBoard.Kept + 20, 21), (board[0].Score, board[^1].Score));
    }

    [Fact]
    public void Top_TheSameScore_ComesInTheOrderItWasReached_AndAtMostTheCount()
    {
        var store = Store();
        store.Apply([Entry("Late", 70, minutesLater: 5), Entry("Early", 70), Entry("Low", 5)], Live);

        Assert.Equal(new[] { "Early", "Late" }, store.Top(Day, 2).Select(entry => entry.Name));
        Assert.Empty(store.Top(Day, 0));
    }
}

public sealed class MemoryScoreBoardStoreTests : ScoreBoardStoreTests
{
    private readonly MemoryScoreBoardStore _store = new();

    protected override IScoreBoardStore Store() => _store;
}

public sealed class EfScoreBoardStoreTests : ScoreBoardStoreTests, IDisposable
{
    private readonly PersistenceTestHost _host = new();

    public void Dispose() => _host.Dispose();

    protected override IScoreBoardStore Store() => _host.Scores();
}

public sealed class ScoreIntakeTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 29, 23, 30, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly MemoryScoreBoardStore _boards = new();
    private readonly ScoreIntake _intake;

    public ScoreIntakeTests() => _intake = new ScoreIntake(_accounts, _boards, _time, SimpleWordFilter.Default);

    private Guid Account(string username, string? displayName = null, bool isBot = false)
    {
        var account = new Account(Guid.NewGuid(), username, 7, Application.Manager.Api.Accounts.Account.NoPhrase, _time.GetUtcNow(), [], displayName, IsBot: isBot);
        Assert.True(_accounts.TryAdd(account));
        return account.Id;
    }

    private IEnumerable<(string Name, long Score)> Board(string period) => _boards.Top(period, 100).Select(entry => (entry.Name, entry.Score));

    [Fact]
    public void Take_ASnakeWithoutAnAccount_GoesOnTheBoardOfTheDayAndOfAllTime()
    {
        Assert.Equal(1, _intake.Take([new ReportedScore(" Zeca ", null, 90)]));

        Assert.Equal(new[] { ("Zeca", 90L) }, Board("2026-11-29"));
        Assert.Equal(new[] { ("Zeca", 90L) }, Board(ScoreBoard.AllTime));
    }

    [Fact]
    public void Take_ASnakeOnAnAccount_GoesOnTheBoardOfTheDayOnly_UnderTheNameTheAccountShows()
    {
        var id = Account("vini", "Vinicius");

        _intake.Take([new ReportedScore("whatever", id, 200)]);

        Assert.Equal(new[] { ("Vinicius", 200L) }, Board("2026-11-29"));
        Assert.Empty(Board(ScoreBoard.AllTime));
    }

    [Fact]
    public void Take_ABotOnItsAccount_IsListedLikeAnyAccount()
    {
        var id = Account("luca_07", isBot: true);

        _intake.Take([new ReportedScore("luca_07", id, 150)]);

        Assert.Equal(new[] { ("luca_07", 150L) }, Board("2026-11-29"));
    }

    [Fact]
    public void Take_AGuestAndAnAccountWithTheSameName_AreTwoPlaces()
    {
        var id = Account("Zeca");

        _intake.Take([new ReportedScore("Zeca", id, 200), new ReportedScore("zeca", null, 90)]);

        Assert.Equal(2, Board("2026-11-29").Count());
    }

    [Fact]
    public void Take_LeavesOutWhatCannotBeListed()
    {
        var taken = _intake.Take([
            new ReportedScore("", null, 50), new ReportedScore(new string('x', ScoreBoard.MaxNameLength + 1), null, 50),
            new ReportedScore("Zero", null, 0), new ReportedScore("Huge", null, ScoreIntake.MaxScore + 1),
            new ReportedScore("the admin", null, 50), new ReportedScore("Gone", Guid.NewGuid(), 50),
        ]);

        Assert.Equal(0, taken);
        Assert.Empty(Board("2026-11-29"));
    }

    [Fact]
    public void Take_TheNextDay_StartsANewBoard_AndKeepsTheOneOfYesterdayForADay()
    {
        _intake.Take([new ReportedScore("Zeca", null, 90)]);
        _time.Advance(TimeSpan.FromHours(1));
        _intake.Take([new ReportedScore("Zeca", null, 30)]);

        Assert.Equal(new[] { ("Zeca", 30L) }, Board("2026-11-30"));
        Assert.Equal(new[] { ("Zeca", 90L) }, Board("2026-11-29"));
        Assert.Equal(new[] { ("Zeca", 90L) }, Board(ScoreBoard.AllTime));

        _time.Advance(TimeSpan.FromDays(1));
        _intake.Take([new ReportedScore("Zeca", null, 10)]);

        Assert.Empty(Board("2026-11-29"));
    }

    [Fact]
    public void Report_IsForGameServersOnly_AndSaysHowManyWereTaken()
    {
        var method = typeof(ScoresController).GetMethod(nameof(ScoresController.Report))!;
        var request = new ScoresRequest { Scores = [new ReportedScoreRequest { Name = "Zeca", Score = 90 }, null, new ReportedScoreRequest { Name = "", Score = 5 }] };

        var result = Assert.IsType<JsonResult>(new ScoresController(_intake).Report(request));

        Assert.NotNull(method.GetCustomAttribute<ApiKeyAuth>());
        Assert.Equal(1, JsonSerializer.SerializeToElement(result.Value, result.Value!.GetType()).GetProperty("taken").GetInt32());
    }
}

public sealed class LeaderboardBoardsTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly MemoryScoreBoardStore _boards = new();
    private readonly ScoreIntake _intake;
    private readonly LeaderboardService _leaderboard;
    private int _nextTag = 1;

    public LeaderboardBoardsTests()
    {
        _intake = new ScoreIntake(_accounts, _boards, _time);
        _leaderboard = new LeaderboardService(_accounts, _stats, _time, _boards);
    }

    private Guid Account(string username, long bestScore, bool isBot = false)
    {
        var account = new Account(Guid.NewGuid(), username, _nextTag++, Application.Manager.Api.Accounts.Account.NoPhrase, _time.GetUtcNow(), [], IsBot: isBot);
        Assert.True(_accounts.TryAdd(account));
        _stats.Apply(account.Id, Guid.NewGuid(), null, new Dictionary<string, long> { [StatKeys.BestScore] = bestScore }, _time.GetUtcNow(), []);
        return account.Id;
    }

    [Fact]
    public void Top_MixesAccountsBotsAndGuests_ByScore()
    {
        Account("Lucio", 206);
        Account("luca_07", 150, isBot: true);
        _intake.Take([new ReportedScore("Zeca", null, 180), new ReportedScore("Mimi", null, 20)]);

        Assert.Equal(
            new[] { new LeaderboardEntry(1, "Lucio", 206), new LeaderboardEntry(2, "Zeca", 180), new LeaderboardEntry(3, "luca_07", 150), new LeaderboardEntry(4, "Mimi", 20) },
            _leaderboard.Top().Plain());
    }

    [Fact]
    public void Top_HasTenPlacesAtMost()
    {
        foreach (var number in Enumerable.Range(1, 8)) Account($"acc{number}", number * 10);
        _intake.Take(Enumerable.Range(1, 8).Select(number => new ReportedScore($"guest{number}", null, number * 10 + 5)).ToList());

        Assert.Equal(LeaderboardService.Size, _leaderboard.Top().Plain().Count);
        Assert.Equal(85, _leaderboard.Top().Plain()[0].Score);
    }

    [Fact]
    public void Top_AGuestUnderTheNameOfAnAccount_IsNotListed()
    {
        Account("Lucio", 206);
        _intake.Take([new ReportedScore("lucio", null, 999)]);

        Assert.Equal(new[] { new LeaderboardEntry(1, "Lucio", 206) }, _leaderboard.Top().Plain());
        Assert.Empty(_leaderboard.Today().Plain());
    }

    [Fact]
    public void Today_IsTheBestOfTheDay_OfAccountsAndGuests_AndStartsOverTheNextDay()
    {
        var lucio = Account("Lucio", 206);
        _intake.Take([new ReportedScore("Lucio", lucio, 60), new ReportedScore("Zeca", null, 90), new ReportedScore("Lucio", lucio, 40)]);

        Assert.Equal(new[] { new LeaderboardEntry(1, "Zeca", 90), new LeaderboardEntry(2, "Lucio", 60) }, _leaderboard.Today().Plain());

        _time.Advance(TimeSpan.FromDays(1));

        Assert.Empty(_leaderboard.Today().Plain());
        Assert.Equal(2, _leaderboard.Top().Plain().Count);
    }

    [Fact]
    public void Today_HasTenPlacesAtMost()
    {
        _intake.Take(Enumerable.Range(1, 15).Select(number => new ReportedScore($"guest{number}", null, number)).ToList());

        Assert.Equal(LeaderboardService.Size, _leaderboard.Today().Plain().Count);
    }

    [Fact]
    public void Answer_NeverSaysWhoIsABot()
    {
        Account("luca_07", 150, isBot: true);

        var result = Assert.IsType<OkObjectResult>(new LeaderboardController(_leaderboard).Top());
        var text = JsonSerializer.Serialize(result.Value, result.Value!.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Contains("luca_07", text);
        Assert.DoesNotContain("bot", text, StringComparison.OrdinalIgnoreCase);
    }
}
