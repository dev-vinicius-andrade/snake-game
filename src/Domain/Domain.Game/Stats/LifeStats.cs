using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;

namespace Domain.Game.Stats;

/// <summary>
/// What one life of a signed-in snake did, counted while it plays and turned into a <see cref="LifeStatsReport"/> when it ends
/// (docs/ACHIEVEMENTS.md). Kept by the game loop of the snake's room only, so it is not thread safe.
/// </summary>
public sealed class LifeStats
{
    /// <summary>The most a report may carry for one key; the manager refuses more.</summary>
    public const long MaxReportedValue = 1_000_000;

    /// <summary>How close together kills must be to count as one run (<see cref="StatKeys.BestKillsIn30s"/>).</summary>
    public static readonly TimeSpan KillRun = TimeSpan.FromSeconds(30);

    private readonly DateTimeOffset _startedAt;
    private bool _died;
    private long _kills;
    private long _foods;
    private long _prizes;
    private long _bossKills;
    private long _lightningHits;
    private long _meteorHits;
    private long _bestScore;
    private long _longestSnake;
    private long _shotsFired;
    private long _shotsHit;
    private double _damageDealt;
    private double _segmentsBroken;
    private long _bounties;
    private long _mazePrizes;
    private long _zonesSurvived;
    private long _snakesEaten;
    private TimeSpan _boosted;
    private long _ruleCoins;
    private long _ruleXp;
    /// <summary>When the kills of the run going on were made, oldest first.</summary>
    private readonly Queue<DateTimeOffset> _recentKills = new();
    private long _bestKillRun;

    private LifeStats(DateTimeOffset startedAt) => _startedAt = startedAt;

    /// <summary>A life that begins now, with the snake at this mass and number of segments.</summary>
    public static LifeStats Begin(DateTimeOffset startedAt, long score, int length)
    {
        var stats = new LifeStats(startedAt);
        stats.Observe(score, length);
        return stats;
    }

    /// <summary>The snake ate something from the map: one food, whatever it credits toward perks; a prize is also counted apart.</summary>
    public void Ate(FoodKind kind)
    {
        _foods++;
        if (kind == FoodKind.Prize) _prizes++;
    }

    /// <summary>The snake killed another at <paramref name="at"/>. Kills less than <see cref="KillRun"/> apart from first to last are a run.</summary>
    public void Killed(DateTimeOffset at)
    {
        _kills++;
        _recentKills.Enqueue(at);
        while (at - _recentKills.Peek() >= KillRun) _recentKills.Dequeue();
        _bestKillRun = Math.Max(_bestKillRun, _recentKills.Count);
    }

    /// <summary>The snake killed the wanted snake and took the bounty.</summary>
    public void ClaimedBounty() => _bounties++;

    /// <summary>The snake took the prize of the maze.</summary>
    public void TookMazePrize() => _mazePrizes++;

    /// <summary>
    /// The snake opened a vault with the last shot. It counts as the feat the maze prize counted for (<see cref="StatKeys.MazePrizes"/>), so
    /// what reads that stat, the achievements of vaults opened among them, reads this too.
    /// </summary>
    public void OpenedVault() => _mazePrizes++;

    /// <summary>The snake was alive when a shrinking zone ended.</summary>
    public void SurvivedZone() => _zonesSurvived++;

    /// <summary>The snake ate every pellet a dead snake left.</summary>
    public void AteWholeSnake() => _snakesEaten++;

    /// <summary>One shot left the snake (every shot of a volley counts).</summary>
    public void ShotFired() => _shotsFired++;

    /// <summary>
    /// One of its shots hit another snake and took <paramref name="massTaken"/> off it, worth <paramref name="segmentsTaken"/> of its
    /// segments (by the mass a segment of that snake holds): the stats of damage dealt and of segments broken off add them up.
    /// </summary>
    public void ShotHit(double massTaken, double segmentsTaken)
    {
        _shotsHit++;
        _damageDealt += Math.Max(0, massTaken);
        _segmentsBroken += Math.Max(0, segmentsTaken);
    }

    /// <summary>The snake spent this long boosting.</summary>
    public void Boosted(TimeSpan time) => _boosted += time;

    /// <summary>The snake landed the last shot on the boss.</summary>
    public void BroughtDownBoss() => _bossKills++;

    /// <summary>The snake lost mass to a strike of this kind.</summary>
    public void Struck(WorldStrikeKind kind)
    {
        if (kind == WorldStrikeKind.Meteor) _meteorHits++;
        else _lightningHits++;
    }

    public void Died() => _died = true;

