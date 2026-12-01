namespace Library.Commons.Game.Domain.Entities;

/// <summary>The numbers kept for a signed-in player over all the lives it plays. See docs/ACHIEVEMENTS.md.</summary>
public static class StatKeys
{
    // Counters: a game server reports how much one life added, the manager adds it up.
    public const string Games = "games";
    public const string Deaths = "deaths";
    public const string Kills = "kills";
    public const string Foods = "foods";
    public const string Prizes = "prizes";
    public const string BossKills = "bossKills";
    public const string LightningHits = "lightningHits";
    public const string MeteorHits = "meteorHits";
    public const string PlaySeconds = "playSeconds";
    public const string ShotsFired = "shotsFired";
    public const string ShotsHit = "shotsHit";
    public const string DamageDealt = "damageDealt";
    public const string SegmentsBroken = "segmentsBroken";
    public const string BoostSeconds = "boostSeconds";
    /// <summary>Bounties claimed: the wanted snake killed while it was wanted.</summary>
    public const string Bounties = "bounties";
    /// <summary>Prizes of the maze taken.</summary>
    public const string MazePrizes = "mazePrizes";
    /// <summary>Shrinking zones lived through to their end.</summary>
    public const string ZonesSurvived = "zonesSurvived";
    /// <summary>Dead snakes eaten whole: every pellet one left, by the same snake.</summary>
    public const string SnakesEaten = "snakesEaten";

    // Maxima: a game server reports the best of one life, the manager keeps the highest ever.
    public const string BestScore = "bestScore";
    public const string LongestSnake = "longestSnake";
    public const string BestKillsInLife = "bestKillsInLife";
    public const string LongestLife = "longestLife";
    public const string BestFoodsInLife = "bestFoodsInLife";
    /// <summary>The most kills of one life that fell within half a minute of each other.</summary>
    public const string BestKillsIn30s = "bestKillsIn30s";
    /// <summary>Turrets brought down in one life.</summary>
    public const string BestBossKillsInLife = "bestBossKillsInLife";
    public const string BestPrizesInLife = "bestPrizesInLife";
    public const string BestBountiesInLife = "bestBountiesInLife";
    public const string BestSnakesEatenInLife = "bestSnakesEatenInLife";
    public const string BestSegmentsBrokenInLife = "bestSegmentsBrokenInLife";
    public const string BestShotsHitInLife = "bestShotsHitInLife";

    public static IReadOnlyList<string> Counters { get; } =
        [Games, Deaths, Kills, Foods, Prizes, BossKills, LightningHits, MeteorHits, PlaySeconds, ShotsFired, ShotsHit, DamageDealt, SegmentsBroken, BoostSeconds, Bounties, MazePrizes, ZonesSurvived, SnakesEaten];

    public static IReadOnlyList<string> Maxima { get; } =
    [
        BestScore, LongestSnake, BestKillsInLife, LongestLife, BestFoodsInLife, BestKillsIn30s, BestBossKillsInLife, BestPrizesInLife,
        BestBountiesInLife, BestSnakesEatenInLife, BestSegmentsBrokenInLife, BestShotsHitInLife,
    ];

    /// <summary>
    /// The stats a life reports for itself, so that a condition of a one-life achievement (<see cref="AchievementScopes.OneLife"/>) can be checked against that life
    /// alone: every counter but <see cref="Games"/> (always 1) and <see cref="Deaths"/> (0 or 1, whether it ended in a death), and every maximum (a report carries the best
    /// of the one life it tells). Nothing is added to a life for this: they are the numbers a life already counts.
    /// </summary>
    public static IReadOnlyList<string> PerLife { get; } = Counters.Where(key => key != Games && key != Deaths).Concat(Maxima).ToList();

    public static bool IsPerLife(string key) => PerLife.Contains(key);

    public static bool IsCounter(string key) => Counters.Contains(key);

    public static bool IsMaximum(string key) => Maxima.Contains(key);
}

/// <summary>
/// How hard an achievement is to get, set by whoever made it (docs/ACHIEVEMENTS.md, Tiers): the colour of its badge, and which badge a
/// player wears. It does not follow how many players hold it. <see cref="Unique"/> is above them all: one player holds it at a time.
/// </summary>
public static class AchievementTiers
{
    public const string Common = "common";
    public const string Uncommon = "uncommon";
    public const string Rare = "rare";
    public const string Epic = "epic";
    public const string Legendary = "legendary";
    public const string Unique = "unique";

    /// <summary>Easiest first.</summary>
    public static IReadOnlyList<string> All { get; } = [Common, Uncommon, Rare, Epic, Legendary, Unique];

