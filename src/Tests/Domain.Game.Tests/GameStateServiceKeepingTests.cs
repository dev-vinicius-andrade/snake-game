using Domain.Game.Entities;
using Domain.Game.Keeping;
using Domain.Game.Services;
using Domain.Game.Rules;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>
/// Keeping lives (docs/GAME_DESIGN.md, 5c): the grace of a snake whose player dropped, a life leaving into keeping whole, and coming back as the
/// same life. Each abuse the design guards against has a test here.
/// </summary>
public sealed partial class GameStateServiceTests
{
    private static readonly string KeyHash = KeptLifeRules.HashKey("Abc_def-0123456789ABCDEFGHIJKLMNOPQRSTUVWXY")!;
    private static readonly string OtherKeyHash = KeptLifeRules.HashKey("Zyx_wvu-9876543210ZYXWVUTSRQPONMLKJIHGFEDCB")!;

    private Player AddKeyedPlayer(GameStateService service, string name, double x, double y, long score = 0)
    {
        var player = AddPlayer(name, x, y, score: score);
        service.SetResumeKey(player, KeyHash);
        return player;
    }

    [Fact]
    public async Task ACoastingSnake_StillDiesToAShot_AndItsLifeIsNotKept()
    {
        var shooter = AddPlayer("shooter", 100, 900);
        var dropped = AddKeyedPlayer(_service, "dropped", 500, 500, score: 40);
        Assert.True(_service.StartCoasting(dropped, _clock.GetUtcNow().AddSeconds(10)));

        await KillAsync(_service, shooter, dropped);
        _clock.Advance(TimeSpan.FromSeconds(11));
        var departed = await _service.DepartCoastedAsync(_state);

        Assert.Empty(departed);
        Assert.False(dropped.IsAlive);
        Assert.NotEmpty(_state.Foods);
    }

    [Fact]
    public async Task ACoastingSnake_GoesStraightOn_AndStopsBoosting()
    {
        var dropped = AddKeyedPlayer(_service, "dropped", 500, 500, score: 40);
        dropped.Heading = 0;
        dropped.TargetHeading = 1.2;
        dropped.IsBoosting = true;

        _service.StartCoasting(dropped, _clock.GetUtcNow().AddSeconds(10));

        Assert.Equal(dropped.Heading, dropped.TargetHeading);
        Assert.False(dropped.IsBoosting);
        Assert.True(_service.IsCoasting(dropped));
    }

    [Fact]
    public async Task AfterTheGrace_ALivingSnakeLeaves_WithItsWholeMassKept_AndNothingDropped()
    {
        var dropped = AddKeyedPlayer(_service, "dropped", 500, 500, score: 240);
        dropped.FoodsEaten = 9;
        _service.StartCoasting(dropped, _clock.GetUtcNow().AddSeconds(10));

        Assert.Empty(await _service.DepartCoastedAsync(_state));
        _clock.Advance(TimeSpan.FromSeconds(10));
        var departure = Assert.Single(await _service.DepartCoastedAsync(_state));

        Assert.Equal(240, departure.Life.Score);
        Assert.Equal(9, departure.Life.FoodsEaten);
        Assert.Equal("d:" + KeyHash, departure.Owner);
        Assert.Equal(KeptLifeRules.OpenOrigin, departure.Origin);
        Assert.Equal(KeepReason.Dropped, departure.Reason);
        Assert.False(_state.Players.ContainsKey(dropped.Guid));
        Assert.Empty(_state.Foods);
    }

    [Fact]
    public async Task AGuestWithNoKey_LeavesAsASnakeThatLeftAlways_Did()
    {
        var scores = Substitute.For<IScoreReporter>();
        var service = Build(_perks, scoreReporter: scores);
        var dropped = AddPlayer("old-page", 500, 500, score: 30);
        service.StartCoasting(dropped, _clock.GetUtcNow().AddSeconds(10));
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Empty(await service.DepartCoastedAsync(_state));
        Assert.False(_state.Players.ContainsKey(dropped.Guid));
        scores.Received(1).Report("old-page", null, 30);
    }

