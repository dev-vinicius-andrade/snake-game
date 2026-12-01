using Domain.Game.Entities;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>
/// Bots meet a custom event as they meet a built-in one: its strikes are in the strikes of the room and its food in the food of the room,
/// which is all a bot reads. Nothing they are given tells them it is a custom event, or tells a bot from a person.
/// </summary>
public sealed class CustomEventBotsTests
{
    private sealed class FakeTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly FakeTime _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly IGameStateService _gameStates = Substitute.For<IGameStateService>();
    private readonly IPlayerRoomService _playerRooms = Substitute.For<IPlayerRoomService>();
    private readonly IRoom _room = Substitute.For<IRoom>();
    private readonly GameState _state;

    public CustomEventBotsTests()
    {
        _room.Guid.Returns(Guid.NewGuid());
        _room.Width = 2000;
        _room.Height = 2000;
        _room.Gameplay = RoomGameplay.Default;
        _state = new GameState(_room);
        _gameStates.CreatePlayerInRoom(default!, default!, default).ReturnsForAnyArgs(call =>
            Task.FromResult<IPlayer?>(AddSnake(call.ArgAt<string>(0), call.ArgAt<string>(1), 500, 500)));
    }

    private Player AddSnake(string id, string name, double x, double y)
    {
        var player = new Player(Guid.NewGuid(), name) { Id = id, CurrentPosition = new PointAxis { X = x, Y = y }, Path = [new PointAxis { X = x, Y = y }] };
        _state.Players.Add(player.Guid, player);
        return player;
    }

    private BotRunner Bots()
    {
        var options = new BotOptions { TargetSnakes = 2, MaxBotsPerRoom = 5, SpawnIntervalSeconds = 4, LingerSeconds = 60, MinScoreToShoot = 6, ShotChance = 0.6, FillAtOnce = false };
        return new BotRunner(options, new BotBrain(options), _gameStates, _playerRooms, Microsoft.Extensions.Options.Options.Create(new SnakeConfiguration { HeadSize = 15, Speed = 15 }),
            _time, () => 0.5, new ReservedNames(), new BotAccounts());
    }

    private async Task PlayAsync(BotRunner runner, int seconds)
    {
        foreach (var _ in Enumerable.Range(0, seconds))
        {
            _time.Now = _time.Now.AddSeconds(1);
            await runner.UpdateAsync(_state);
        }
    }

    [Fact]
    public async Task AStrikeMarkedByACustomEventOverABot_ItSteersOutOfIt_AsFromLightning()
    {
        AddSnake("conn-ana", "ana", 1500, 1500);
        var runner = Bots();
        await PlayAsync(runner, 5);
        var bot = Assert.Single(_state.Players.Values, player => BotIdentity.IsBot(player.Id));
        _state.Strikes[Guid.NewGuid()] = new WorldStrike(560, 500, 90, _time.Now.AddSeconds(1.5), WorldStrikeKind.Lightning, Event: 3);
        _gameStates.ClearReceivedCalls();

        await PlayAsync(runner, 2);

        _gameStates.Received().SteerByPlayerId(bot.Id, Arg.Is<double>(angle => Math.Abs(angle) > 2.4));
    }

    [Fact]
    public void TheRunner_PutsItsStrikesAndFoodWhereEveryBotAndPersonReadsThem()
    {
        AddSnake("conn-ana", "ana", 1000, 1000);
        var foods = new List<long>();
        _gameStates.RainFood(default!, default, default, default, default).ReturnsForAnyArgs(call =>
        {
            foods.Add(call.ArgAt<long>(3));
            return Substitute.For<IFood>();
        });
        _gameStates.StrikeArea(default!, default, default, default, default, default).ReturnsForAnyArgs([]);
        var catalog = new CustomEventCatalog([CustomEventRulesTests.GoldRush()]);
        var runner = new CustomEventRunner(new WorldEventRules(new WorldEventOptions(), () => 0.5), catalog, _gameStates, _time, () => 0.5);
        runner.Update(_state);
        _time.Now = _time.Now.AddSeconds(450);
        runner.Update(_state);
        var marked = 0;
        for (var step = 0; step < 450; step++)
        {
            _time.Now = _time.Now.AddSeconds(0.1);
            runner.Update(_state);
            marked = Math.Max(marked, _state.Strikes.Count);
        }

        Assert.True(marked > 0);
        Assert.NotEmpty(foods);
        Assert.All(foods, value => Assert.Equal(4, value));
    }
}