    public static bool IsKnown(string? tier) => tier is not null && All.Contains(tier);

    /// <summary>0 for common up to 5 for unique; 0 for a tier that is not one.</summary>
    public static int Rank(string? tier) => Math.Max(0, tier is null ? 0 : All.ToList().IndexOf(tier));
}

/// <summary>One thing an achievement asks for: a stat that reaches a threshold.</summary>
public sealed record AchievementCondition(string Stat, long Threshold);

/// <summary>
/// Where the conditions of an achievement are checked (docs/ACHIEVEMENTS.md, Combined achievements): <see cref="Lifetime"/> against the totals of the account,
/// <see cref="OneLife"/> against the numbers of one life, all of them in that same life.
/// </summary>
public static class AchievementScopes
{
    public const string Lifetime = "lifetime";
    public const string OneLife = "oneLife";

    public static IReadOnlyList<string> All { get; } = [Lifetime, OneLife];

    public static bool IsKnown(string? scope) => scope is not null && All.Contains(scope);
}

/// <summary>
/// An achievement: unlocked once a stat reaches a threshold, or, when it is a combined one, once every condition holds. Texts are in the client, by id (en and pt).
/// One of the <see cref="AchievementTiers.Unique"/> tier has a single holder: the first player whose stat reaches the threshold keeps it for good,
/// or, when it is a <paramref name="Title"/>, it belongs to whoever has the highest value of the stat and passes on when that is beaten.
/// </summary>
/// <param name="Icon">A game-icons.net name such as game-icons:snake (see docs/PERKS.md, Icons).</param>
/// <param name="Tier">One of <see cref="AchievementTiers"/>.</param>
/// <param name="Title">Only for the unique tier, on a maximum: held by the record holder, not by the first to get there.</param>
/// <param name="Scope">One of <see cref="AchievementScopes"/>: the totals of the account, or one single life.</param>
/// <param name="Also">The conditions after the first one (<paramref name="Stat"/> at <paramref name="Threshold"/>), which all must hold too; none for an ordinary achievement.</param>
public sealed record AchievementDefinition(string Id, string Icon, string Stat, long Threshold, string Tier = AchievementTiers.Common, bool Title = false,
    string Scope = AchievementScopes.Lifetime, IReadOnlyList<AchievementCondition>? Also = null)
{
    public bool IsUnique => Tier == AchievementTiers.Unique;

    /// <summary>Two definitions are the same when every part is, the other conditions compared one by one (not by the list they happen to be in).</summary>
    public bool Equals(AchievementDefinition? other)
        => other is not null && Id == other.Id && Icon == other.Icon && Stat == other.Stat && Threshold == other.Threshold && Tier == other.Tier
           && Title == other.Title && Scope == other.Scope && (Also ?? []).SequenceEqual(other.Also ?? []);

    public override int GetHashCode() => HashCode.Combine(Id, Icon, Stat, Threshold, Tier, Title, Scope, (Also ?? []).Count);

    /// <summary>The most conditions an achievement has.</summary>
    public const int MaxConditions = 4;

    /// <summary>Every condition, the first one first. All of them must hold.</summary>
    public IReadOnlyList<AchievementCondition> Conditions
        => Also is { Count: > 0 } ? [new AchievementCondition(Stat, Threshold), .. Also] : [new AchievementCondition(Stat, Threshold)];

    /// <summary>More than one thing is asked for.</summary>
    public bool IsCombined => Also is { Count: > 0 };

    public bool IsOneLife => Scope == AchievementScopes.OneLife;

    /// <summary>
    /// Whether the conditions hold. A one-life achievement is checked against <paramref name="inThisLife"/> alone, the numbers of the life that just ended; any other
    /// against <paramref name="inTotal"/>, what the account has over all its lives.
    /// </summary>
    public bool IsReached(Func<string, long> inTotal, Func<string, long> inThisLife)
    {
        var value = IsOneLife ? inThisLife : inTotal;
        return Conditions.All(condition => value(condition.Stat) >= condition.Threshold);
    }
}

/// <summary>An achievement of the game as it <paramref name="Was"/> and as it <paramref name="Is"/> now, under the same id.</summary>
public sealed record AchievementRework(AchievementDefinition Was, AchievementDefinition Is);

