using Domain.Game.Keeping;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>The room commands of keeping lives (docs/GAME_DESIGN.md, 5c), run against the real game state.</summary>
public sealed partial class GameStateServiceTests
{
    private CommandContext Context() => new(_state, _service);

    [Fact]
    public async Task DropConnection_MakesTheSnakeCoast_AndTheSimulationKeepsItsLifeOnceTheGraceIsOver()
    {
        var player = AddKeyedPlayer(_service, "c1", 500, 500, score: 30);
        var drop = new DropConnectionCommand("c1", _clock.GetUtcNow().AddSeconds(10));

        await drop.ExecuteAsync(Context(), CancellationToken.None);

        Assert.Same(player, await drop.Completion);
        Assert.True(_state.Players.ContainsKey(player.Guid));
        _clock.Advance(TimeSpan.FromSeconds(10));
        var step = await new RoomSimulation(_service, new RoomInputQueue(_service)).StepAsync(_state);
        Assert.Equal(player, Assert.Single(step.Departures).Player);
        Assert.Empty(step.DiedPlayers);
    }

    [Fact]
    public async Task DropConnection_WithoutAKeeperOfLives_RemovesTheSnakeAsBefore()
    {
        var service = Substitute.For<IGameStateService>();
        var player = AddPlayer("c1", 500, 500);
        var drop = new DropConnectionCommand("c1", _clock.GetUtcNow().AddSeconds(10));

        await drop.ExecuteAsync(new CommandContext(_state, service), CancellationToken.None);

        await service.Received(1).DisconnectPlayer(_state.Room, player);
    }

    [Fact]
    public async Task Reconnect_WithAWrongKey_IsRefused_AndWithTheRightOneTakesTheSnake()
    {
        var player = AddKeyedPlayer(_service, "c1", 500, 500, score: 30);
        var ids = new Services.TrackableIdGeneratorService();
        var wrong = new ReconnectPlayerCommand(ids.Generate(_room.Guid), ids.Generate(player.Guid), "thief", OtherKeyHash);
        var right = new ReconnectPlayerCommand(ids.Generate(_room.Guid), ids.Generate(player.Guid), "c2", KeyHash);

        await wrong.ExecuteAsync(Context(), CancellationToken.None);
        await right.ExecuteAsync(Context(), CancellationToken.None);

        Assert.Null(await wrong.Completion);
        Assert.Equal("c1", (await right.Completion)!.OldConnectionId);
        Assert.Equal("c2", player.Id);
    }

    [Fact]
    public async Task JoinWithAKeptLife_IsBornSafe_ThenGivenTheLife()
    {
        ArrangeJoins();
        var life = new KeptLife { Score = 120, FoodsEaten = 3 };
        var join = new JoinNewPlayerCommand("c9", "vini", _room.Guid, life: life, keyHash: KeyHash);

        await join.ExecuteAsync(Context(), CancellationToken.None);
        var player = (await join.Completion)!;

        Assert.Equal(120, player.Score);
        Assert.NotNull(player.SpawnProtectedUntil);
        Assert.Equal("d:" + KeyHash, _service.OwnerOf(player));
    }
}
