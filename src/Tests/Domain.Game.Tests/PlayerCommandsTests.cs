using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Domain.Game.Tests;

public sealed class PlayerCommandsTests
{
    private const string ConnectionId = "conn-1";

    private readonly IGameStateService _service = Substitute.For<IGameStateService>();
    private readonly IGameState _state = Substitute.For<IGameState>();
    private readonly IRoom _room = Substitute.For<IRoom>();
    private readonly Dictionary<Guid, IPlayer> _players = new();
    private readonly CommandContext _context;

    public PlayerCommandsTests()
    {
        _room.Guid.Returns(Guid.NewGuid());
        _state.Room.Returns(_room);
        _state.Players.Returns(_players);
        _context = new CommandContext(_state, _service);
    }

    private IPlayer AddPlayer(string connectionId = ConnectionId, bool isAlive = true)
    {
        var player = Substitute.For<IPlayer>();
        player.Id.Returns(connectionId);
        player.IsAlive = isAlive;
        _players[Guid.NewGuid()] = player;
        return player;
    }

    [Fact]
    public async Task ChangeDirection_Executed_ForwardsToServiceAndReportsResult()
    {
        _service.ChangeDirectionByPlayerId(ConnectionId, Direction.Left).Returns(true);
        var command = new ChangeDirectionCommand(ConnectionId, Direction.Left);

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.True(await command.Completion);
    }

