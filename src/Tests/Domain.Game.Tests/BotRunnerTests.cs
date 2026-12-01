using Domain.Game.Entities;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Domain.Game.Tests;

public sealed class BotRunnerTests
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
    /// <summary>What the random numbers are: skills, names and the chance of a shot come from it.</summary>
    private double _roll = 0.5;
    private readonly ReservedNames _reserved = new();
    private readonly BotAccounts _accounts = new();

    public BotRunnerTests()
    {
        _room.Guid.Returns(Guid.NewGuid());
        _room.Width = 2000;
        _room.Height = 2000;
        _state = new GameState(_room);
        _gameStates.CreatePlayerInRoom(default!, default!, default).ReturnsForAnyArgs(call =>
            Task.FromResult<IPlayer?>(AddSnake(call.ArgAt<string>(0), call.ArgAt<string>(1), 500, 500)));
        _gameStates.DisconnectPlayer(default!, default!).ReturnsForAnyArgs(call =>
            Task.FromResult(_state.Players.Remove(call.ArgAt<ITrackableId>(1).Guid)));
    }

    private static BotOptions Options(Func<BotOptions, BotOptions>? change = null)
    {
        var options = new BotOptions { TargetSnakes = 3, MaxBotsPerRoom = 5, SpawnIntervalSeconds = 4, LingerSeconds = 60, MinScoreToShoot = 6, ShotChance = 0.6, FillAtOnce = false };
        return change?.Invoke(options) ?? options;
    }

    private BotRunner Runner(BotOptions? options = null, Func<double>? random = null, PerkRules? perks = null)
    {
        var inForce = options ?? Options();
        return new BotRunner(inForce, new BotBrain(inForce), _gameStates, _playerRooms, Microsoft.Extensions.Options.Options.Create(new SnakeConfiguration { HeadSize = 15, Speed = 15 }),
            _time, random ?? (() => _roll), _reserved, _accounts, perks: perks);
    }

    /// <summary>Numbers that go round [0, 1) in sevenths: each bot gets a seed of its own, so the bots of a room differ.</summary>
    private static Func<double> Turning()
    {
        var turn = 0;
        return () => (turn++ % 7 + 0.5) / 7;
    }

    /// <summary>The heading each bot steered to last.</summary>
    private Dictionary<string, double> LastSteers()
        => _gameStates.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IGameStateService.SteerByPlayerId))
            .GroupBy(call => (string)call.GetArguments()[0]!)
            .ToDictionary(calls => calls.Key, calls => (double)calls.Last().GetArguments()[1]!);

    private Player AddSnake(string id, string name, double x, double y, long score = 0)
    {
        var player = new Player(Guid.NewGuid(), name)
        {
            Id = id, CurrentPosition = new PointAxis { X = x, Y = y }, Path = [new PointAxis { X = x, Y = y }], Score = score
        };
        _state.Players.Add(player.Guid, player);
        return player;
    }

    private Player AddPerson(string name = "ana", double x = 1500, double y = 1500) => AddSnake("conn-" + name, name, x, y);

    private IPlayer[] Bots() => _state.Players.Values.Where(player => BotIdentity.IsBot(player.Id)).ToArray();

    private async Task PassAsync(BotRunner runner, double seconds)
    {
        _time.Now = _time.Now.AddSeconds(seconds);
        await runner.UpdateAsync(_state);
    }

    /// <summary>Looks at the room once a second for a while, as the game loop would, only slower.</summary>
    private async Task PlayAsync(BotRunner runner, int seconds)
    {
        foreach (var _ in Enumerable.Range(0, seconds)) await PassAsync(runner, 1);
    }

    [Fact]
    public async Task Update_WithAPersonInTheRoom_TheFirstBotComesAfterOneInterval()
    {
        AddPerson();
        var runner = Runner();
        await runner.UpdateAsync(_state);

        await PassAsync(runner, 3.9);
        Assert.Empty(Bots());

        await PassAsync(runner, 0.1);
        Assert.Single(Bots());
    }

    [Fact]
    public async Task Update_BotsComeOneAtATime_UntilTheRoomHoldsItsTarget()
    {
        AddPerson();
        var runner = Runner();

        await PlayAsync(runner, 5);
        Assert.Single(Bots());

        await PlayAsync(runner, 30);
        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public async Task Update_FillAtOnce_TheFirstPersonFindsEveryBotThere()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true, TargetSnakes = 5 }));

        await runner.UpdateAsync(_state);

        Assert.Equal(4, Bots().Length);
        Assert.Equal(4, Bots().Select(bot => bot.Name).Distinct().Count());
    }

    [Fact]
    public async Task Update_FillAtOnce_TheBotsStartWithTheMassOfASnakeThatPlayed()
    {
        AddPerson();
        _roll = 0.5;
        var runner = Runner(Options(options => options with { FillAtOnce = true, MaxStartScore = 40 }));

        await runner.UpdateAsync(_state);

        Assert.All(Bots(), bot => Assert.Equal(20, bot.Score));
    }

    [Fact]
    public async Task Update_FillAtOnce_ABotThatDiedLater_IsReplacedAfterTheInterval()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true }));
        await runner.UpdateAsync(_state);
        _state.Players.Remove(Bots()[0].Guid);

        await PassAsync(runner, 1);
        Assert.Single(Bots());

        await PassAsync(runner, 3);
        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public async Task Update_FillAtOnce_NobodyInTheRoom_NoBotComes()
    {
        var runner = Runner(Options(options => options with { FillAtOnce = true }));

        await PlayAsync(runner, 10);

        Assert.Empty(Bots());
    }

    [Fact]
    public async Task Update_FillAtOnce_AfterTheBotsLeft_ThePersonThatComesFindsTheRoomFullAgain()
    {
        var person = AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true }));
        await runner.UpdateAsync(_state);
        _state.Players.Remove(person.Guid);
        await PlayAsync(runner, 61);
        Assert.Empty(Bots());

        AddPerson("bia");
        await PassAsync(runner, 1);

        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public void BotsFor_IsWhatAPersonFinds_AndNoneWhereBotsDoNotGo()
    {
        var runner = Runner();

        Assert.Equal(3, runner.BotsFor(_room, 0));
        Assert.Equal(2, runner.BotsFor(_room, 1));
        _room.IsPrivate.Returns(true);
        Assert.Equal(0, runner.BotsFor(_room, 0));
    }

    [Fact]
    public async Task Update_ABotWhoseNameHasAnAccount_PlaysOnIt()
    {
        var account = Guid.NewGuid();
        _accounts.Set(new Dictionary<string, Guid> { ["fang"] = account });
        AddPerson();
        var runner = Runner(Options(options => options with { Names = ["Fang"], TargetSnakes = 2 }));

        await PlayAsync(runner, 5);

        _gameStates.Received(1).AttachAccount(Bots().Single(), account);
    }

    [Fact]
    public async Task Update_ABotThatBoughtCosmetics_WearsThem_AndOneThatDidNotIsPlain()
    {
        _accounts.Set(new Dictionary<string, Guid> { ["fang"] = Guid.NewGuid() }, looks: new Dictionary<string, PlayerLook> { ["FANG"] = new("skin-gold", "glow-fire") });
        AddPerson();
        var runner = Runner(Options(options => options with { Names = ["Fang", "Pixel"], TargetSnakes = 3 }));

        await PlayAsync(runner, 12);

        var bots = Bots().ToDictionary(bot => bot.Name);
        Assert.Equal(("skin-gold", "glow-fire"), (bots["Fang"].Skin, bots["Fang"].Glow));
        Assert.Equal(((string?)null, (string?)null), (bots["Pixel"].Skin, bots["Pixel"].Glow));
    }

    [Fact]
    public async Task Update_ABotWithSkills_HasThem_AsAPersonOfItsLevelWould_AndOneWithoutHasNone()
    {
        _accounts.Set(new Dictionary<string, Guid> { ["fang"] = Guid.NewGuid() }, skills: new Dictionary<string, string> { ["FANG"] = "aim:2,range:1" });
        AddPerson();
        var runner = Runner(Options(options => options with { Names = ["Fang", "Pixel"], TargetSnakes = 3 }));

        await PlayAsync(runner, 12);

        var bots = Bots().ToDictionary(bot => bot.Name);
        Assert.Equal(new Dictionary<string, int> { ["aim"] = 2, ["range"] = 1 }, bots["Fang"].Skills);
        Assert.Empty(bots["Pixel"].Skills);
    }

    [Fact]
    public async Task Update_OpenBots_HaveNoSkills()
    {
        HostAskedFor(2);
        _accounts.Set(new Dictionary<string, Guid> { ["Fang"] = Guid.NewGuid() }, ["Fang"], skills: new Dictionary<string, string> { ["Fang"] = "aim:2" });
        AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true, Names = ["Fang"] }));

        await runner.UpdateAsync(_state);

        Assert.NotEmpty(Bots());
        Assert.All(Bots(), bot => Assert.Empty(bot.Skills));
    }

    [Fact]
    public async Task Update_WhenTheManagerToldTheNamesToPlayUnder_BotsUseThose()
    {
        _accounts.Set(new Dictionary<string, Guid>(), ["dani_42"]);
        AddPerson();
        var runner = Runner(Options(options => options with { Names = ["Fang"], TargetSnakes = 2 }));

        await PlayAsync(runner, 5);

        Assert.Equal("dani_42", Bots().Single().Name);
    }

    [Fact]
    public async Task Update_ABotWhoseNameHasNoAccount_PlaysWithoutOne()
    {
        AddPerson();
        var runner = Runner();

        await PlayAsync(runner, 5);

        Assert.Single(Bots());
        _gameStates.DidNotReceiveWithAnyArgs().AttachAccount(default!, default);
    }

    [Fact]
    public async Task Update_EachPersonTakesThePlaceOfABot()
    {
        AddPerson("ana");
        AddPerson("bo");
        var runner = Runner();

        await PlayAsync(runner, 30);

        Assert.Single(Bots());
    }

    [Fact]
    public async Task Update_APersonThatJoinsAFullHouse_TakesThePlaceOfTheSmallestBot()
    {
        AddPerson("ana");
        var runner = Runner();
        await PlayAsync(runner, 30);
        var (big, small) = (Bots()[0], Bots()[1]);
        (big.Score, small.Score) = (40, 3);

        AddPerson("bo");
        await PassAsync(runner, 0.01);

        Assert.Equal([big], Bots());
    }

    [Fact]
    public async Task Update_AsPeopleFillTheRoom_TheBotsAllLeave()
    {
        AddPerson("ana");
        var runner = Runner();
        await PlayAsync(runner, 30);

        AddPerson("bo");
        AddPerson("cy");
        await PassAsync(runner, 0.01);

        Assert.Empty(Bots());
        Assert.Equal(3, _state.Players.Count);
    }

    [Fact]
    public async Task Update_ARoomThatHoldsFewerPeopleThanTheTarget_IsFilledUpToWhatItHolds()
    {
        _playerRooms.CapacityOf(_room).Returns(2);
        AddPerson();
        var runner = Runner();

        await PlayAsync(runner, 30);

        Assert.Single(Bots());
    }

    [Fact]
    public async Task Update_ARoomForFewerPeopleThanTheServerTakes_IsFilledInProportion()
    {
        _playerRooms.CapacityOf(_room).Returns(8);
        _playerRooms.ServerCapacity.Returns(30);
        AddPerson();
        var runner = Runner(Options(options => options with { TargetSnakes = 8, MaxBotsPerRoom = 8, FillAtOnce = true }));

        await runner.UpdateAsync(_state);

        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public async Task Update_ARoomAtItsCapacityOfPeople_HasNoBot_HoweverHighTheTarget()
    {
        _playerRooms.CapacityOf(_room).Returns(2);
        AddPerson("ana");
        var runner = Runner(Options(options => options with { TargetSnakes = 20 }));
        await PlayAsync(runner, 30);
        Assert.Single(Bots());

        AddPerson("bo");
        await PlayAsync(runner, 30);

        Assert.Empty(Bots());
    }

    [Fact]
    public async Task Update_ARoomFullOfPeople_GetsNoBot()
    {
        foreach (var name in new[] { "ana", "bo", "cy" }) AddPerson(name);
        var runner = Runner();

        await PlayAsync(runner, 30);

        Assert.Empty(Bots());
    }

    [Fact]
    public async Task Update_NeverMoreBotsThanTheMost()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { TargetSnakes = 20, MaxBotsPerRoom = 2 }));

        await PlayAsync(runner, 60);

        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public async Task Update_BotsPlayUnderDifferentNames_NoneThatAPersonUses()
    {
        AddPerson("Noodle");
        var runner = Runner(Options(options => options with { Names = ["Noodle", "Fang", "Pixel"] }));

        await PlayAsync(runner, 30);

        Assert.Equal(["Fang", "Pixel"], Bots().Select(bot => bot.Name).Order());
    }

    [Fact]
    public async Task Update_APersonComesInUnderTheNameOfABot_ThatBotLeaves()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { TargetSnakes = 4, Names = ["Fang", "Pixel", "Byte"] }));
        await PlayAsync(runner, 30);
        Assert.Contains(Bots(), bot => bot.Name == "Fang");

        AddPerson("fang", 100, 100);
        await runner.UpdateAsync(_state);

        Assert.DoesNotContain(Bots(), bot => string.Equals(bot.Name, "fang", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public async Task Update_BotsNeverPlayUnderANameAnAccountHas()
    {
        AddPerson();
        _reserved.Set(["fang", "PIXEL"]);
        var runner = Runner(Options(options => options with { Names = ["Fang", "Pixel", "Byte", "Noodle"] }));

        await PlayAsync(runner, 30);

        Assert.Equal(["Byte", "Noodle"], Bots().Select(bot => bot.Name).Order());
    }

    [Fact]
    public async Task Update_WithEveryNameAnAccountHas_ABotGetsOneWithANumber()
    {
        AddPerson();
        _reserved.Set(["Fang"]);
        var runner = Runner(Options(options => options with { TargetSnakes = 2, Names = ["Fang"] }));

        await PlayAsync(runner, 30);

        var name = Assert.Single(Bots()).Name;
        Assert.StartsWith("Fang ", name);
        Assert.False(_reserved.Contains(name));
    }

    [Fact]
    public async Task Update_WithEveryNameTaken_ABotStillGetsOneOfItsOwn()
    {
        AddPerson("Fang");
        var runner = Runner(Options(options => options with { Names = ["Fang"] }));

        await PlayAsync(runner, 30);

        Assert.Equal(3, _state.Players.Values.Select(player => player.Name).Distinct().Count());
    }

    [Fact]
    public async Task Update_NobodyInTheRoom_NoBotComes()
    {
        var runner = Runner();

        await PlayAsync(runner, 30);

        Assert.Empty(Bots());
    }

    [Fact]
    public async Task Update_APrivateRoom_GetsNoBots()
    {
        _room.IsPrivate.Returns(true);
        AddPerson();
        var runner = Runner();

        await PlayAsync(runner, 30);

        Assert.Empty(Bots());
    }

    [Fact]
    public async Task Update_APrivateRoom_GetsBotsWhenTheSettingsSaySo()
    {
        _room.IsPrivate.Returns(true);
        AddPerson();
        var runner = Runner(Options(options => options with { InPrivateRooms = true }));

        await PlayAsync(runner, 30);

        Assert.Equal(2, Bots().Length);
    }

    private void HostAskedFor(int bots, BotDifficulty difficulty = BotDifficulty.Normal, bool isPrivate = true)
    {
        _room.IsPrivate.Returns(isPrivate);
        _room.Gameplay.Returns(new RoomGameplay { Bots = bots, BotDifficulty = difficulty });
    }

    [Fact]
    public async Task Update_APrivateRoomWhoseHostAskedForBots_GetsThem_UnderOpenNames()
    {
        HostAskedFor(2);
        AddPerson();
        var runner = Runner(Options(options => options with { Names = ["Fang", "Pixel", "Byte"] }));

        await PlayAsync(runner, 30);

        var names = Bots().Select(bot => bot.Name).ToArray();
        Assert.Equal(2, names.Length);
        Assert.All(names, name => Assert.Contains(name, new[] { "BOT_Fang", "BOT_Pixel", "BOT_Byte" }));
        Assert.Equal(2, names.Distinct().Count());
    }

    [Fact]
    public async Task Update_AsManyOpenBotsAsAsked_EvenAboveWhatFillsAPublicRoom()
    {
        HostAskedFor(6);
        _playerRooms.CapacityOf(_room).Returns(10);
        AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true, TargetSnakes = 3, MaxBotsPerRoom = 2 }));

        await runner.UpdateAsync(_state);

        Assert.Equal(6, Bots().Length);
        Assert.All(Bots(), bot => Assert.True(OpenBots.HasName(bot.Name)));
    }

    [Fact]
    public async Task Update_OpenBots_NeverFillTheRoomBeyondItsCapacity_APersonTakesThePlaceOfOne()
    {
        HostAskedFor(5);
        _playerRooms.CapacityOf(_room).Returns(4);
        AddPerson("ana");
        var runner = Runner(Options(options => options with { FillAtOnce = true }));
        await runner.UpdateAsync(_state);
        Assert.Equal(3, Bots().Length);

        AddPerson("bo");
        await PassAsync(runner, 0.01);

        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public async Task Update_OpenBots_PlayOnNoAccount_AndWearNothing()
    {
        HostAskedFor(2);
        _accounts.Set(new Dictionary<string, Guid> { ["Fang"] = Guid.NewGuid(), ["BOT_Fang"] = Guid.NewGuid() }, ["Fang"],
            new Dictionary<string, PlayerLook> { ["Fang"] = new("gold", null, null) });
        AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true, Names = ["Fang"] }));

        await runner.UpdateAsync(_state);

        Assert.NotEmpty(Bots());
        _gameStates.DidNotReceiveWithAnyArgs().AttachAccount(default!, default);
        Assert.All(Bots(), bot => Assert.True(string.IsNullOrEmpty(bot.Skin)));
    }

    [Fact]
    public async Task Update_ASurvivalRoom_GetsNoBots_EvenWhenTheSettingsFillPrivateRooms()
    {
        _room.IsPrivate.Returns(true);
        _room.Gameplay.Returns(new RoomGameplay { Mode = GameMode.Survival });
        AddPerson();
        var runner = Runner(Options(options => options with { InPrivateRooms = true, FillAtOnce = true }));

        await PlayAsync(runner, 30);

        Assert.Empty(Bots());
        Assert.Equal(0, runner.BotsFor(_room, 1));
    }

    [Fact]
    public async Task Update_ASurvivalRoom_GetsNoOpenBots_WhateverItsHostAskedFor()
    {
        _room.IsPrivate.Returns(true);
        _room.Gameplay.Returns(new RoomGameplay { Bots = 3, Mode = GameMode.Survival });
        AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true }));

        await PlayAsync(runner, 30);

        Assert.Empty(Bots());
    }

    [Fact]
    public async Task Update_ASurvivalRoom_NeverHasTheBotsThatFillOpenRooms_EvenIfItWereOpen()
    {
        _room.IsPrivate.Returns(false);
        _room.Gameplay.Returns(new RoomGameplay { Mode = GameMode.Survival });
        AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true }));

        await PlayAsync(runner, 30);

        Assert.Empty(Bots());
        Assert.Equal(0, runner.BotsFor(_room, 1));
    }

    [Fact]
    public async Task Update_APublicRoom_NeverHasOpenBots_WhateverItsGameplaySays()
    {
        HostAskedFor(3, isPrivate: false);
        AddPerson();
        var runner = Runner(Options(options => options with { Names = ["Fang", "Pixel", "Byte"] }));

        await PlayAsync(runner, 30);

        Assert.Equal(2, Bots().Length);
        Assert.All(Bots(), bot => Assert.False(OpenBots.HasName(bot.Name)));
    }

    [Fact]
    public async Task Update_TheBotsThatPassForPeople_NeverTakeTheNameOfAnOpenBot()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { Names = ["BOT_Fang", "bot_pixel", "Byte", "Noodle"] }));

        await PlayAsync(runner, 30);

        Assert.Equal(["Byte", "Noodle"], Bots().Select(bot => bot.Name).Order());
    }

    /// <summary>In ten seconds, about as many thoughts as its reaction time allows, at the slowest and the quickest of its difficulty, give or take 15%.</summary>
    [Theory]
    [InlineData(BotDifficulty.Easy, 24, 43)]
    [InlineData(BotDifficulty.Normal, 24, 105)]
    [InlineData(BotDifficulty.Hard, 44, 105)]
    public async Task Update_AnOpenBot_ThinksAsOftenAsItsDifficultyLetsIt(BotDifficulty difficulty, int least, int most)
    {
        HostAskedFor(1, difficulty);
        AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true }));
        await runner.UpdateAsync(_state);
        _gameStates.ClearReceivedCalls();

        foreach (var _ in Enumerable.Range(0, 1000)) await PassAsync(runner, 0.01);

        var thoughts = _gameStates.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IGameStateService.SteerByPlayerId));
        Assert.InRange(thoughts, least, most);
    }

    [Fact]
    public void BotsFor_APrivateRoomWhoseHostAskedForBots_CountsThem()
    {
        HostAskedFor(3);
        _playerRooms.CapacityOf(_room).Returns(8);

        Assert.Equal(3, Runner().BotsFor(_room, 1));
    }

    [Fact]
    public async Task Update_SwitchedOff_NoBotComes_AndTheOnesThereLeave()
    {
        AddPerson();
        AddSnake(BotIdentity.NewId(), "Fang", 100, 100);
        var runner = Runner(Options(options => options with { Enabled = false }));

        await PlayAsync(runner, 30);

        Assert.Empty(Bots());
    }

    [Fact]
    public async Task Update_ABotThatDied_IsReplacedAfterTheInterval()
    {
        AddPerson();
        var runner = Runner();
        await PlayAsync(runner, 30);
        _state.Players.Remove(Bots()[0].Guid);

        await PlayAsync(runner, 4);

        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public async Task Update_AfterTheLastPersonLeft_TheBotsPlayOnForAWhile()
    {
        var person = AddPerson();
        var runner = Runner();
        await PlayAsync(runner, 30);
        _state.Players.Remove(person.Guid);

        await PlayAsync(runner, 59);

        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public async Task Update_WithNoPersonForLong_TheBotsLeave()
    {
        var person = AddPerson();
        var runner = Runner();
        await PlayAsync(runner, 30);
        _state.Players.Remove(person.Guid);

        await PlayAsync(runner, 61);

        Assert.Empty(_state.Players);
    }

    [Fact]
    public async Task Update_WhileNoPersonIsThere_NoNewBotComes()
    {
        var person = AddPerson();
        var runner = Runner();
        await PlayAsync(runner, 5);
        _state.Players.Remove(person.Guid);

        await PlayAsync(runner, 30);

        Assert.Single(Bots());
    }

    [Fact]
    public async Task Update_APersonBackBeforeTheBotsLeft_FindsThemThere_AndTheWaitStartsOver()
    {
        var person = AddPerson();
        var runner = Runner();
        await PlayAsync(runner, 30);
        _state.Players.Remove(person.Guid);
        await PlayAsync(runner, 50);

        person = AddPerson();
        await PlayAsync(runner, 5);
        _state.Players.Remove(person.Guid);
        await PlayAsync(runner, 50);

        Assert.Equal(2, Bots().Length);
    }

    [Fact]
    public async Task Update_ABotSteers()
    {
        AddPerson();
        var runner = Runner();

        await PlayAsync(runner, 7);

        var bot = Assert.Single(Bots());
        _gameStates.Received().SteerByPlayerId(bot.Id, Arg.Any<double>());
    }

    [Fact]
    public async Task Update_ABotActsOnWhatItSees_OnlyAReactionTimeLater()
    {
        AddPerson();
        var runner = Runner();
        await PlayAsync(runner, 5);
        _gameStates.ClearReceivedCalls();

        // It looks at once, and no bot reacts in less than 77 ms (110 ms, and 30% less at its quickest).
        foreach (var _ in Enumerable.Range(0, 7)) await PassAsync(runner, 0.01);
        _gameStates.DidNotReceiveWithAnyArgs().SteerByPlayerId(default!, default);

        foreach (var _ in Enumerable.Range(0, 100)) await PassAsync(runner, 0.01);
        _gameStates.ReceivedWithAnyArgs().SteerByPlayerId(default!, default);
    }

    [Fact]
    public async Task Update_ABotThinksNoFasterThanItReacts_AndNotLikeClockwork()
    {
        AddPerson();
        var runner = Runner();
        await PlayAsync(runner, 5);
        var bot = Assert.Single(Bots());
        var steeredAt = new List<double>();
        var seconds = 0.0;
        _gameStates.When(states => states.SteerByPlayerId(bot.Id, Arg.Any<double>())).Do(_ => steeredAt.Add(seconds));

        for (; seconds < 10; seconds += 0.01) await PassAsync(runner, 0.01);

        var gaps = steeredAt.Zip(steeredAt.Skip(1), (before, after) => Math.Round(after - before, 2)).ToArray();
        Assert.InRange(steeredAt.Count, 10000 / 455, 10000 / 77);
        Assert.True(gaps.Distinct().Count() > 3, $"The gaps between its actions were {string.Join(", ", gaps)}");
    }

    [Fact]
    public async Task Update_ADeadBot_DoesNothing()
    {
        AddPerson();
        var runner = Runner();
        await PlayAsync(runner, 5);
        Bots()[0].IsAlive = false;
        _gameStates.ClearReceivedCalls();

        await PassAsync(runner, 1);

        _gameStates.DidNotReceiveWithAnyArgs().SteerByPlayerId(default!, default);
    }

    /// <summary>Settings under which a bot with a head straight ahead always fires, and judges its line exactly: what is left to see is whether the runner acts.</summary>
    private static BotOptions TriggerHappy(BotOptions options)
        => options with { TargetSnakes = 2, ShotChance = 1, HeadShotEagerness = 1000, MaxAimErrorDegrees = 0, SlipChance = 0 };

    [Fact]
    public async Task Update_ABotWithAnotherSnakeAhead_AndMassToSpend_Shoots_AReactionTimeAfterItSawIt()
    {
        var person = AddPerson(x: 700, y: 500);
        var runner = Runner(Options(TriggerHappy));
        await PlayAsync(runner, 5);
        var bot = Assert.Single(Bots());
        bot.Score = 10;

        await PassAsync(runner, 1);
        await _gameStates.DidNotReceiveWithAnyArgs().Shoot(default!, default!, default!);
        await PassAsync(runner, 1);

        await _gameStates.Received(1).Shoot(_state, _room, bot);
        Assert.NotEqual(person.Guid, bot.Guid);
    }

    [Fact]
    public async Task Update_WithTheShotChanceAtZero_BotsNeverShoot()
    {
        AddPerson(x: 700, y: 500);
        var runner = Runner(Options(options => TriggerHappy(options) with { ShotChance = 0 }));
        await PlayAsync(runner, 5);
        Bots()[0].Score = 10;

        await PlayAsync(runner, 3);

        await _gameStates.DidNotReceiveWithAnyArgs().Shoot(default!, default!, default!);
    }

    [Fact]
    public async Task Update_AShotComingAtABot_ItSteersOutOfItsLine()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { TargetSnakes = 2 }));
        await PlayAsync(runner, 5);
        var bot = Assert.Single(Bots());
        var shot = Substitute.For<IObstacle>();
        shot.Guid.Returns(Guid.NewGuid());
        shot.CreatedyBy.Returns(Substitute.For<ITrackableId>());
        shot.CurrentPosition.Returns(new PointAxis { X = 680, Y = 500 });
        var direction = Substitute.For<IMovementDirection>();
        direction.Axis.Returns(new PointAxis { X = -1, Y = 0 });
        shot.Direction.Returns(direction);
        _state.Obstacles.Add(shot.Guid, shot);
        _gameStates.ClearReceivedCalls();

        await PlayAsync(runner, 2);

        _gameStates.Received(1).SteerByPlayerId(bot.Id, Arg.Is<double>(angle => Math.Abs(angle) > 0.3));
    }

    [Fact]
    public async Task Update_ABotThatIsStillReloading_DoesNotShoot()
    {
        AddPerson(x: 700, y: 500);
        var runner = Runner(Options(TriggerHappy));
        await PlayAsync(runner, 5);
        var bot = Assert.Single(Bots());
        bot.Score = 10;
        bot.ShotCooldownTicks = 3;

        await PlayAsync(runner, 3);

        await _gameStates.DidNotReceiveWithAnyArgs().Shoot(default!, default!, default!);
    }

    [Fact]
    public async Task Update_ABotWithNothingAhead_DoesNotShoot()
    {
        AddPerson();
        var runner = Runner(Options(TriggerHappy));
        await PlayAsync(runner, 5);
        Bots()[0].Score = 10;

        await PlayAsync(runner, 3);

        await _gameStates.DidNotReceiveWithAnyArgs().Shoot(default!, default!, default!);
    }

    [Theory]
    [InlineData(BotDifficulty.Easy)]
    [InlineData(BotDifficulty.Hard)]
    public async Task AddAsync_BringsInABotOfTheDifficultyAsked_ThatPassesForAPerson_AndPlays(BotDifficulty difficulty)
    {
        var runner = Runner(Options(options => options with { Names = ["Fang"] }));

        var bot = await runner.AddAsync(_state, difficulty);
        foreach (var _ in Enumerable.Range(0, 100)) await PassAsync(runner, 0.01);

        Assert.NotNull(bot);
        Assert.Equal("Fang", bot.Name);
        Assert.True(BotIdentity.IsBot(bot.Id));
        _gameStates.Received().SteerByPlayerId(bot.Id, Arg.Any<double>());
    }

    [Fact]
    public async Task AddAsync_ABotOfAHardDifficulty_ThinksFasterThanAnEasyOne()
    {
        var runner = Runner(Options(options => options with { Names = ["Fang", "Pixel"] }));
        var easy = (await runner.AddAsync(_state, BotDifficulty.Easy))!;
        var hard = (await runner.AddAsync(_state, BotDifficulty.Hard))!;

        foreach (var _ in Enumerable.Range(0, 500)) await PassAsync(runner, 0.01);

        int Steers(IPlayer bot) => _gameStates.ReceivedCalls().Count(call =>
            call.GetMethodInfo().Name == nameof(IGameStateService.SteerByPlayerId) && (string)call.GetArguments()[0]! == bot.Id);
        Assert.True(Steers(hard) > Steers(easy) * 1.3, $"hard {Steers(hard)}, easy {Steers(easy)}");
    }

    [Fact]
    public async Task Update_AZoneAnnounced_EveryBotFarFromTheCircleMarked_HeadsForIt()
    {
        HostAskedFor(4);
        AddPerson();
        var runner = Runner(Options(options => options with { FillAtOnce = true }), Turning());
        await runner.UpdateAsync(_state);
        foreach (var (bot, index) in Bots().Select((bot, index) => (bot, index)))
            (bot.CurrentPosition, bot.Path) = (new PointAxis { X = 200 + 200 * index, Y = 500 }, [new PointAxis { X = 200 + 200 * index, Y = 500 }]);
        // 1300 or more from its middle, the circle 200 wide: even the greediest bot draws nearer.
        (_room.Width, _room.Height) = (4000, 4000);
        _state.Zone = new WorldZone(400, 1800, 3000, 200, WorldZonePhase.Warning, _time.Now.AddSeconds(2.5));

        foreach (var _ in Enumerable.Range(0, 150)) await PassAsync(runner, 0.01);

        var steers = LastSteers();
        Assert.Equal(4, Bots().Length);
        Assert.All(Bots(), bot =>
        {
            var inward = Math.Atan2(1300, 400 - bot.CurrentPosition.X);
            Assert.InRange(steers[bot.Id], inward - 0.35, inward + 0.35);
        });
    }

    [Fact]
    public async Task Update_APrizeAcrossTheRoom_MostBotsGoForIt_AsEveryCompassPointsThere()
    {
        HostAskedFor(6);
        AddPerson();
        _state.Foods.Add(Guid.NewGuid(), new Food(Guid.NewGuid()) { Position = new PointAxis { X = 400, Y = 1300 }, Kind = FoodKind.Prize, Value = 20 });
        var runner = Runner(Options(options => options with { FillAtOnce = true }), Turning());

        foreach (var _ in Enumerable.Range(0, 150)) await PassAsync(runner, 0.01);

        var steers = LastSteers();
        var going = Bots().Count(bot => Math.Abs(steers[bot.Id] - Math.Atan2(800, -100)) < 0.3);
        Assert.True(going >= 3, $"{going} of {Bots().Length} bots went for the prize");
    }

    private IObstacle ShotAt(double x, double y, double directionX, double directionY)
    {
        var shot = Substitute.For<IObstacle>();
        shot.Guid.Returns(Guid.NewGuid());
        shot.CreatedyBy.Returns(Substitute.For<ITrackableId>());
        shot.CurrentPosition.Returns(new PointAxis { X = x, Y = y });
        var direction = Substitute.For<IMovementDirection>();
        direction.Axis.Returns(new PointAxis { X = directionX, Y = directionY });
        shot.Direction.Returns(direction);
        _state.Obstacles.Add(shot.Guid, shot);
        return shot;
    }

    [Fact]
    public async Task Update_AShotComingAtABotThatHasAShieldBurstReady_ItPressesItsAbilityKey()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { TargetSnakes = 2 }), perks: new PerkRules(new PerkOptions()));
        await PlayAsync(runner, 5);
        var bot = Assert.Single(Bots());
        bot.FoodsEaten = 33;
        bot.Abilities["shield-burst"] = default;
        ShotAt(680, 500, -1, 0);

        await PlayAsync(runner, 2);

        _gameStates.Received().UseAbilityByPlayerId(bot.Id);
    }

    [Fact]
    public async Task Update_ABotWhoseShieldBurstIsRecharging_DoesNotPressForIt()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { TargetSnakes = 2 }), perks: new PerkRules(new PerkOptions()));
        await PlayAsync(runner, 5);
        var bot = Assert.Single(Bots());
        bot.FoodsEaten = 33;
        bot.Abilities["shield-burst"] = new AbilityTimer(_time.Now.AddSeconds(30), _time.Now);
        ShotAt(680, 500, -1, 0);

        await PlayAsync(runner, 2);

        _gameStates.DidNotReceiveWithAnyArgs().UseAbilityByPlayerId(default!);
    }

    [Fact]
    public async Task Update_WithoutThePerks_ABotNeverPressesItsAbilityKey()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { TargetSnakes = 2 }));
        await PlayAsync(runner, 5);
        var bot = Assert.Single(Bots());
        bot.FoodsEaten = 33;
        bot.Abilities["shield-burst"] = default;
        ShotAt(680, 500, -1, 0);

        await PlayAsync(runner, 2);

        _gameStates.DidNotReceiveWithAnyArgs().UseAbilityByPlayerId(default!);
    }

    [Fact]
    public async Task Update_ABotJustBorn_DoesNotShoot_WhileItsProtectionLasts_ItWouldEndIt()
    {
        var person = AddPerson(x: 700, y: 500);
        var runner = Runner(Options(TriggerHappy));
        await PlayAsync(runner, 5);
        var bot = Assert.Single(Bots());
        bot.Score = 10;
        bot.SpawnProtectedUntil = _time.Now.AddSeconds(3);

        await PlayAsync(runner, 2);
        await _gameStates.DidNotReceiveWithAnyArgs().Shoot(default!, default!, default!);

        await PlayAsync(runner, 3);
        await _gameStates.Received().Shoot(_state, _room, bot);
        Assert.NotEqual(person.Guid, bot.Guid);
    }

    [Fact]
    public async Task Update_AStrikeMarkedOverABot_ItSteersOutOfIt()
    {
        AddPerson();
        var runner = Runner(Options(options => options with { TargetSnakes = 2 }));
        await PlayAsync(runner, 5);
        var bot = Assert.Single(Bots());
        _state.Strikes[Guid.NewGuid()] = new WorldStrike(560, 500, 90, _time.Now.AddSeconds(1.5));
        _gameStates.ClearReceivedCalls();

        await PlayAsync(runner, 2);

        _gameStates.Received().SteerByPlayerId(bot.Id, Arg.Is<double>(angle => Math.Abs(angle) > 2.4));
    }

    [Fact]
    public async Task Forget_AClosedRoom_StartsOverWhenSeenAgain()
    {
        AddPerson();
        var runner = Runner();
        await PlayAsync(runner, 3);

        runner.Forget(_room.Guid);
        await PassAsync(runner, 2);

        Assert.Empty(Bots());
    }
}
