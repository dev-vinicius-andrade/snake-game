using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>The swarm of a survival room in the step of the room (docs/SURVIVAL_MODE.md): bites, rams, shots, food, and the run.</summary>
public sealed partial class GameStateServiceTests
{
    private readonly SwarmRules _swarmRules = new(new SurvivalOptions());

    private void MakeSurvivalRoom() => _room.Gameplay = new RoomGameplay { Mode = GameMode.Survival };

    /// <summary>A swarm with the Mites given at the middles given, filed on its grid as a step would leave it.</summary>
    private SwarmState SwarmWith(params (float X, float Y)[] mites)
    {
        MakeSurvivalRoom();
        var swarm = _swarmRules.NewSwarm(_room.Width, _room.Height);
        foreach (var (x, y) in mites) swarm.Add(EnemyKind.Mite, x, y, 1, 1, 0);
        _swarmRules.Index(swarm);
        _state.Swarm = swarm;
        return swarm;
    }

    /// <summary>One step of the swarm: two ticks.</summary>
    private async Task StepSwarmAsync(GameStateService? service = null)
    {
        await (service ?? _service).ResolveSwarm(_state);
        await (service ?? _service).ResolveSwarm(_state);
    }

    private static bool IsLiving(SwarmState swarm, int id)
    {
        for (var index = 0; index < swarm.Count; index++)
            if (swarm.Id[index] == id && swarm.Hp[index] > 0) return true;
        return false;
    }

    // The snake of these tests lies along y = 500 from x = 425 to 500 (top-left corners): the middles of its segments are 7.5 further on,
    // the head's at (507.5, 507.5), the second segment's at (447.5, 507.5).

    [Fact]
    public async Task ResolveSwarm_ANormalRoom_HasNoSwarm()
    {
        AddPlayer("a", 500, 500);

        await StepSwarmAsync();

        Assert.Null(_state.Swarm);
    }

    [Fact]
    public async Task ResolveSwarm_ASurvivalRoom_GetsItsSwarm_ThatMovesEverySecondTick()
    {
        MakeSurvivalRoom();
        AddPlayer("a", 500, 500, score: 60);

        await _service.ResolveSwarm(_state);
        Assert.NotNull(_state.Swarm);
        Assert.Equal(0, _state.Swarm!.Steps);

        await _service.ResolveSwarm(_state);
        Assert.Equal(1, _state.Swarm.Steps);
        Assert.Equal(1.0 / 30, _state.Swarm.RunSeconds, 6);
    }

    [Fact]
    public async Task ResolveSwarm_TheSwarmComesAndGrows_AndIsNoPlayer()
    {
        MakeSurvivalRoom();
        AddPlayer("a", 500, 500, score: 1000);
        _room.Width = 2280;
        _room.Height = 1320;

        for (var tick = 0; tick < 60 * 10; tick++) await _service.ResolveSwarm(_state);

        Assert.InRange(_state.Swarm!.Count, 1, 40);
        Assert.True(_state.Swarm.Count + _state.Swarm.Fallen >= 12, "the first 10 seconds bring a dozen Mites");
        Assert.Single(_state.Players);
        Assert.Single(await _service.GetScore(_state));
    }

    [Fact]
    public async Task ResolveSwarm_AMiteOnTheBody_BitesItOnce_AndBreaks()
    {
        var player = AddPlayer("a", 500, 500, score: 30);
        var swarm = SwarmWith((447.5f, 507.5f));
        var foods = _state.Foods.Count;

        await StepSwarmAsync();

        Assert.Equal(28, player.Score);
        Assert.Equal(0, swarm.Count);
        Assert.Equal(2, _state.Foods.Values.Sum(food => food.Value) - 0 * foods);
        Assert.Contains(_state.Hits, hit => hit.Kind == DamageKind.Lost && hit.TargetGuid == player.Guid && hit.Damage == 2 && hit.ShooterGuid == Guid.Empty);
        Assert.True(player.IsAlive);
    }

    [Fact]
    public async Task ResolveSwarm_APile_BitesAtMostOnceEvery150Ms()
    {
        var player = AddPlayer("a", 500, 500, score: 30);
        var swarm = SwarmWith((447.5f, 507.5f), (462.5f, 507.5f), (432.5f, 507.5f));

        await StepSwarmAsync();
        Assert.Equal(28, player.Score);
        Assert.Equal(2, swarm.Count);

        for (var step = 0; step < 3; step++) await StepSwarmAsync();
        Assert.Equal(28, player.Score);

        for (var step = 0; step < 3; step++) await StepSwarmAsync();
        Assert.Equal(26, player.Score);
    }

    [Fact]
    public async Task ResolveSwarm_ABiteThatTakesTheLastMass_Kills()
    {
        var player = AddPlayer("a", 500, 500, score: 2);
        SwarmWith((447.5f, 507.5f));

        await StepSwarmAsync();

        Assert.False(player.IsAlive);
    }

    [Fact]
    public async Task ResolveSwarm_ASnakeWithNoMass_DiesOfABite()
    {
        var player = AddPlayer("a", 500, 500, score: 0);
        SwarmWith((447.5f, 507.5f));

        await StepSwarmAsync();

        Assert.False(player.IsAlive);
    }

