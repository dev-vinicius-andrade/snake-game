using System.Collections.Concurrent;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Services;

/// <summary>
/// The rule mechanics (docs/RULE_MECHANICS.md): the moments of the game told to <see cref="RuleMoments"/> (each one array check when no rule answers it),
/// and the paths their effects go through (<see cref="IRuleWorld"/>).
/// </summary>
public partial class GameStateService : IRuleWorld
{
    private readonly RuleMoments? _ruleMoments;

    /// <summary>When each snake still playing was born (or, for a life that came back, would have been).</summary>
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _bornAt = new();

    /// <summary>The snakes that came back with a life that was kept, until a rule of their birth asks.</summary>
    private readonly ConcurrentDictionary<Guid, byte> _cameBack = new();

    private bool RulesWant(RuleTrigger trigger) => _ruleMoments is { } moments && moments.Wants(trigger);

    private void NoteBorn(IGameState gameState, IPlayer player)
    {
        _bornAt[player.Guid] = _clock.GetUtcNow();
        if (RulesWant(RuleTrigger.Spawn)) _ruleMoments!.RecordLate(gameState.Room.Guid, RuleTrigger.Spawn, player);
    }

    private void NoteCameBack(IPlayer player, double secondsAlive)
    {
        _bornAt[player.Guid] = _clock.GetUtcNow() - TimeSpan.FromSeconds(Math.Max(0, secondsAlive));
        if (_ruleMoments?.Catalog.Wants(RuleTrigger.Spawn) == true) _cameBack[player.Guid] = 0;
    }

    /// <summary>The account's level-up waiting since its last life, taken at this spawn: a LevelUp moment when a rule answers it.</summary>
    private void NoteAccount(IPlayer player, Guid accountId)
    {
        if (_ruleMoments is not { } moments || !moments.TakeLevelUp(accountId, out var level) || !moments.Wants(RuleTrigger.LevelUp)) return;
        if (FindGameState(player) is { } gameState) moments.RecordLate(gameState.Room.Guid, RuleTrigger.LevelUp, player, level);
    }

    private void NoteAte(IGameState gameState, IPlayer player, IFood food)
    {
        if (RulesWant(RuleTrigger.Eat)) Record(gameState, RuleTrigger.Eat, player, null, food.Value);
        var picked = food.Kind == FoodKind.Prize || !string.IsNullOrWhiteSpace(food.GrantsPerk) || food.Reward is { IsEmpty: false };
        if (picked) NotePicked(gameState, player, food.GrantsPerk);
    }

    /// <summary>The snake took a perk or a reward: the tier of the perk it names (0 for none), and the perks it has now.</summary>
    private void NotePicked(IGameState gameState, IPlayer player, string? perkId)
    {
        if (!RulesWant(RuleTrigger.PickPerk)) return;
        var tier = 0;
        if (!string.IsNullOrWhiteSpace(perkId))
            for (var index = 0; index < player.Perks.Count && index < player.PerkTiers.Count; index++)
                if (player.Perks[index] == perkId) tier = player.PerkTiers[index];
        Record(gameState, RuleTrigger.PickPerk, player, null, tier, player.Perks.Count);
    }

    /// <summary>A shot of <paramref name="shooter"/> took <paramref name="taken"/> of <paramref name="target"/>, which had <paramref name="targetMass"/>.</summary>
    private void NoteShot(IGameState gameState, IPlayer? shooter, IPlayer target, bool head, long taken, long targetMass)
    {
        if (shooter is not null && RulesWant(RuleTrigger.Hit)) Record(gameState, RuleTrigger.Hit, shooter, target, head ? 1 : 0, taken, targetMass);
        NoteHurt(gameState, target, head, taken, RuleHurtCause.Shot, shooter);
    }

    private void NoteHurt(IGameState gameState, IPlayer player, bool head, long taken, RuleHurtCause cause, IPlayer? by = null)
    {
        if (RulesWant(RuleTrigger.Hurt)) Record(gameState, RuleTrigger.Hurt, player, by, head ? 1 : 0, taken, (int)cause);
    }