    /// <summary>Coins the rule mechanics gave in this life so far.</summary>
    public long RuleCoins => _ruleCoins;

    /// <summary>Experience the rule mechanics gave in this life so far.</summary>
    public long RuleXp => _ruleXp;

    /// <summary>
    /// A rule mechanic gave coins (docs/RULE_MECHANICS.md): counted up to <see cref="RuleMechanicLimits.MaxCoinsPerFiring"/> at once and
    /// <see cref="RuleMechanicLimits.MaxCoinsPerLife"/> in the life. Returns what was counted.
    /// </summary>
    public long AddRuleCoins(long coins)
    {
        var counted = Math.Clamp(coins, 0, Math.Min((long)RuleMechanicLimits.MaxCoinsPerFiring, RuleMechanicLimits.MaxCoinsPerLife - _ruleCoins));
        _ruleCoins += counted;
        return counted;
    }

    /// <summary>
    /// A rule mechanic gave experience: counted up to <see cref="RuleMechanicLimits.MaxXpPerFiring"/> at once and
    /// <see cref="RuleMechanicLimits.MaxXpPerLife"/> in the life. Returns what was counted.
    /// </summary>
    public long AddRuleXp(long xp)
    {
        var counted = Math.Clamp(xp, 0, Math.Min((long)RuleMechanicLimits.MaxXpPerFiring, RuleMechanicLimits.MaxXpPerLife - _ruleXp));
        _ruleXp += counted;
        return counted;
    }

    /// <summary>Keeps the highest mass and number of segments seen in this life.</summary>
    public void Observe(long score, int length)
    {
        _bestScore = Math.Max(_bestScore, score);
        _longestSnake = Math.Max(_longestSnake, length);
    }

    /// <summary>The report of the life, ended at <paramref name="endedAt"/>. Every value is between 0 and <see cref="MaxReportedValue"/>.</summary>
    public LifeStatsReport Finish(DateTimeOffset endedAt, Guid reportId)
    {
        var counters = new Dictionary<string, long>
        {
            [StatKeys.Games] = 1,
            [StatKeys.Deaths] = _died ? 1 : 0,
            [StatKeys.Kills] = _kills,
            [StatKeys.Foods] = _foods,
            [StatKeys.Prizes] = _prizes,
            [StatKeys.BossKills] = _bossKills,
            [StatKeys.LightningHits] = _lightningHits,
            [StatKeys.MeteorHits] = _meteorHits,
            [StatKeys.PlaySeconds] = (long)(endedAt - _startedAt).TotalSeconds,
            [StatKeys.ShotsFired] = _shotsFired,
            [StatKeys.ShotsHit] = _shotsHit,
            [StatKeys.DamageDealt] = (long)_damageDealt,
            [StatKeys.SegmentsBroken] = (long)_segmentsBroken,
            [StatKeys.BoostSeconds] = (long)_boosted.TotalSeconds,
            [StatKeys.Bounties] = _bounties,
            [StatKeys.MazePrizes] = _mazePrizes,
            [StatKeys.ZonesSurvived] = _zonesSurvived,
            [StatKeys.SnakesEaten] = _snakesEaten,
        };
        var maxima = new Dictionary<string, long>
        {
            [StatKeys.BestScore] = _bestScore,
            [StatKeys.LongestSnake] = _longestSnake,
            [StatKeys.BestKillsInLife] = _kills,
            [StatKeys.LongestLife] = (long)(endedAt - _startedAt).TotalSeconds,
            [StatKeys.BestFoodsInLife] = _foods,
            [StatKeys.BestKillsIn30s] = _bestKillRun,
            [StatKeys.BestBossKillsInLife] = _bossKills,
            [StatKeys.BestPrizesInLife] = _prizes,
            [StatKeys.BestBountiesInLife] = _bounties,
            [StatKeys.BestSnakesEatenInLife] = _snakesEaten,
            [StatKeys.BestSegmentsBrokenInLife] = (long)_segmentsBroken,
            [StatKeys.BestShotsHitInLife] = _shotsHit,
        };
        return new LifeStatsReport(reportId, Capped(counters), Capped(maxima)) { RuleCoins = _ruleCoins, RuleXp = _ruleXp };
    }

    private static IReadOnlyDictionary<string, long> Capped(Dictionary<string, long> values)
        => values.ToDictionary(pair => pair.Key, pair => Math.Clamp(pair.Value, 0, MaxReportedValue)).AsReadOnly();