public static class Achievements
{
    public static IReadOnlyList<AchievementDefinition> Defaults { get; } =
    [
        new("first-steps", "game-icons:snake", StatKeys.Games, 1),
        new("regular", "game-icons:hourglass", StatKeys.Games, 25),
        new("marathon", "game-icons:sands-of-time", StatKeys.PlaySeconds, 3600, AchievementTiers.Uncommon),
        new("first-blood", "game-icons:pointy-sword", StatKeys.Kills, 1),
        new("hunter", "game-icons:crosshair", StatKeys.Kills, 25, AchievementTiers.Uncommon),
        new("slayer", "game-icons:burning-skull", StatKeys.Kills, 100, AchievementTiers.Rare),
        new("rampage", "game-icons:fire-ray", StatKeys.BestKillsInLife, 5, AchievementTiers.Rare),
        new("glutton", "game-icons:sparkles", StatKeys.Foods, 500),
        new("big-snake", "game-icons:dragon-head", StatKeys.LongestSnake, 60),
        new("giant", "game-icons:anvil", StatKeys.LongestSnake, 150, AchievementTiers.Uncommon),
        new("high-score", "game-icons:trophy", StatKeys.BestScore, 200, AchievementTiers.Uncommon),
        new("champion", "game-icons:crown", StatKeys.BestScore, 1000, AchievementTiers.Rare),
        new("treasure-hunter", "game-icons:star-formation", StatKeys.Prizes, 10),
        new("boss-slayer", "game-icons:turret", StatKeys.BossKills, 1, AchievementTiers.Uncommon),
        new("boss-hunter", "game-icons:cannon", StatKeys.BossKills, 10, AchievementTiers.Rare),
        new("lightning-rod", "game-icons:lightning-storm", StatKeys.LightningHits, 10, AchievementTiers.Uncommon),
        new("meteor-magnet", "game-icons:meteor-impact", StatKeys.MeteorHits, 10, AchievementTiers.Uncommon),
        new("veteran", "game-icons:stopwatch", StatKeys.PlaySeconds, 36000, AchievementTiers.Rare),
        new("hooked", "game-icons:cycle", StatKeys.Games, 100, AchievementTiers.Rare),
        new("apex", "game-icons:rune-sword", StatKeys.Kills, 500, AchievementTiers.Epic),
        new("fruit-fanatic", "game-icons:triple-corn", StatKeys.Foods, 5000, AchievementTiers.Uncommon),
        new("never-give-up", "game-icons:broken-skull", StatKeys.Deaths, 50, AchievementTiers.Uncommon),
        new("legend", "game-icons:diamond-hard", StatKeys.BestScore, 5000, AchievementTiers.Epic),
        new("world-eater", "game-icons:whirlwind", StatKeys.BestScore, 7500, AchievementTiers.Epic),
        new("prize-hoarder", "game-icons:heart-plus", StatKeys.Prizes, 50, AchievementTiers.Uncommon),
        new("turret-terror", "game-icons:laser-blast", StatKeys.BossKills, 50, AchievementTiers.Epic),
        new("trigger-happy", "game-icons:bullets", StatKeys.ShotsFired, 100),
        new("bullet-storm", "game-icons:machine-gun-magazine", StatKeys.ShotsFired, 2000, AchievementTiers.Uncommon),
        new("sharpshooter", "game-icons:bullseye", StatKeys.ShotsHit, 25),
        new("dead-eye", "game-icons:target-arrows", StatKeys.ShotsHit, 300, AchievementTiers.Uncommon),
        new("wrecking-ball", "game-icons:falling-bomb", StatKeys.DamageDealt, 500, AchievementTiers.Uncommon),
        new("demolition", "game-icons:carpet-bombing", StatKeys.DamageDealt, 5000, AchievementTiers.Rare),
        new("chop-chop", "game-icons:sword-brandish", StatKeys.SegmentsBroken, 10),
        new("butcher", "game-icons:cluster-bomb", StatKeys.SegmentsBroken, 100),
        new("speed-demon", "game-icons:sprint", StatKeys.BoostSeconds, 300),
        new("afterburner", "game-icons:rocket-flight", StatKeys.BoostSeconds, 3600, AchievementTiers.Rare),
        new("survivor", "game-icons:shield", StatKeys.LongestLife, 300),
        new("ghost-snake", "game-icons:ghost", StatKeys.LongestLife, 900, AchievementTiers.Rare),
        new("all-you-can-eat", "game-icons:health-increase", StatKeys.BestFoodsInLife, 100),
        new("bottomless", "game-icons:lungs", StatKeys.BestFoodsInLife, 400, AchievementTiers.Rare),
        new("first-prize", "game-icons:bolt-spell-cast", StatKeys.Prizes, 1),
        new("centurion", "game-icons:upgrade", StatKeys.Games, 500, AchievementTiers.Epic),
        new("die-hard", "game-icons:checked-shield", StatKeys.Deaths, 500, AchievementTiers.Epic),
        new("high-roller", "game-icons:money-stack", StatKeys.BestScore, 2500, AchievementTiers.Epic),
        new("massacre", "game-icons:chain-lightning", StatKeys.BestKillsInLife, 10, AchievementTiers.Epic),
        new("harvest", "game-icons:magnet", StatKeys.Foods, 25000, AchievementTiers.Epic),
        new("jackpot", "game-icons:healing", StatKeys.Prizes, 200, AchievementTiers.Rare),
        new("storm-chaser", "game-icons:lightning-arc", StatKeys.LightningHits, 100, AchievementTiers.Rare),
        new("crater", "game-icons:fire-bomb", StatKeys.MeteorHits, 100, AchievementTiers.Rare),
        new("arsenal", "game-icons:arrow-cluster", StatKeys.ShotsFired, 20000, AchievementTiers.Epic),
        new("sniper", "game-icons:fast-arrow", StatKeys.ShotsHit, 2000, AchievementTiers.Rare),
        new("shredder", "game-icons:arrow-dunk", StatKeys.SegmentsBroken, 1000, AchievementTiers.Uncommon),
        new("annihilator", "game-icons:rocket", StatKeys.DamageDealt, 50000, AchievementTiers.Epic),
        new("lightspeed", "game-icons:wingfoot", StatKeys.BoostSeconds, 36000, AchievementTiers.Epic),
        new("turret-nemesis", "game-icons:reload-gun-barrel", StatKeys.BossKills, 200, AchievementTiers.Legendary),
        new("black-hole", "game-icons:wind-slap", StatKeys.BestFoodsInLife, 1000, AchievementTiers.Epic),
        new("immortal", "game-icons:energy-shield", StatKeys.LongestLife, 1800, AchievementTiers.Epic),
        new("warlord", "game-icons:shield-bash", StatKeys.Kills, 2000, AchievementTiers.Legendary),
        new("no-lifer", "game-icons:time-trap", StatKeys.PlaySeconds, 360000, AchievementTiers.Legendary),
        new("unstoppable", "game-icons:power-lightning", StatKeys.BestKillsInLife, 20, AchievementTiers.Legendary),
        new("titan", "game-icons:vortex", StatKeys.BestScore, 15000, AchievementTiers.Legendary),
        new("myth", "game-icons:all-seeing-eye", StatKeys.BestScore, 10000, AchievementTiers.Legendary),
        new("bounty-hunter", "mdi-target-account", StatKeys.Bounties, 1, AchievementTiers.Uncommon),
        new("maze-runner", "game-icons:running-shoe", StatKeys.MazePrizes, 1, AchievementTiers.Uncommon),
        new("eye-of-the-storm", "game-icons:ice-bomb", StatKeys.ZonesSurvived, 1),
        new("cannibal", "mdi-food-drumstick", StatKeys.SnakesEaten, 1, AchievementTiers.Uncommon),
        new("headhunter", "game-icons:lightning-helix", StatKeys.Bounties, 25, AchievementTiers.Epic),
        new("labyrinth-lord", "game-icons:bolt-shield", StatKeys.MazePrizes, 20, AchievementTiers.Epic),
        new("last-one-standing", "game-icons:shield-reflect", StatKeys.ZonesSurvived, 25, AchievementTiers.Rare),
        new("devourer", "mdi-skull-crossbones", StatKeys.SnakesEaten, 25, AchievementTiers.Epic),
        // The hard ones: what one life did, and how fast.
        new("blitz", "game-icons:striking-arrows", StatKeys.BestKillsIn30s, 3, AchievementTiers.Rare),
        new("killing-spree", "game-icons:spinning-sword", StatKeys.BestKillsIn30s, 5, AchievementTiers.Epic),
        new("one-snake-army", "game-icons:grim-reaper", StatKeys.BestKillsIn30s, 10, AchievementTiers.Legendary),
        new("exterminator", "game-icons:death-skull", StatKeys.BestKillsInLife, 50, AchievementTiers.Legendary),
        new("siege-breaker", "game-icons:broken-wall", StatKeys.BestBossKillsInLife, 3, AchievementTiers.Epic),
        new("turret-crusher", "game-icons:tower-fall", StatKeys.BestBossKillsInLife, 10, AchievementTiers.Legendary),
        new("lucky-streak", "game-icons:clover", StatKeys.BestPrizesInLife, 5, AchievementTiers.Uncommon),
        new("manhunt", "game-icons:wanted-reward", StatKeys.BestBountiesInLife, 3, AchievementTiers.Legendary),
        new("feast", "game-icons:shark-jaws", StatKeys.BestSnakesEatenInLife, 5, AchievementTiers.Epic),
        new("meat-grinder", "game-icons:meat-cleaver", StatKeys.BestSegmentsBrokenInLife, 50, AchievementTiers.Rare),
        new("gunslinger", "game-icons:crossed-pistols", StatKeys.BestShotsHitInLife, 200, AchievementTiers.Epic),
        new("deathless", "game-icons:crenulated-shield", StatKeys.LongestLife, 3600, AchievementTiers.Legendary),
        // The combined ones: several things at once, all in the same single life (docs/ACHIEVEMENTS.md, Combined achievements).
        new("storm-warrior", "game-icons:thunder-blade", StatKeys.Kills, 5, AchievementTiers.Epic, Scope: AchievementScopes.OneLife,
            Also: [new(StatKeys.LongestLife, 600), new(StatKeys.LightningHits, 3)]),
        new("alpha-wolf", "game-icons:wolf-head", StatKeys.Kills, 6, AchievementTiers.Epic, Scope: AchievementScopes.OneLife,
            Also: [new(StatKeys.Foods, 200), new(StatKeys.SnakesEaten, 2)]),
        new("triple-threat", "game-icons:open-treasure-chest", StatKeys.BossKills, 1, AchievementTiers.Legendary, Scope: AchievementScopes.OneLife,
            Also: [new(StatKeys.Bounties, 1), new(StatKeys.MazePrizes, 1)]),
        new("reign-of-terror", "game-icons:crowned-skull", StatKeys.Kills, 10, AchievementTiers.Legendary, Scope: AchievementScopes.OneLife,
            Also: [new(StatKeys.LongestLife, 1200), new(StatKeys.BestScore, 2500)]),
        // The unique ones: a single holder each. All of them are titles, held by whoever has the record and lost to whoever beats it,
        // so none is out of reach once somebody has it. The first three were "first ever to get there" and kept their ids (Reworks).
        new("pioneer", "mdi-flag-checkered", StatKeys.BestFoodsInLife, 300, AchievementTiers.Unique, Title: true),
        new("first-reaper", "mdi-skull-outline", StatKeys.BestKillsIn30s, 4, AchievementTiers.Unique, Title: true),
        new("first-siege", "mdi-castle", StatKeys.BestBossKillsInLife, 3, AchievementTiers.Unique, Title: true),
        new("score-king", "mdi-chess-king", StatKeys.BestScore, 2000, AchievementTiers.Unique, Title: true),
        new("apex-killer", "mdi-sword-cross", StatKeys.BestKillsInLife, 10, AchievementTiers.Unique, Title: true),
        new("eternal", "mdi-infinity", StatKeys.LongestLife, 900, AchievementTiers.Unique, Title: true),
    ];