    private void NoteKill(IGameState gameState, IPlayer killer, IPlayer victim)
    {
        if (RulesWant(RuleTrigger.Kill)) Record(gameState, RuleTrigger.Kill, killer, victim, victim.Score, victim.Path.Count);
    }

    private void NoteBoost(IGameState gameState, IPlayer player, long spent)
    {
        if (spent > 0 && RulesWant(RuleTrigger.Boost)) Record(gameState, RuleTrigger.Boost, player, null, spent);
    }

    private void Record(IGameState gameState, RuleTrigger trigger, IPlayer player, IPlayer? other, double a = 0, double b = 0, double c = 0)
        => _ruleMoments!.Record(gameState.Room.Guid, trigger, player, other, Describe(player), a, b, c);

    private void ForgetRuleLife(IPlayer player)
    {
        _bornAt.TryRemove(player.Guid, out _);
        _cameBack.TryRemove(player.Guid, out _);
    }

    /// <inheritdoc />
    public RuleSnake Describe(IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        var born = _bornAt.TryGetValue(player.Guid, out var at) ? at : _lives.TryGetValue(player.Guid, out var life) ? life.SpawnedAt : (DateTimeOffset?)null;
        var alive = born is { } since ? Math.Max(0, (_clock.GetUtcNow() - since).TotalSeconds) : 0;
        return new RuleSnake(Math.Max(0, player.Score), player.Path.Count, alive, player.IsBoosting ? 1 : 0);
    }

    /// <inheritdoc />
    public Point HeadOf(IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        var half = _snakeConfiguration.Value.HeadSize / 2.0;
        return new Point(player.CurrentPosition.X + half, player.CurrentPosition.Y + half);
    }

    /// <inheritdoc />
    public bool CameBack(IPlayer player) => _cameBack.TryRemove(player.Guid, out _);

    /// <inheritdoc />
    public long GiveMass(IGameState gameState, IPlayer player, long mass)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        ArgumentNullException.ThrowIfNull(player);
        if (mass <= 0 || !player.IsAlive) return 0;
        player.Score += mass;
        UpdatePlayer(player);
        return mass;
    }

    /// <inheritdoc />
    public bool TakeMass(IGameState gameState, IPlayer player, long mass, bool canKill)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        ArgumentNullException.ThrowIfNull(player);
        if (mass <= 0 || !player.IsAlive || EffectsOf(gameState, player).Invulnerable) return false;
        if (player.Score <= 0) return canKill && KillPlayer(gameState, player);
        var taken = Math.Min(mass, (long)Math.Floor(player.Score * RuleMechanicLimits.MaxTakeShare));
        if (!canKill) taken = Math.Min(taken, player.Score - RuleMechanicLimits.LeastMassLeft);
        if (taken <= 0) return false;
        LoseMass(gameState, player, taken, Math.Max(0, player.Path.Count - 1));
        TellLoss(gameState, player, taken);
        return false;
    }

    /// <inheritdoc />
    public void GivePowerUp(IGameState gameState, IPlayer player, string kind, double amount, int seconds)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        ArgumentNullException.ThrowIfNull(player);
        if (!player.IsAlive) return;
        GivePowerUp(player, new PerkReward { PowerUpEffect = kind, PowerUpAmount = amount, PowerUpSeconds = seconds });
        player.AutoFire = WithPowerUps(player, BaseEffectsOf(gameState, player)).AutoFire;
        UpdatePlayer(player);
    }

    /// <inheritdoc />
    public long CountRuleCoins(IPlayer player, long coins) => player is { IsAlive: true } ? StatsOf(player)?.AddRuleCoins(coins) ?? 0 : 0;

    /// <inheritdoc />
    public long CountRuleXp(IPlayer player, long xp) => player is { IsAlive: true } ? StatsOf(player)?.AddRuleXp(xp) ?? 0 : 0;
}