    [Fact]
    public async Task Shoot_AlivePlayer_Shoots()
    {
        var player = AddPlayer();
        var command = new ShootCommand(ConnectionId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        await _service.Received(1).Shoot(_state, _room, player);
        Assert.True(await command.Completion);
    }

    [Fact]
    public async Task Shoot_UnknownConnection_DoesNothing()
    {
        AddPlayer("someone else");
        var command = new ShootCommand(ConnectionId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        await _service.DidNotReceiveWithAnyArgs().Shoot(default!, default!, default!);
        Assert.False(await command.Completion);
    }

    [Fact]
    public async Task Shoot_DeadPlayer_DoesNothing()
    {
        AddPlayer(isAlive: false);
        var command = new ShootCommand(ConnectionId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        await _service.DidNotReceiveWithAnyArgs().Shoot(default!, default!, default!);
        Assert.False(await command.Completion);
    }

    [Fact]
    public async Task UseAbility_AsksTheServiceToUseTheAbilitiesOfTheConnection()
    {
        _service.UseAbilityByPlayerId(ConnectionId).Returns(true);
        var command = new UseAbilityCommand(ConnectionId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.True(await command.Completion);
        _service.Received(1).UseAbilityByPlayerId(ConnectionId);
    }

    [Fact]
    public async Task SetAutoAbilities_PassesTheFlag_AndOnlyTheLastOneCounts()
    {
        _service.SetAutoAbilitiesByPlayerId(ConnectionId, true).Returns(true);
        var command = new SetAutoAbilitiesCommand(ConnectionId, true);

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.True(await command.Completion);
        Assert.Equal("autoabilities:" + ConnectionId, ((ICoalescableCommand)command).CoalesceKey);
    }

    [Fact]
    public async Task Leave_KnownPlayer_DisconnectsAndReturnsPlayer()
    {
        var player = AddPlayer();
        var command = new LeaveCommand(ConnectionId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        await _service.Received(1).DisconnectPlayer(_room, player);
        Assert.Same(player, await command.Completion);
    }

    [Fact]
    public async Task Leave_UnknownConnection_ReturnsNull()
    {
        var command = new LeaveCommand(ConnectionId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.Null(await command.Completion);
        await _service.DidNotReceiveWithAnyArgs().DisconnectPlayer(default!, default!);
    }

    [Fact]
    public async Task JoinNewPlayer_Executed_ReturnsCreatedPlayer()
    {
        var roomId = Guid.NewGuid();
        var created = Substitute.For<IPlayer>();
        _service.CreatePlayerInRoom(ConnectionId, "ana", roomId, Arg.Any<CancellationToken>()).Returns(created);
        var command = new JoinNewPlayerCommand(ConnectionId, "ana", roomId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.Same(created, await command.Completion);
    }

    [Fact]
    public async Task JoinNewPlayer_WithAnAccount_TagsThePlayerWithIt()
    {
        var roomId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var created = Substitute.For<IPlayer>();
        _service.CreatePlayerInRoom(ConnectionId, "Vini#09291", roomId, Arg.Any<CancellationToken>()).Returns(created);
        var command = new JoinNewPlayerCommand(ConnectionId, "Vini#09291", roomId, accountId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.Same(created, await command.Completion);
        _service.Received(1).AttachAccount(created, accountId);
    }

    [Fact]
    public async Task JoinNewPlayer_WithAnAccount_HasTheSkillsOfIt()
    {
        var created = Substitute.For<IPlayer>();
        _service.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs(created);
        var command = new JoinNewPlayerCommand(ConnectionId, "Vini", Guid.NewGuid(), Guid.NewGuid(), skills: new Dictionary<string, int> { ["aim"] = 2 });

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.Equal(new Dictionary<string, int> { ["aim"] = 2 }, created.Skills);
    }

    [Fact]
    public async Task JoinNewPlayer_AGuest_HasNoSkills_WhateverItWasGiven()
    {
        var created = Substitute.For<IPlayer>();
        _service.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs(created);
        var command = new JoinNewPlayerCommand(ConnectionId, "ana", Guid.NewGuid(), skills: new Dictionary<string, int> { ["aim"] = 2 });

        await command.ExecuteAsync(_context, CancellationToken.None);

        created.DidNotReceive().Skills = Arg.Any<IReadOnlyDictionary<string, int>>();
    }

    [Theory]
    [InlineData("BOT_ana", "ana")]
    [InlineData("bot_Luca", "Luca")]
    [InlineData("ana", "ana")]
    public async Task JoinNewPlayer_APersonNeverPlaysUnderTheNameOfAnOpenBot(string nickname, string playsAs)
    {
        var roomId = Guid.NewGuid();
        _service.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs(Substitute.For<IPlayer>());
        var command = new JoinNewPlayerCommand(ConnectionId, nickname, roomId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        await _service.Received(1).CreatePlayerInRoom(ConnectionId, playsAs, roomId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task JoinNewPlayer_AGuest_IsNotTagged()
    {
        _service.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs(Substitute.For<IPlayer>());
        var command = new JoinNewPlayerCommand(ConnectionId, "ana", Guid.NewGuid());

        await command.ExecuteAsync(_context, CancellationToken.None);

        _service.DidNotReceiveWithAnyArgs().AttachAccount(default!, default);
    }

    [Fact]
    public async Task JoinNewPlayer_RoomRefusesAnAccount_TagsNobody()
    {
        _service.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs(Task.FromResult<IPlayer?>(null));
        var command = new JoinNewPlayerCommand(ConnectionId, "Vini#09291", Guid.NewGuid(), Guid.NewGuid());

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.Null(await command.Completion);
        _service.DidNotReceiveWithAnyArgs().AttachAccount(default!, default);
    }

    [Fact]
    public async Task JoinNewPlayer_RoomRefuses_ReturnsNull()
    {
        _service.CreatePlayerInRoom(default!, default!, default, default).ReturnsForAnyArgs(Task.FromResult<IPlayer?>(null));
        var command = new JoinNewPlayerCommand(ConnectionId, "ana", Guid.NewGuid());

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.Null(await command.Completion);
    }

    [Fact]
    public async Task Reconnect_Succeeds_ReturnsPlayerAndOldConnection()
    {
        var player = Substitute.For<IPlayer>();
        var roomId = Substitute.For<ITrackableId>();
        var playerId = Substitute.For<ITrackableId>();
        _service.ReconnectPlayer(roomId, playerId, ConnectionId).Returns((player, "old-conn"));
        var command = new ReconnectPlayerCommand(roomId, playerId, ConnectionId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        var result = await command.Completion;
        Assert.Same(player, result!.Player);
        Assert.Equal("old-conn", result.OldConnectionId);
    }

    [Fact]
    public async Task Reconnect_UnknownPlayer_ReturnsNull()
    {
        _service.ReconnectPlayer(default!, default!, default!)
            .ReturnsForAnyArgs(Task.FromResult<(IPlayer player, string oldPlayerConnectionId)?>(null));
        var command = new ReconnectPlayerCommand(
            Substitute.For<ITrackableId>(), Substitute.For<ITrackableId>(), ConnectionId);

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.Null(await command.Completion);
    }

    [Fact]
    public void ChangeDirection_CoalescesPerConnection()
    {
        Assert.Equal("direction:conn-1", new ChangeDirectionCommand(ConnectionId, Direction.Left).CoalesceKey);
        Assert.NotEqual(new ChangeDirectionCommand("other", Direction.Left).CoalesceKey,
            new ChangeDirectionCommand(ConnectionId, Direction.Left).CoalesceKey);
    }

    [Fact]
    public async Task Steer_Executed_ForwardsTheAngleAndReportsTheResult()
    {
        _service.SteerByPlayerId(ConnectionId, 1.25).Returns(true);
        var command = new SteerCommand(ConnectionId, 1.25);

        await command.ExecuteAsync(_context, CancellationToken.None);

        Assert.True(await command.Completion);
    }

    [Fact]
    public void Steer_CoalescesPerConnection()
        => Assert.Equal("steer:conn-1", new SteerCommand(ConnectionId, 0).CoalesceKey);

    [Fact]
    public void SetBoost_CoalescesPerConnection()
        => Assert.Equal("boost:conn-1", new SetBoostCommand(ConnectionId, true).CoalesceKey);

    [Fact]
    public void Shoot_IsNeverCoalesced()
        => Assert.IsNotAssignableFrom<ICoalescableCommand>(new ShootCommand(ConnectionId));

    [Fact]
    public async Task Abandon_BeforeExecution_CancelsCompletion()
    {
        var command = new ShootCommand(ConnectionId);

        command.Abandon();

        await Assert.ThrowsAsync<TaskCanceledException>(() => command.Completion);
    }
}