    /// <summary>
    /// Achievements of the game that the game changed after they were out: what each was and what it is now, under the same id. A
    /// catalog that still has one as it was is brought to what it is now, and whoever held it for what it used to be loses it.
    /// </summary>
    public static IReadOnlyList<AchievementRework> Reworks { get; } =
    [
        FirstEver("pioneer", StatKeys.BestScore, 10000),
        FirstEver("first-reaper", StatKeys.Kills, 1000),
        FirstEver("first-siege", StatKeys.BossKills, 100),
        // They asked for a length no snake has (the longest is SnakeRulesOptions.MaxLength, 192): now a score of about the same weight.
        OnceALength("world-eater", 300),
        OnceALength("titan", 500),
    ];

    /// <summary>The rework of an achievement that asked for a length longer than a snake gets into what the game has under its id now.</summary>
    private static AchievementRework OnceALength(string id, long length)
    {
        var now = Defaults.Single(definition => definition.Id == id);
        return new AchievementRework(now with { Stat = StatKeys.LongestSnake, Threshold = length }, now);
    }

    /// <summary>The rework of a unique achievement that was "first ever to reach the threshold" into what the game has under its id now.</summary>
    private static AchievementRework FirstEver(string id, string stat, long threshold)
    {
        var now = Defaults.Single(definition => definition.Id == id);
        return new AchievementRework(now with { Stat = stat, Threshold = threshold, Title = false }, now);
    }

    /// <summary>The tier the game gives an achievement of its own; null for one it does not have.</summary>
    public static string? TierOf(string id) => Defaults.FirstOrDefault(definition => definition.Id == id)?.Tier;
}
