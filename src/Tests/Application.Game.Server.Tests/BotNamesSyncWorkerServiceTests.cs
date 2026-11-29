using Application.Game.Server.Workers;
using Domain.Game.Rules;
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