    [Fact]
    public async Task ResolveSwarm_AnExtraLife_SavesFromTheLastBite()
    {
        var player = AddPlayer("a", 500, 500, score: 2);
        player.BonusLives = 1;
        SwarmWith((447.5f, 507.5f));

        await StepSwarmAsync();

        Assert.True(player.IsAlive);
        Assert.Equal(1, player.LivesUsed);
        Assert.Contains(_state.Hits, hit => hit.Kind == DamageKind.Saved);
    }

    [Fact]
    public async Task ResolveSwarm_ASnakeJustBorn_IsNotBitten_AndTheMiteKeepsOn()
    {
        var player = AddPlayer("a", 500, 500, score: 30);
        player.ProtectedUntil = player.SpawnProtectedUntil = _clock.GetUtcNow().AddSeconds(3);
        var swarm = SwarmWith((447.5f, 507.5f));

        await StepSwarmAsync();

        Assert.Equal(30, player.Score);
        Assert.Equal(1, swarm.Count);
    }

    [Fact]
    public async Task ResolveSwarm_AHeadRunningIntoAMite_KillsIt_AndItLeavesItsFood()
    {
        var player = AddPlayer("a", 500, 500, score: 30);
        var swarm = SwarmWith((512f, 507.5f));

        await StepSwarmAsync();

        Assert.Equal(30, player.Score);
        Assert.Equal(0, swarm.Count);
        var food = Assert.Single(_state.Foods.Values);
        Assert.Equal(2, food.Value);
        Assert.Equal(1, swarm.Fallen);
    }

    [Fact]
    public async Task ResolveSwarm_AShot_KillsTheMiteItReaches_AndIsSpent()
    {
        var shooter = AddPlayer("a", 500, 500, score: 30);
        var swarm = SwarmWith((900f, 900f));
        var shot = AddShot(shooter, 892.5, 892.5);

        await _service.ResolveSwarm(_state);

        Assert.False(IsLiving(swarm, 1));
        Assert.False(_state.Obstacles.ContainsKey(shot.Guid));
        Assert.Equal(2, Assert.Single(_state.Foods.Values).Value);
    }

    [Fact]
    public async Task ResolveSwarm_APiercingShot_GoesOn_AndHitsEachMiteOnce()
    {
        var shooter = AddPlayer("a", 500, 500, score: 30);
        var swarm = SwarmWith((900f, 900f));
        var shot = AddShot(shooter, 892.5, 892.5);
        shot.Piercing = true;

        await _service.ResolveSwarm(_state);

        Assert.False(IsLiving(swarm, 1));
        Assert.True(_state.Obstacles.ContainsKey(shot.Guid));
        Assert.Contains(SwarmState.GuidOf(1), shot.HitPlayers);
    }

    [Fact]
    public async Task ResolveSwarm_AShotThatMisses_FliesOn()
    {
        var shooter = AddPlayer("a", 500, 500, score: 30);
        var swarm = SwarmWith((900f, 900f));
        var shot = AddShot(shooter, 700, 700);

        await _service.ResolveSwarm(_state);

        Assert.True(IsLiving(swarm, 1));
        Assert.True(_state.Obstacles.ContainsKey(shot.Guid));
    }

    [Fact]
    public async Task ResolveSwarm_WithNobodyAlive_TheRunIsOver()
    {
        var player = AddPlayer("a", 500, 500, score: 30);
        var swarm = SwarmWith((900f, 900f), (1000f, 900f));
        swarm.RunSeconds = 100;
        player.IsAlive = false;

        await StepSwarmAsync();

        Assert.Equal(0, swarm.Count);
        Assert.Equal(0, swarm.RunSeconds);
    }

    [Fact]
    public async Task CreatePlayerInRoom_InASurvivalRoom_IsBornWithMassToShoot_AndBeginsANewRun()
    {
        MakeSurvivalRoom();
        var swarm = SwarmWith((900f, 900f));
        swarm.RunSeconds = 200;

        var player = await Join("ana");

        Assert.Equal(60, player.Score);
        Assert.Equal(0, swarm.Count);
        Assert.Equal(0, swarm.RunSeconds);
    }

    [Fact]
    public async Task CreatePlayerInRoom_InASurvivalRoomWhereAFriendIsAlive_JoinsTheirRun()
    {
        AddPlayer("friend", 1500, 800, score: 40);
        var swarm = SwarmWith((900f, 900f));
        swarm.RunSeconds = 200;

        await Join("ana");

        Assert.Equal(1, swarm.Count);
        Assert.Equal(200, swarm.RunSeconds);
    }

    [Fact]
    public async Task CreatePlayerInRoom_InANormalRoom_IsBornAsBefore()
    {
        var player = await Join("ana");

        Assert.Equal(0, player.Score);
    }

    [Fact]
    public async Task DisconnectPlayer_ALifeInASurvivalRoom_IsOnNoBoardAndInNoStats()
    {
        var scores = Substitute.For<IScoreReporter>();
        var stats = Substitute.For<IStatsReporter>();
        var service = Build(_perks, statsReporter: stats, scoreReporter: scores);
        MakeSurvivalRoom();
        var player = AddPlayer("ana", 500, 500, score: 80);
        service.AttachAccount(player, Guid.NewGuid());
        await service.MovePlayer(_state, player);

        await service.DisconnectPlayer(_room, player);

        scores.DidNotReceiveWithAnyArgs().Report(default!, default, default);
        stats.DidNotReceiveWithAnyArgs().Report(default, default!);
    }
}