    [Fact]
    public void ABot_NeverCoasts_AndHasNoLifeToKeep()
    {
        var bot = AddPlayer(BotIdentity.NewId(), 500, 500, score: 30);
        _service.SetResumeKey(bot, KeyHash);

        Assert.False(_service.StartCoasting(bot, _clock.GetUtcNow().AddSeconds(10)));
        Assert.Null(_service.Depart(_state, bot));
    }

    [Fact]
    public async Task ASignedInLife_IsNotReportedWhenKept_ButCarriesTheReportToSendIfItNeverComesBack()
    {
        var (service, reports) = Reporting();
        var player = AddAccountPlayer(service, AccountA, "vini", 500, 500, score: 50);
        _clock.Advance(TimeSpan.FromSeconds(30));

        var departure = service.Depart(_state, player)!;

        Assert.Empty(reports);
        Assert.Equal("a:" + AccountA.ToString("N"), departure.Owner);
        Assert.Equal(AccountA, departure.AccountId);
        Assert.Equal(1, departure.AbandonReport!.Counters[StatKeys.Games]);
        Assert.Equal(0, departure.AbandonReport.Counters[StatKeys.Deaths]);
        Assert.Equal(30, departure.Life.Stats!.PlayedSeconds);
    }

    [Fact]
    public async Task AResumedLife_IsOneLife_ForTheStats_WithoutTheTimeAway()
    {
        var (service, reports) = Reporting();
        var player = AddAccountPlayer(service, AccountA, "vini", 500, 500, score: 50);
        var target = AddPlayer("target", 900, 500, length: 11, score: 5);
        await KillAsync(service, player, target);
        _clock.Advance(TimeSpan.FromSeconds(60));
        var departure = service.Depart(_state, player)!;

        _clock.Advance(TimeSpan.FromMinutes(5));
        var back = AddAccountPlayer(service, AccountA, "vini", 300, 300);
        service.ResumeLife(_state, back, departure.Life);
        _clock.Advance(TimeSpan.FromSeconds(20));
        await service.DisconnectPlayer(_room, back);

        var report = ReportOf(reports, AccountA);
        Assert.Equal(1, report.Counters[StatKeys.Games]);
        Assert.Equal(1, report.Counters[StatKeys.Kills]);
        Assert.Equal(80, report.Counters[StatKeys.PlaySeconds]);
    }

