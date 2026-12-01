using Domain.Game.Entities;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Color = Domain.Game.Entities.Color;

namespace Domain.Game.Services;

/// <summary>
/// The swarm of a survival room (docs/SURVIVAL_MODE.md): it is shot at every tick and moves every second one, inside the step of the
/// room. Its enemies are not players: they are in no ranking, count or stat. A bite takes mass, as a mine or the zone does (mass is life);
/// what touched what and how the swarm moves are in <see cref="SwarmRules"/>.
/// </summary>
public partial class GameStateService
{
    /// <summary>The swarm moves every this many ticks: as often as the snapshots go out, twice the distance each time.</summary>
    public const int SwarmStepEveryTicks = 2;

    private readonly SwarmRules _swarmRules;
    private readonly Color _swarmDropColor;

    public Task ResolveSwarm(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (SwarmOf(gameState) is not { } swarm) return Task.CompletedTask;
        swarm.Ticks++;
        HitSwarmWithShots(gameState, swarm);
        if (swarm.Ticks % SwarmStepEveryTicks == 0) StepSwarm(gameState, swarm);
        return Task.CompletedTask;
    }

    /// <summary>The swarm of a survival room, made the first time it is asked for; none in any other room.</summary>
    private SwarmState? SwarmOf(IGameState gameState)
    {
        if (gameState.Room.GameplayOf().IsSurvival) return gameState.Swarm ??= _swarmRules.NewSwarm(gameState.Room.Width, gameState.Room.Height);
        if (gameState.Swarm is not null) gameState.Swarm = null;
        return null;
    }

    /// <summary>
    /// One step of the swarm: the snakes it chases, the enemies born, moved, brought back from afar, and what they touched. With nobody
    /// alive to chase, the run is over: the swarm is gone and the clock back at zero.
    /// </summary>
    private void StepSwarm(IGameState gameState, SwarmState swarm)
    {
        var people = ChasedBy(gameState, swarm);
        if (people == 0)
        {
            if (swarm.Count > 0 || swarm.RunSeconds > 0) swarm.Reset();
            return;
        }
        var seconds = _tickRateService.TickRate.TotalSeconds * SwarmStepEveryTicks;
        swarm.RunSeconds += seconds;
        _swarmRules.Spawn(swarm, _swarmRules.SpawnsDue(swarm, people, seconds));
        _swarmRules.Move(swarm, seconds);
        _swarmRules.Recycle(swarm);
        _swarmRules.FindContacts(swarm);
        ApplySwarmContacts(gameState, swarm);
        _swarmRules.Settle(swarm);
    }

    /// <summary>Gives the swarm the living snakes to chase: the middle of each head, half its width, and the middle of each body segment.</summary>
    private int ChasedBy(IGameState gameState, SwarmState swarm)
    {
        swarm.ClearTargets();
        var half = _snakeConfiguration.Value.HeadSize / 2.0;
        foreach (var (_, player) in gameState.Players)
        {
            if (!player.IsAlive || player.Path.Count == 0) continue;
            var head = player.CurrentPosition;
            var target = swarm.AddTarget(player.Guid, (float)Wrapped(head.X + half, swarm.Width), (float)Wrapped(head.Y + half, swarm.Height), (float)(WidthOf(player) / 2));
            var body = ToPoints(player.Path);
            for (var segment = 0; segment < body.Length - 1; segment++)
                swarm.AddBodyPoint(target, segment, (float)Wrapped(body[segment].X + half, swarm.Width), (float)Wrapped(body[segment].Y + half, swarm.Height));
        }
        return swarm.TargetCount;
    }

    /// <summary>A head that touched an enemy rams it; an enemy that touched a body bites it and breaks.</summary>
    private void ApplySwarmContacts(IGameState gameState, SwarmState swarm)
    {
        for (var contact = 0; contact < swarm.ContactCount; contact++)
        {
            var enemy = swarm.ContactEnemy[contact];
            if (swarm.Hp[enemy] <= 0) continue;
            if (!gameState.Players.TryGetValue(swarm.TargetGuid[swarm.ContactTarget[contact]], out var player) || !player.IsAlive) continue;
            if (swarm.ContactSegment[contact] < 0) RamEnemy(gameState, swarm, enemy, player);
            else BiteSnake(gameState, swarm, enemy, player, swarm.ContactSegment[contact]);
        }
    }

    /// <summary>A head running into an enemy hurts it, more when boosting: a Mite dies before it can bite.</summary>
    private void RamEnemy(IGameState gameState, SwarmState swarm, int enemy, IPlayer player)
    {
        swarm.Hp[enemy] -= (short)_swarmRules.RamDamage(player.IsBoosting);
        if (swarm.Hp[enemy] <= 0) KillEnemy(gameState, swarm, enemy);
    }

