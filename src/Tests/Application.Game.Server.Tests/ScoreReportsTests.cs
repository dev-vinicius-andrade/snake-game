using Application.Game.Server.Stats;
using Application.Game.Server.Workers;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Application.Game.Server.Tests;

public sealed class ScoreReportsTests
{
    private readonly ScoreReports _reports = new();
    private readonly IManagementApiService _management = Substitute.For<IManagementApiService>();

    private ScoreReportWorkerService Worker() => new(_reports, _management, Substitute.For<Serilog.ILogger>());

    [Fact]
    public void Take_GivesTheBestOfEachSnake_AndForgetsThem()
    {
        var account = Guid.NewGuid();
        _reports.Report("Zeca", null, 40);
        _reports.Report("zeca ", null, 90);
        _reports.Report("Zeca", null, 60);
        _reports.Report("Vini", account, 70);
        _reports.Report("Vini renamed", account, 30);

        var taken = _reports.Take().OrderBy(score => score.Score).ToArray();

        Assert.Equal(new[] { new ReportedScore("Vini", account, 70), new ReportedScore("zeca", null, 90) }, taken);
        Assert.Empty(_reports.Take());
    }

    [Fact]
    public void Report_ALifeThatGotNowhere_OrHasNoName_IsNotKept()
    {
        _reports.Report("Zeca", null, ScoreReports.MinScore - 1);
        _reports.Report(" ", null, 500);

        Assert.Empty(_reports.Take());
    }

    [Fact]
    public async Task Send_SendsWhatIsWaiting_Once()
    {
        _management.SendScoresAsync(default!).ReturnsForAnyArgs(Task.FromResult(true));
        _reports.Report("Zeca", null, 90);

        await Worker().SendAsync();
        await Worker().SendAsync();

        await _management.Received(1).SendScoresAsync(Arg.Is<IReadOnlyCollection<ReportedScore>>(scores => scores.Single().Score == 90));
    }

    [Fact]
    public async Task Send_WhenTheManagerDoesNotTakeThem_TheyWaitForTheNextTime()
    {
        _management.SendScoresAsync(default!).ReturnsForAnyArgs(Task.FromResult(false), Task.FromResult(true));
        _reports.Report("Zeca", null, 90);

        await Worker().SendAsync();
        _reports.Report("Zeca", null, 120);
        await Worker().SendAsync();

        await _management.Received(1).SendScoresAsync(Arg.Is<IReadOnlyCollection<ReportedScore>>(scores => scores.Single().Score == 120));
        Assert.Empty(_reports.Take());
    }

    [Fact]
    public async Task Send_WithNothingWaiting_DoesNotCallTheManager()
    {
        await Worker().SendAsync();

        await _management.DidNotReceiveWithAnyArgs().SendScoresAsync(default!);
    }
}
