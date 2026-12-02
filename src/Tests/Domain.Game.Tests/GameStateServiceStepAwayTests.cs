using Domain.Game.Keeping;
using Domain.Game.Simulation;
using Library.Commons.Game.Domain.Entities;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>Stepping away on purpose (docs/GAME_DESIGN.md, 5d): a countdown in the world, then the life in keeping; never a free dodge.</summary>
public sealed partial class GameStateServiceTests
{
    private static readonly TimeSpan Between = TimeSpan.FromMinutes(3);

    private DateTimeOffset InTen => _clock.GetUtcNow().AddSeconds(10);

    [Fact]
    public async Task SteppingAway_KeepsTheSnakeInTheWorldForTheCountdown_ThenKeepsItsLifeAsPaused()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 240);

        Assert.Equal(StepAwayAnswer.Started, _service.StepAway(_state, player, InTen, Between));
        Assert.Equal(TimeSpan.FromSeconds(10), _service.StepAwayLeft(player));
        Assert.Empty(await _service.DepartCoastedAsync(_state));
        Assert.True(_state.Players.ContainsKey(player.Guid));
        _clock.Advance(TimeSpan.FromSeconds(10));
        var departure = Assert.Single(await _service.DepartCoastedAsync(_state));

        Assert.Equal(KeepReason.Paused, departure.Reason);
        Assert.True(departure.Life.Paused);
        Assert.Equal(240, departure.Life.Score);
        Assert.False(_state.Players.ContainsKey(player.Guid));
        _playerRooms.Received().DisconnectPlayer(player, _room);
    }

    [Fact]
    public async Task DuringTheCountdown_TheSnakeIsSteeredAsBefore_AndCanStillBeKilled()
    {
        var shooter = AddPlayer("shooter", 100, 900);
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        player.TargetHeading = 1.2;
        player.IsBoosting = true;
        _service.StepAway(_state, player, InTen, Between);

        Assert.Equal(1.2, player.TargetHeading);
        Assert.True(player.IsBoosting);
        await KillAsync(_service, shooter, player);
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Empty(await _service.DepartCoastedAsync(_state));
    }

    [Fact]
    public async Task ShootingDuringTheCountdown_DoesNotCallItOff()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        _service.StepAway(_state, player, InTen, Between);

        await _service.Shoot(_state, _room, player);
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Single(await _service.DepartCoastedAsync(_state));
    }

    [Fact]
    public async Task ThePlayerMayCallItOff_AndPlayOn()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        _service.StepAway(_state, player, InTen, Between);

        Assert.True(_service.CancelStepAway(player));
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Empty(await _service.DepartCoastedAsync(_state));
        Assert.Null(_service.StepAwayLeft(player));
        Assert.False(_service.CancelStepAway(player));
    }

    [Fact]
    public void TheWantedSnake_CannotStepAway()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        _state.Bounty = new WorldBounty(player.Guid, _clock.GetUtcNow().AddMinutes(1), 10, 0);

        Assert.Equal(StepAwayAnswer.Wanted, _service.StepAway(_state, player, InTen, Between));
        Assert.Null(_service.StepAwayLeft(player));
    }

    [Fact]
    public async Task ASnakeThatBecomesWantedDuringTheCountdown_StaysAndPlaysOn()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        _service.StepAway(_state, player, InTen, Between);
        _state.Bounty = new WorldBounty(player.Guid, _clock.GetUtcNow().AddMinutes(1), 10, 0);
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Empty(await _service.DepartCoastedAsync(_state));
        Assert.True(_state.Players.ContainsKey(player.Guid));
    }

    [Fact]
    public async Task AfterComingBackFromAStepAway_TheNextWaitsAFewMinutes()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        _service.StepAway(_state, player, InTen, Between);
        _clock.Advance(TimeSpan.FromSeconds(10));
        var departure = Assert.Single(await _service.DepartCoastedAsync(_state));
        var back = await Join("vini-again");
        _service.SetResumeKey(back, KeyHash);
        _service.ResumeLife(_state, back, departure.Life);

        Assert.Equal(StepAwayAnswer.TooSoon, _service.StepAway(_state, back, InTen, Between));
        _clock.Advance(Between);
        Assert.Equal(StepAwayAnswer.Started, _service.StepAway(_state, back, InTen, Between));
    }

    [Fact]
    public async Task TheWaitBetweenStepsAway_SurvivesARestartInBetween()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        _service.StepAway(_state, player, InTen, Between);
        _clock.Advance(TimeSpan.FromSeconds(10));
        var paused = Assert.Single(await _service.DepartCoastedAsync(_state));
        var back = await Join("again");
        _service.SetResumeKey(back, KeyHash);
        _service.ResumeLife(_state, back, paused.Life);

        var restarted = _service.Depart(_state, back, KeepReason.Restart)!;
        var again = await Join("again-2");
        _service.SetResumeKey(again, KeyHash);
        _service.ResumeLife(_state, again, KeptLifeCodec.TryRead(KeptLifeCodec.Write(restarted.Life))!);

        Assert.Equal(StepAwayAnswer.TooSoon, _service.StepAway(_state, again, InTen, Between));
    }

    [Fact]
    public void AGuestWithNoKey_OrASurvivalRun_CannotStepAway()
    {
        var guest = AddPlayer("old", 500, 500, score: 40);

        Assert.Equal(StepAwayAnswer.CannotKeep, _service.StepAway(_state, guest, InTen, Between));
    }

    [Fact]
    public async Task ALinkThatDropsDuringTheCountdown_DoesNotStartItAgain()
    {
        var player = AddKeyedPlayer(_service, "vini", 500, 500, score: 40);
        _service.StepAway(_state, player, InTen, Between);
        _clock.Advance(TimeSpan.FromSeconds(6));

        _service.StartCoasting(player, _clock.GetUtcNow().AddSeconds(10));
        _clock.Advance(TimeSpan.FromSeconds(4));

        Assert.Equal(KeepReason.Paused, Assert.Single(await _service.DepartCoastedAsync(_state)).Reason);
    }

    [Fact]
    public async Task TheCommands_StartAndCallOffAStepAway()
    {
        var player = AddKeyedPlayer(_service, "c1", 500, 500, score: 40);
        var step = new StepAwayCommand("c1", InTen, Between);
        var cancel = new CancelStepAwayCommand("c1");

        await step.ExecuteAsync(Context(), CancellationToken.None);
        await cancel.ExecuteAsync(Context(), CancellationToken.None);

        Assert.Equal(new SteppingAway(StepAwayAnswer.Started, TimeSpan.FromSeconds(10)), await step.Completion);
        Assert.True(await cancel.Completion);
        Assert.Null(_service.StepAwayLeft(player));
    }
}
