using Application.Game.Server.Workers;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Application.Game.Server.Tests;

public sealed class BotNamesSyncWorkerServiceTests
{
    private readonly IManagementApiService _management = Substitute.For<IManagementApiService>();
    private readonly ReservedNames _reserved = new();
    private readonly BotOptions _options = new() { Names = ["Fang", "Pixel"] };

    private BotNamesSyncWorkerService Worker() => new(_management, _options, _reserved, Substitute.For<Serilog.ILogger>());

    [Fact]
    public async Task Sync_KeepsTheBotNamesThatAccountsHave()
    {
        IReadOnlyCollection<string>? asked = null;
        _management.GetNamesInUseAsync(Arg.Do<IReadOnlyCollection<string>>(names => asked = names))
            .Returns(Task.FromResult<IReadOnlyCollection<string>?>(["Pixel"]));

        await Worker().SyncAsync();

        Assert.Equal(new[] { "Fang", "Pixel" }, asked);
        Assert.True(_reserved.Contains("pixel"));
        Assert.False(_reserved.Contains("Fang"));
    }

    [Fact]
    public async Task Sync_AsksForTheAccountsOfTheNamesBotsMayUse_AndKeepsThem()
    {
        var fang = Guid.NewGuid();
        var accounts = new BotAccounts();
        IReadOnlyCollection<string>? asked = null;
        _management.GetNamesInUseAsync(default!).ReturnsForAnyArgs(Task.FromResult<IReadOnlyCollection<string>?>(["Pixel"]));
        _management.EnsureBotAccountsAsync(Arg.Do<IReadOnlyCollection<string>>(names => asked = names))
            .Returns(Task.FromResult<BotRoster?>(new BotRoster(new Dictionary<string, Guid> { ["Fang"] = fang }, [])));

        await new BotNamesSyncWorkerService(_management, _options, _reserved, Substitute.For<Serilog.ILogger>(), accounts).SyncAsync();

        Assert.Equal(new[] { "Fang" }, asked);
        Assert.Equal(fang, accounts.IdOf("fang"));
        Assert.Null(accounts.IdOf("Pixel"));
    }

    [Fact]
    public async Task Sync_ABotThatStoppedPlaying_LeavesItsNameUnusedForGood()
    {
        var accounts = new BotAccounts();
        _management.GetNamesInUseAsync(default!).ReturnsForAnyArgs(Task.FromResult<IReadOnlyCollection<string>?>([]));
        _management.EnsureBotAccountsAsync(default!).ReturnsForAnyArgs(
            Task.FromResult<BotRoster?>(new BotRoster(new Dictionary<string, Guid> { ["Pixel"] = Guid.NewGuid() }, ["Fang"])));

        await new BotNamesSyncWorkerService(_management, _options, _reserved, Substitute.For<Serilog.ILogger>(), accounts).SyncAsync();

        Assert.True(_reserved.Contains("fang"));
        Assert.False(_reserved.Contains("Pixel"));
        Assert.Null(accounts.IdOf("Fang"));
    }

    [Fact]
    public async Task Sync_KeepsTheSkillsOfEachBot_ByName()
    {
        var accounts = new BotAccounts();
        _management.GetNamesInUseAsync(default!).ReturnsForAnyArgs(Task.FromResult<IReadOnlyCollection<string>?>([]));
        _management.EnsureBotAccountsAsync(default!).ReturnsForAnyArgs(Task.FromResult<BotRoster?>(new BotRoster(
            new Dictionary<string, Guid> { ["Pixel"] = Guid.NewGuid() }, [], Skills: new Dictionary<string, string> { ["Pixel"] = "magnet:3" })));

        await new BotNamesSyncWorkerService(_management, _options, _reserved, Substitute.For<Serilog.ILogger>(), accounts).SyncAsync();

        Assert.Equal(new Dictionary<string, int> { ["magnet"] = 3 }, accounts.SkillsOf("pixel"));
        Assert.Null(accounts.SkillsOf("Fang"));
    }

    [Fact]
    public async Task Sync_WithTheBuiltInNames_AsksForOneNameMoreForEachOneUsedUp()
    {
        var accounts = new BotAccounts();
        var asked = new List<int>();
        _management.GetNamesInUseAsync(Arg.Do<IReadOnlyCollection<string>>(names => asked.Add(names.Count)))
            .Returns(Task.FromResult<IReadOnlyCollection<string>?>([]));
        _management.EnsureBotAccountsAsync(default!).ReturnsForAnyArgs(
            Task.FromResult<BotRoster?>(new BotRoster(new Dictionary<string, Guid>(), ["luca_07", "Mari", "pedro.h"])));
        var worker = new BotNamesSyncWorkerService(_management, new BotOptions(), _reserved, Substitute.For<Serilog.ILogger>(), accounts);

        await worker.SyncAsync();
        await worker.SyncAsync();

        Assert.Equal(new[] { BotNames.Default.Count, BotNames.Default.Count + 3 }, asked);
        Assert.Equal(BotNames.Default.Count + 3, accounts.Names.Count);
    }

    [Fact]
    public async Task Sync_WhenTheManagerGivesNoAccounts_KeepsTheOnesItKnew()
    {
        var fang = Guid.NewGuid();
        var accounts = new BotAccounts();
        accounts.Set(new Dictionary<string, Guid> { ["Fang"] = fang });
        _management.GetNamesInUseAsync(default!).ReturnsForAnyArgs(Task.FromResult<IReadOnlyCollection<string>?>([]));
        _management.EnsureBotAccountsAsync(default!).ReturnsForAnyArgs(Task.FromResult<BotRoster?>(null));

        await new BotNamesSyncWorkerService(_management, _options, _reserved, Substitute.For<Serilog.ILogger>(), accounts).SyncAsync();

        Assert.Equal(fang, accounts.IdOf("Fang"));
    }

    [Fact]
    public async Task Sync_WhenTheManagerDoesNotAnswer_KeepsWhatItKnew()
    {
        _reserved.Set(["Pixel"]);
        _management.GetNamesInUseAsync(default!).ReturnsForAnyArgs(Task.FromResult<IReadOnlyCollection<string>?>(null));

        await Worker().SyncAsync();

        Assert.True(_reserved.Contains("Pixel"));
    }

    [Fact]
    public async Task Sync_WhenAskingFails_KeepsWhatItKnew()
    {
        _reserved.Set(["Pixel"]);
        _management.GetNamesInUseAsync(default!).ReturnsForAnyArgs<Task<IReadOnlyCollection<string>?>>(_ => throw new InvalidOperationException("down"));

        await Worker().SyncAsync();

        Assert.True(_reserved.Contains("Pixel"));
    }
}
