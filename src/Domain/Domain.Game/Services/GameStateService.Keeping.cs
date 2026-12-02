using System.Collections.Concurrent;
using Domain.Game.Keeping;
using Domain.Game.Rules;
using Domain.Game.Stats;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Services;

/// <summary>Keeping lives (docs/GAME_DESIGN.md, 5c): the grace of a snake whose player dropped, a life leaving into keeping, and coming back.</summary>
public partial class GameStateService : ILifeKeeper
{
    /// <summary>The snakes whose player dropped, and until when they coast.</summary>
    private readonly ConcurrentDictionary<Guid, Coast> _coasting = new();

    /// <summary>Until when a snake coasts, and why.</summary>
    private sealed record Coast(DateTimeOffset Until, KeepReason Reason);

    /// <summary>The hash of the device key each snake's player joined with.</summary>
    private readonly ConcurrentDictionary<Guid, string> _resumeKeys = new();

    public void SetResumeKey(IPlayer player, string? keyHash)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (string.IsNullOrEmpty(keyHash)) _resumeKeys.TryRemove(player.Guid, out _);
        else _resumeKeys[player.Guid] = keyHash;
    }

    public string? OwnerOf(IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return KeptLifeRules.OwnerOf(player.AccountId, _resumeKeys.TryGetValue(player.Guid, out var key) ? key : null);
    }

    public bool StartCoasting(IPlayer player, DateTimeOffset until, KeepReason reason = KeepReason.Dropped)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!player.IsAlive || BotIdentity.IsBot(player.Id)) return false;
        player.IsBoosting = false;
        player.TargetHeading = player.Heading;
        player.BurstRemaining = 0;
        _coasting[player.Guid] = new Coast(until, reason);
        UpdatePlayer(player);
        return true;
    }

    public bool IsCoasting(IPlayer player) => player is not null && _coasting.ContainsKey(player.Guid);

    public async Task<IReadOnlyList<Departure>> DepartCoastedAsync(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (_coasting.IsEmpty) return [];
        var now = _clock.GetUtcNow();
        var departed = new List<Departure>();
        foreach (var (guid, coast) in _coasting.ToArray())
        {
            if (coast.Until > now || !gameState.Players.TryGetValue(guid, out var player)) continue;
            _coasting.TryRemove(guid, out _);
            if (!player.IsAlive) continue;
            if (Depart(gameState, player, coast.Reason) is { } departure) departed.Add(departure);
            else await DisconnectPlayer(gameState.Room, player);
        }
        return departed;
    }

    public Departure? Depart(IGameState gameState, IPlayer player, KeepReason reason = KeepReason.Dropped)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        ArgumentNullException.ThrowIfNull(player);
        if (!player.IsAlive || BotIdentity.IsBot(player.Id) || !gameState.Players.ContainsKey(player.Guid)) return null;
        if (KeptLifeRules.OriginOf(gameState.Room) is not { } origin || OwnerOf(player) is not { } owner) return null;
        var now = _clock.GetUtcNow();
        var stats = StatsOf(player);
        stats?.Observe(player.Score, player.Path.Count);
        var life = KeepOf(player, stats, now);
        var abandon = stats?.Finish(now, Guid.NewGuid());
        LeaveIntoKeeping(gameState, player);
        return new Departure(player, life, owner, origin, player.AccountId, abandon, reason);
    }

    /// <summary>What is kept of the snake's life, as it is now.</summary>
    private KeptLife KeepOf(IPlayer player, LifeStats? stats, DateTimeOffset now)
    {
        var life = _lives.TryGetValue(player.Guid, out var found) ? found : null;
        var seconds = stats?.Export(now).PlayedSeconds ?? (life is null ? 0 : (now - life.SpawnedAt).TotalSeconds);
        return new KeptLife
        {
            Score = Math.Max(0, player.Score),
            PeakScore = Math.Max(Math.Max(0, player.Score), _peakScores.GetValueOrDefault(player.Guid)),
            FoodsEaten = Math.Max(0, player.FoodsEaten),
            GrantedPerks = player.GrantedPerks.Distinct(StringComparer.Ordinal).Take(KeptLifeCodec.MaxPerks).ToArray(),
            TierSurges = player.TierSurges.Take(KeptLifeCodec.MaxPerks).ToDictionary(pair => pair.Key, pair => Math.Max(0, pair.Value)),
            BonusLives = Math.Clamp(player.BonusLives, 0, PerkReward.MaxLives),
            LivesUsed = Math.Max(0, player.LivesUsed),
            BoostTrailOwed = Fraction(player.BoostTrailOwed),
            RegeneratedMass = Fraction(player.RegeneratedMass),
            SecondsAlive = Math.Max(0, seconds),
            Tally = life is null ? new KeptTally() : new KeptTally { Kills = life.Kills, Turrets = life.Turrets, Vaults = life.Vaults, Prizes = life.Prizes, Bounties = life.Bounties },
            Stats = stats?.Export(now),
        };
    }

    private static double Fraction(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 0.999_999) : 0;

    /// <summary>
    /// Takes the snake out of the room as a snake that left, but the life goes on elsewhere: no mass falls (it is not dead) and no report is sent. Its
    /// best score is told to the score boards now (they keep the best, so telling it again when the life ends changes nothing).
    /// </summary>
    private void LeaveIntoKeeping(IGameState gameState, IPlayer player)
    {
        gameState.Players.Remove(player.Guid);
        _coasting.TryRemove(player.Guid, out _);
        _resumeKeys.TryRemove(player.Guid, out _);
        _lifeStats.TryRemove(player.Guid, out _);
        _finishedStats.TryRemove(player.Guid, out _);
        ForgetLife(player);
        ReportScore(player);
        _playerRoomService.DisconnectPlayer(player, gameState.Room);
        _playerService.Delete(player);
    }

    public void ResumeLife(IGameState gameState, IPlayer player, KeptLife life)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(life);
        if (gameState.Room.GameplayOf().IsSurvival || !player.IsAlive || !KeptLifeCodec.IsPlausible(life)) return;
        var now = _clock.GetUtcNow();
        player.Score = life.Score;
        player.FoodsEaten = life.FoodsEaten;
        player.GrantedPerks = life.GrantedPerks.ToList();
        player.TierSurges = new Dictionary<string, int>(life.TierSurges);
        player.BonusLives = life.BonusLives;
        player.LivesUsed = life.LivesUsed;
        player.BoostTrailOwed = life.BoostTrailOwed;
        player.RegeneratedMass = life.RegeneratedMass;
        _peakScores[player.Guid] = Math.Max(life.PeakScore, life.Score);
        _lives[player.Guid] = new SnakeLife(now - TimeSpan.FromSeconds(life.SecondsAlive))
        {
            Kills = life.Tally.Kills, Turrets = life.Tally.Turrets, Vaults = life.Tally.Vaults, Prizes = life.Tally.Prizes, Bounties = life.Tally.Bounties,
        };
        // One life for the stats: the life of the account goes on where it was, and the time away is not counted.
        if (player.AccountId is not null && life.Stats is { } stats) _lifeStats[player.Guid] = LifeStats.Resume(stats, now);
        RefreshPerks(gameState, player);
        UpdatePlayer(player);
    }

    public TakenOver? TakeOver(IGameState gameState, Guid playerId, string connectionId, string? keyHash)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (!gameState.Players.TryGetValue(playerId, out var player) || BotIdentity.IsBot(player.Id)) return null;
        if (_resumeKeys.TryGetValue(player.Guid, out var expected) && !string.Equals(expected, keyHash, StringComparison.Ordinal)) return null;
        return TakeOver(player, connectionId);
    }

    public TakenOver? TakeOverCoasting(IGameState gameState, string owner, string connectionId, string? keyHash)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var player = gameState.Players.Values.FirstOrDefault(snake => snake.IsAlive && IsCoasting(snake) && OwnerOf(snake) == owner);
        if (player is null) return null;
        if (!string.IsNullOrEmpty(keyHash)) _resumeKeys[player.Guid] = keyHash;
        return TakeOver(player, connectionId);
    }

    private TakenOver TakeOver(IPlayer player, string connectionId)
    {
        var old = player.Id;
        player.Id = connectionId;
        _coasting.TryRemove(player.Guid, out _);
        UpdatePlayer(player);
        return new TakenOver(player, old);
    }

    /// <summary>Forgets what was kept about a snake that left the room for good.</summary>
    private void ForgetKeeping(IPlayer player)
    {
        _coasting.TryRemove(player.Guid, out _);
        _resumeKeys.TryRemove(player.Guid, out _);
    }
}
