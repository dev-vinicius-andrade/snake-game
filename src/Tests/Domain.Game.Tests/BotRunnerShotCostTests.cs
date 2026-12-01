using Domain.Game.Entities;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>A bot reads what a pull of its trigger costs from its own mass and perks, so a bot with a big volley does not shoot itself thin.</summary>
public sealed class BotRunnerShotCostTests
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

    public BotRunnerShotCostTests()
    {
        _room.Guid.Returns(Guid.NewGuid());
        _room.Width = 2000;
        _room.Height = 2000;
        _state = new GameState(_room);
        _gameStates.CreatePlayerInRoom(default!, default!, default).ReturnsForAnyArgs(call =>
            Task.FromResult<IPlayer?>(AddSnake(call.ArgAt<string>(0), call.ArgAt<string>(1), 500, 500)));
    }

    private static BotOptions Triggers()
        => new()
        {
            TargetSnakes = 2, MaxBotsPerRoom = 5, SpawnIntervalSeconds = 4, LingerSeconds = 60, MinScoreToShoot = 6, FillAtOnce = false,
            ShotChance = 1, HeadShotEagerness = 1000, MaxAimErrorDegrees = 0, SlipChance = 0
        };

    private static PerkRules BigVolleys()
        => new(new PerkOptions
        {
            Perks =
            [
                new() { Id = "triple", Name = "Triple", FoodsRequired = 1, Effect = PerkEffect.ExtraShots, Amount = 2 },
                new() { Id = "burst", Name = "Burst", FoodsRequired = 1, Effect = PerkEffect.BurstShot, Amount = 2 }
            ]
        });

    private BotRunner Runner(PerkRules? perks)
    {
        var options = Triggers();
        return new BotRunner(options, new BotBrain(options), _gameStates, _playerRooms,
            Options.Create(new SnakeConfiguration { HeadSize = 15, Speed = 15 }), _time, () => 0.5, new ReservedNames(), new BotAccounts(), perks: perks);
    }

    private Player AddSnake(string id, string name, double x, double y)
        => AddTo(new Player(Guid.NewGuid(), name)
        {
            Id = id, CurrentPosition = new PointAxis { X = x, Y = y }, Path = [new PointAxis { X = x, Y = y }]
        });

    private Player AddTo(Player player)
    {
        _state.Players.Add(player.Guid, player);
        return player;
    }

    private async Task PlayAsync(BotRunner runner, int seconds)
    {
        foreach (var _ in Enumerable.Range(0, seconds))
        {
            _time.Now = _time.Now.AddSeconds(1);
            await runner.UpdateAsync(_state);
        }
    }

    private async Task<IPlayer> BotNextToAPerson(BotRunner runner, long mass, int foodsEaten)
    {
        AddSnake("conn-ana", "ana", 700, 500);
        await PlayAsync(runner, 5);
        var bot = _state.Players.Values.Single(player => BotIdentity.IsBot(player.Id));
        bot.Score = mass;
        bot.FoodsEaten = foodsEaten;
        return bot;
    }

    [Fact]
    public async Task ABotWithABigVolleyAndLittleMass_KeepsItsFire_ThatIsWhatAPullWouldTakeFromIt()
    {
        var runner = Runner(BigVolleys());
        await BotNextToAPerson(runner, mass: 10, foodsEaten: 1);

        await PlayAsync(runner, 4);

        // Nine shots a pull at one mass each: nine mass of ten gone in one pull. It holds fire.
        await _gameStates.DidNotReceiveWithAnyArgs().Shoot(default!, default!, default!);
    }

    [Fact]
    public async Task ABotWithABigVolleyAndMassToSpare_Shoots()
    {
        var runner = Runner(BigVolleys());
        var bot = await BotNextToAPerson(runner, mass: 60, foodsEaten: 1);

        await PlayAsync(runner, 4);

        await _gameStates.Received().Shoot(_state, _room, bot);
    }

    [Fact]
    public async Task ABotWithoutTheirPerks_ShootsAtTheSameMassAsBefore()
    {
        var runner = Runner(BigVolleys());
        var bot = await BotNextToAPerson(runner, mass: 10, foodsEaten: 0);

        await PlayAsync(runner, 4);

        await _gameStates.Received().Shoot(_state, _room, bot);
    }
}