    /// <summary>
    /// What the life has counted so far, to keep while the snake is away (docs/GAME_DESIGN.md, 5c). Time is told as the seconds played, not as the
    /// moment the life began, so the time away is not counted when it goes on. The kills of a run going on are not kept: a run does not go on
    /// across the time away, but the best run is.
    /// </summary>
    public LifeStatsState Export(DateTimeOffset now) => new()
    {
        PlayedSeconds = Math.Max(0, (now - _startedAt).TotalSeconds),
        Kills = _kills, Foods = _foods, Prizes = _prizes, BossKills = _bossKills, LightningHits = _lightningHits, MeteorHits = _meteorHits,
        BestScore = _bestScore, LongestSnake = _longestSnake, ShotsFired = _shotsFired, ShotsHit = _shotsHit, DamageDealt = _damageDealt,
        SegmentsBroken = _segmentsBroken, Bounties = _bounties, MazePrizes = _mazePrizes, ZonesSurvived = _zonesSurvived, SnakesEaten = _snakesEaten,
        BoostedSeconds = _boosted.TotalSeconds, BestKillRun = _bestKillRun, RuleCoins = _ruleCoins, RuleXp = _ruleXp,
    };

    /// <summary>The same life going on from <paramref name="state"/> at <paramref name="now"/>: one life, as if the time away had not been.</summary>
    public static LifeStats Resume(LifeStatsState state, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new LifeStats(now - TimeSpan.FromSeconds(Math.Max(0, state.PlayedSeconds)))
        {
            _kills = state.Kills, _foods = state.Foods, _prizes = state.Prizes, _bossKills = state.BossKills, _lightningHits = state.LightningHits,
            _meteorHits = state.MeteorHits, _bestScore = state.BestScore, _longestSnake = state.LongestSnake, _shotsFired = state.ShotsFired,
            _shotsHit = state.ShotsHit, _damageDealt = state.DamageDealt, _segmentsBroken = state.SegmentsBroken, _bounties = state.Bounties,
            _mazePrizes = state.MazePrizes, _zonesSurvived = state.ZonesSurvived, _snakesEaten = state.SnakesEaten,
            _boosted = TimeSpan.FromSeconds(Math.Max(0, state.BoostedSeconds)), _bestKillRun = state.BestKillRun,
            _ruleCoins = Math.Clamp(state.RuleCoins, 0, RuleMechanicLimits.MaxCoinsPerLife), _ruleXp = Math.Clamp(state.RuleXp, 0, RuleMechanicLimits.MaxXpPerLife),
        };
    }
}

/// <summary>What a life of a signed-in snake counted, kept with the life while it is away (<see cref="LifeStats.Export"/>, <see cref="LifeStats.Resume"/>).</summary>
public sealed record LifeStatsState
{
    public double PlayedSeconds { get; init; }
    public long Kills { get; init; }
    public long Foods { get; init; }
    public long Prizes { get; init; }
    public long BossKills { get; init; }
    public long LightningHits { get; init; }
    public long MeteorHits { get; init; }
    public long BestScore { get; init; }
    public long LongestSnake { get; init; }
    public long ShotsFired { get; init; }
    public long ShotsHit { get; init; }
    public double DamageDealt { get; init; }
    public double SegmentsBroken { get; init; }
    public long Bounties { get; init; }
    public long MazePrizes { get; init; }
    public long ZonesSurvived { get; init; }
    public long SnakesEaten { get; init; }
    public double BoostedSeconds { get; init; }
    public long BestKillRun { get; init; }

    /// <summary>Coins the rule mechanics gave in the life; a life kept before them has none.</summary>
    public long RuleCoins { get; init; }

    /// <summary>Experience the rule mechanics gave in the life.</summary>
    public long RuleXp { get; init; }

    /// <summary>True when every number is one a life can have: none below 0, none past what a report may carry, no NaN.</summary>
    public bool IsPlausible()
    {
        long[] counts = [Kills, Foods, Prizes, BossKills, LightningHits, MeteorHits, BestScore, LongestSnake, ShotsFired, ShotsHit, Bounties, MazePrizes,
            ZonesSurvived, SnakesEaten, BestKillRun];
        double[] amounts = [PlayedSeconds, DamageDealt, SegmentsBroken, BoostedSeconds];
        return counts.All(count => count is >= 0 and <= LifeStats.MaxReportedValue * 10)
               && amounts.All(amount => double.IsFinite(amount) && amount >= 0 && amount <= LifeStats.MaxReportedValue * 10.0)
               && RuleCoins is >= 0 and <= RuleMechanicLimits.MaxCoinsPerLife && RuleXp is >= 0 and <= RuleMechanicLimits.MaxXpPerLife;
    }
}
