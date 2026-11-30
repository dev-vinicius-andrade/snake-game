using Application.Game.Server.Workers;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Application.Game.Server.Tests;

public sealed class BadgeSyncWorkerServiceTests
{
    private readonly IRoomsService _rooms = Substitute.For<IRoomsService>();
    private readonly IGameStateService _gameStates = Substitute.For<IGameStateService>();
    private readonly IManagementApiService _management = Substitute.For<IManagementApiService>();
    private readonly Dictionary<Guid, IPlayer> _players = new();

    public BadgeSyncWorkerServiceTests()
    {
        var room = Substitute.For<IRoom>();
        var state = Substitute.For<IGameState>();
        state.Players.Returns(_players);
        _rooms.GetRooms().Returns(new[] { room });
        _gameStates.GetGameState(room).Returns(state);
    }

    private IPlayer Player(Guid? accountId, string? badge = null)
    {
        var player = Substitute.For<IPlayer>();
        player.Guid.Returns(Guid.NewGuid());
        player.AccountId = accountId;
        player.Badge = badge;
        _players[Guid.NewGuid()] = player;
        return player;
    }

    private BadgeSyncWorkerService Worker() => new(_rooms, _gameStates, _management, Substitute.For<Serilog.ILogger>());

    [Fact]
    public async Task Sync_PutsOnEachSnakeTheBadgeOfItsAccount()
    {
        var (crowned, plain) = (Guid.NewGuid(), Guid.NewGuid());
        var (first, second, guest) = (Player(crowned), Player(plain, "game-icons:old"), Player(null));
        IReadOnlyCollection<Guid>? asked = null;
        _management.GetBadgesAsync(Arg.Do<IReadOnlyCollection<Guid>>(ids => asked = ids))
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, PlayerBadge>?>(new Dictionary<Guid, PlayerBadge> { [crowned] = new("champion", "game-icons:crown") }));

        await Worker().SyncAsync();

        Assert.Equal(new[] { crowned, plain }, asked);
        Assert.Equal(("game-icons:crown", null, null), (first.Badge, second.Badge, guest.Badge));
        Assert.Equal(("champion", null), (first.BadgeId, second.BadgeId));
    }

    private void ManagerAnswers(Guid account, string icon)
        => _management.GetBadgesAsync(default!).ReturnsForAnyArgs(
            Task.FromResult<IReadOnlyDictionary<Guid, PlayerBadge>?>(new Dictionary<Guid, PlayerBadge> { [account] = new("champion", icon) }));

    [Fact]
    public async Task Step_ASnakeThatJustCame_HasItsBadgeAtOnce_NotAtTheNextRound()
    {
        var account = Guid.NewGuid();
        ManagerAnswers(account, "game-icons:crown");
        var worker = Worker();
        await worker.StepAsync();

        var newcomer = Player(account);
        await worker.StepAsync();

        Assert.Equal("game-icons:crown", newcomer.Badge);
    }

    [Fact]
    public async Task Step_WithNobodyNew_AsksTheManagerOnlyOnceARound()
    {
        var account = Guid.NewGuid();
        ManagerAnswers(account, "game-icons:crown");
        Player(account);
        var worker = Worker();

        for (var step = 0; step < BadgeSyncWorkerService.StepsPerSync + 1; step++) await worker.StepAsync();

        // Once for the snake that was new at the first step, once when the round came.
        await _management.ReceivedWithAnyArgs(2).GetBadgesAsync(default!);
    }

    [Fact]
    public async Task Step_AGuest_IsNobodyToAskFor()
    {
        Player(null);
        var worker = Worker();

        for (var step = 0; step < 3; step++) await worker.StepAsync();

        await _management.DidNotReceiveWithAnyArgs().GetBadgesAsync(default!);
    }

    [Fact]
    public async Task Sync_WhenTheManagerDoesNotAnswer_TheSnakesKeepTheirBadge()
    {
        var player = Player(Guid.NewGuid(), "game-icons:crown");
        _management.GetBadgesAsync(default!).ReturnsForAnyArgs(Task.FromResult<IReadOnlyDictionary<Guid, PlayerBadge>?>(null));

        await Worker().SyncAsync();

        Assert.Equal("game-icons:crown", player.Badge);
    }

    [Fact]
    public async Task Sync_WithNobodyOnAnAccount_DoesNotCallTheManager()
    {
        Player(null);

        await Worker().SyncAsync();

        await _management.DidNotReceiveWithAnyArgs().GetBadgesAsync(default!);
    }
}