    /// <summary>
    /// A Mite bites the body it touched and breaks, leaving nothing. The bite takes mass from around that segment, where it falls as food,
    /// less what armor spares; one that takes the last of it, or finds none, kills (an extra life saves once). A snake that cannot be hurt
    /// (just born, a shield, a power-up) is not bitten, nor one bitten a moment ago: the Mite keeps on.
    /// </summary>
    private void BiteSnake(IGameState gameState, SwarmState swarm, int enemy, IPlayer player, int segment)
    {
        var effects = EffectsOf(gameState, player);
        if (effects.Invulnerable || !_swarmRules.TryBite(swarm, player.Guid)) return;
        swarm.Hp[enemy] = 0;
        swarm.Fallen++;
        var bite = _swarmRules.BiteMass(HitPart.Body, effects.DamageFactor);
        if (SwarmRules.BiteKills(bite, player.Score))
        {
            var before = player.Score;
            if (KillPlayer(gameState, player)) TellLoss(gameState, player, before);
            return;
        }
        LoseMass(gameState, player, bite, Math.Clamp(segment, 0, Math.Max(0, player.Path.Count - 1)));
        TellLoss(gameState, player, bite);
    }

    /// <summary>An enemy brought down leaves its food where it was: ordinary food, a heal and growth like any other.</summary>
    private void KillEnemy(IGameState gameState, SwarmState swarm, int enemy)
    {
        swarm.Hp[enemy] = 0;
        swarm.Fallen++;
        var drop = _swarmRules.Options.MiteDrop;
        if (drop <= 0) return;
        var half = _snakeConfiguration.Value.HeadSize / 2.0;
        var at = new Point(Wrapped(swarm.X[enemy] - half, swarm.Width), Wrapped(swarm.Y[enemy] - half, swarm.Height));
        AddPellet(gameState, new PelletDrop(at, drop), _swarmDropColor);
    }

    /// <summary>
    /// Every shot of a snake that reaches a living enemy takes a hit point from it and is spent; a piercing one hits each enemy once and
    /// goes on. Looked up on the grid of the swarm, which the last step left.
    /// </summary>
    private void HitSwarmWithShots(IGameState gameState, SwarmState swarm)
    {
        if (swarm.Count == 0 || gameState.Obstacles.Count == 0) return;
        var half = _snakeConfiguration.Value.HeadSize / 2.0;
        List<Guid>? spent = null;
        foreach (var (_, shot) in gameState.Obstacles)
        {
            if (!gameState.Players.ContainsKey(shot.CreatedyBy.Guid)) continue;
            var x = Wrapped(shot.CurrentPosition.X + half, swarm.Width);
            var y = Wrapped(shot.CurrentPosition.Y + half, swarm.Height);
            var hit = _swarmRules.ShotHit(swarm, x, y, shot.Size / 2.0, shot.Piercing ? shot.HitPlayers : null);
            if (hit < 0) continue;
            if (shot.Piercing) shot.HitPlayers.Add(SwarmState.GuidOf(swarm.Id[hit]));
            else (spent ??= new List<Guid>()).Add(shot.Guid);
            swarm.Hp[hit] -= 1;
            if (swarm.Hp[hit] <= 0) KillEnemy(gameState, swarm, hit);
        }
        if (spent is null) return;
        foreach (var guid in spent) gameState.Obstacles.Remove(guid);
    }

    /// <summary>
    /// A snake born in a survival room has mass to shoot with at once. When nobody else is alive in the room, a new run begins: the swarm
    /// of the last one is gone and its clock at zero.
    /// </summary>
    private void BeginSurvivalLife(IGameState gameState, IPlayer player)
    {
        player.Score = Math.Max(player.Score, _swarmRules.Options.StartMass);
        foreach (var (_, other) in gameState.Players)
            if (other.IsAlive && other.Guid != player.Guid) return;
        gameState.Swarm?.Reset();
    }

    /// <summary>
    /// A life in a survival room counts for nothing of the normal game (docs/SURVIVAL_MODE.md, section 5): its stats and its best mass are
    /// forgotten, not reported. Survival's own records come later.
    /// </summary>
    private void ForgetRecords(IPlayer player)
    {
        _finishedStats.TryRemove(player.Guid, out _);
        _lifeStats.TryRemove(player.Guid, out _);
        _peakScores.TryRemove(player.Guid, out _);
    }
}