    [Fact]
    public async Task AResumedLife_HasItsMass_Perks_Lives_AndTally_ButNoPowerUpsAndReadyCooldowns()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 240);
        player.FoodsEaten = 4;
        player.GrantedPerks.Add("magnet");
        player.BonusLives = 2;
        player.PowerUps = new List<ActivePowerUp> { new("autoFire", 1, _clock.GetUtcNow().AddMinutes(1)) };
        var target = AddPlayer("target", 900, 500, length: 11, score: 5);
        await KillAsync(_service, player, target);
        var mass = player.Score;
        var foods = player.FoodsEaten;
        var departure = _service.Depart(_state, player)!;

        var back = await Join("vini-again");
        _service.ResumeLife(_state, back, departure.Life);

        Assert.Equal(mass, back.Score);
        Assert.Equal(foods, back.FoodsEaten);
        Assert.Contains("magnet", back.GrantedPerks);
        Assert.Contains("twin", back.Perks);
        Assert.Equal(2, back.BonusLives);
        Assert.Equal(1, _service.TallyOf(back).Kills);
        Assert.Empty(back.PowerUps);
        Assert.All(back.Abilities.Values, timer => Assert.True(timer.ReadyAt <= _clock.GetUtcNow()));
    }

    [Fact]
    public async Task MassIsNeitherMadeNorLost_ByTheRoundTrip()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 240);
        var foodsBefore = _state.Foods.Values.Sum(food => food.Value);

        var departure = _service.Depart(_state, player)!;
        var back = await Join("vini-again");
        var bornWith = back.Score;
        _service.ResumeLife(_state, back, departure.Life);

        Assert.Equal(0, bornWith);
        Assert.Equal(240, back.Score);
        Assert.Equal(foodsBefore, _state.Foods.Values.Sum(food => food.Value));
    }

    [Fact]
    public async Task AReturningSnake_GetsTheBirthProtectionOnce_AndShootingEndsItAsUsual()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 240);
        var departure = _service.Depart(_state, player)!;

        var back = await Join("vini-again");
        _service.ResumeLife(_state, back, departure.Life);

        Assert.Equal(_clock.GetUtcNow().AddSeconds(_rules.SpawnProtectionSeconds), back.ProtectedUntil);
        await _service.Shoot(_state, _room, back);
        Assert.Null(back.SpawnProtectedUntil);
        Assert.Null(back.ProtectedUntil);
    }

    [Fact]
    public async Task ACoastingSnake_GetsNoProtection_SoAGraceCannotBeChainedIntoInvulnerability()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 240);

        _service.StartCoasting(player, _clock.GetUtcNow().AddSeconds(10));

        Assert.Null(player.ProtectedUntil);
    }

    [Fact]
    public void TheWantedSnake_LeavingIntoKeeping_TakesNoMarkWithIt()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 240);
        _state.Bounty = new WorldBounty(player.Guid, _clock.GetUtcNow().AddMinutes(1), 10, 0);

        var departure = _service.Depart(_state, player)!;

        Assert.False(_state.Players.ContainsKey(player.Guid));
        Assert.DoesNotContain("bounty", KeptLifeCodec.Write(departure.Life), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AReconnect_WithTheKey_TakesTheSnakeOverAndEndsItsGrace()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        _service.StartCoasting(player, _clock.GetUtcNow().AddSeconds(10));

        var taken = _service.TakeOver(_state, player.Guid, "new-connection", KeyHash);

        Assert.Equal("vini", taken!.OldConnectionId);
        Assert.Equal("new-connection", player.Id);
        Assert.False(_service.IsCoasting(player));
    }

    [Fact]
    public void KnowingTheIdOfASnake_IsNotEnoughToTakeItOver()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);

        Assert.Null(_service.TakeOver(_state, player.Guid, "thief", OtherKeyHash));
        Assert.Null(_service.TakeOver(_state, player.Guid, "thief", null));
        Assert.Equal("vini", player.Id);
    }

    [Fact]
    public void ASnakeOfAnOlderPageWithNoKey_IsTakenOverByItsIdAsBefore()
    {
        var player = AddPlayer("old", 500, 500);

        Assert.NotNull(_service.TakeOver(_state, player.Guid, "new", null));
    }

    [Fact]
    public void TheOwnerJoiningAgainDuringTheGrace_TakesItsCoastingSnakeOver()
    {
        var player = AddAccountPlayer(_service, AccountA, "vini", 500, 500, score: 40);
        _service.StartCoasting(player, _clock.GetUtcNow().AddSeconds(10));

        Assert.Null(_service.TakeOverCoasting(_state, "a:" + AccountB.ToString("N"), "other", null));
        var taken = _service.TakeOverCoasting(_state, "a:" + AccountA.ToString("N"), "new", KeyHash);

        Assert.Same(player, taken!.Player);
        Assert.False(_service.IsCoasting(player));
    }

    [Fact]
    public async Task KeepLives_KeepsEveryPerson_AndLeavesTheBotsAlone()
    {
        var person = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        var guest = AddPlayer("old", 900, 500, score: 10);
        var bot = AddPlayer(BotIdentity.NewId(), 1300, 500, score: 10);
        var command = new KeepLivesCommand();

        await command.ExecuteAsync(new CommandContext(_state, _service), CancellationToken.None);
        var kept = await command.Completion;

        Assert.Equal(person, Assert.Single(kept.Departed).Player);
        Assert.Equal(KeepReason.Restart, kept.Departed[0].Reason);
        Assert.Equal(["old"], kept.NotKept);
        Assert.True(_state.Players.ContainsKey(bot.Guid));
        Assert.False(_state.Players.ContainsKey(guest.Guid));
    }

    [Fact]
    public async Task ALifeIsNotGivenBackIntoASurvivalRoom()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 240);
        var departure = _service.Depart(_state, player)!;
        var back = await Join("again");
        _room.Gameplay.Returns(new RoomGameplay { Mode = GameMode.Survival });

        _service.ResumeLife(_state, back, departure.Life);

        Assert.Equal(0, back.Score);
    }
}
