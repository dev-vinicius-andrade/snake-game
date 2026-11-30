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

    public static bool IsCounter(string key) => Counters.Contains(key);

    public static bool IsMaximum(string key) => Maxima.Contains(key);
}

/// <summary>An achievement: unlocked once a stat reaches a threshold. Texts are in the client, by id (en and pt).</summary>
/// <param name="Icon">A game-icons.net name such as game-icons:snake (see docs/PERKS.md, Icons).</param>
public sealed record AchievementDefinition(string Id, string Icon, string Stat, long Threshold);

public static class Achievements
{
    public static IReadOnlyList<AchievementDefinition> Defaults { get; } =
    [
        new("first-steps", "game-icons:snake", StatKeys.Games, 1),
        new("regular", "game-icons:hourglass", StatKeys.Games, 25),
        new("marathon", "game-icons:sands-of-time", StatKeys.PlaySeconds, 3600),
        new("first-blood", "game-icons:pointy-sword", StatKeys.Kills, 1),
        new("hunter", "game-icons:crosshair", StatKeys.Kills, 25),
        new("slayer", "game-icons:burning-skull", StatKeys.Kills, 100),
        new("rampage", "game-icons:fire-ray", StatKeys.BestKillsInLife, 5),
        new("glutton", "game-icons:sparkles", StatKeys.Foods, 500),
        new("big-snake", "game-icons:dragon-head", StatKeys.LongestSnake, 60),
        new("giant", "game-icons:anvil", StatKeys.LongestSnake, 150),
        new("high-score", "game-icons:trophy", StatKeys.BestScore, 200),
        new("champion", "game-icons:crown", StatKeys.BestScore, 1000),
        new("treasure-hunter", "game-icons:star-formation", StatKeys.Prizes, 10),
        new("boss-slayer", "game-icons:turret", StatKeys.BossKills, 1),
        new("boss-hunter", "game-icons:cannon", StatKeys.BossKills, 10),
        new("lightning-rod", "game-icons:lightning-storm", StatKeys.LightningHits, 10),
        new("meteor-magnet", "game-icons:meteor-impact", StatKeys.MeteorHits, 10),
        new("veteran", "game-icons:stopwatch", StatKeys.PlaySeconds, 36000),
        new("hooked", "game-icons:cycle", StatKeys.Games, 100),
        new("apex", "game-icons:rune-sword", StatKeys.Kills, 500),
        new("fruit-fanatic", "game-icons:triple-corn", StatKeys.Foods, 5000),
        new("never-give-up", "game-icons:broken-skull", StatKeys.Deaths, 50),
        new("legend", "game-icons:diamond-hard", StatKeys.BestScore, 5000),
        new("world-eater", "game-icons:whirlwind", StatKeys.LongestSnake, 300),
        new("prize-hoarder", "game-icons:heart-plus", StatKeys.Prizes, 50),
        new("turret-terror", "game-icons:laser-blast", StatKeys.BossKills, 50),
        new("trigger-happy", "game-icons:bullets", StatKeys.ShotsFired, 100),
        new("bullet-storm", "game-icons:machine-gun-magazine", StatKeys.ShotsFired, 2000),
        new("sharpshooter", "game-icons:bullseye", StatKeys.ShotsHit, 25),
        new("dead-eye", "game-icons:target-arrows", StatKeys.ShotsHit, 300),
        new("wrecking-ball", "game-icons:falling-bomb", StatKeys.DamageDealt, 500),
        new("demolition", "game-icons:carpet-bombing", StatKeys.DamageDealt, 5000),
        new("chop-chop", "game-icons:sword-brandish", StatKeys.SegmentsBroken, 10),
        new("butcher", "game-icons:cluster-bomb", StatKeys.SegmentsBroken, 100),
        new("speed-demon", "game-icons:sprint", StatKeys.BoostSeconds, 300),
        new("afterburner", "game-icons:rocket-flight", StatKeys.BoostSeconds, 3600),
        new("survivor", "game-icons:shield", StatKeys.LongestLife, 300),
        new("ghost-snake", "game-icons:ghost", StatKeys.LongestLife, 900),
        new("all-you-can-eat", "game-icons:health-increase", StatKeys.BestFoodsInLife, 100),
        new("bottomless", "game-icons:lungs", StatKeys.BestFoodsInLife, 400),
        new("first-prize", "game-icons:bolt-spell-cast", StatKeys.Prizes, 1),
        new("centurion", "game-icons:upgrade", StatKeys.Games, 500),
        new("die-hard", "game-icons:checked-shield", StatKeys.Deaths, 500),
        new("high-roller", "game-icons:money-stack", StatKeys.BestScore, 2500),
        new("massacre", "game-icons:chain-lightning", StatKeys.BestKillsInLife, 10),
        new("harvest", "game-icons:magnet", StatKeys.Foods, 25000),
        new("jackpot", "game-icons:healing", StatKeys.Prizes, 200),
        new("storm-chaser", "game-icons:lightning-arc", StatKeys.LightningHits, 100),
        new("crater", "game-icons:fire-bomb", StatKeys.MeteorHits, 100),
        new("arsenal", "game-icons:arrow-cluster", StatKeys.ShotsFired, 20000),
        new("sniper", "game-icons:fast-arrow", StatKeys.ShotsHit, 2000),
        new("shredder", "game-icons:arrow-dunk", StatKeys.SegmentsBroken, 1000),
        new("annihilator", "game-icons:rocket", StatKeys.DamageDealt, 50000),
        new("lightspeed", "game-icons:wingfoot", StatKeys.BoostSeconds, 36000),
        new("turret-nemesis", "game-icons:reload-gun-barrel", StatKeys.BossKills, 200),
        new("black-hole", "game-icons:wind-slap", StatKeys.BestFoodsInLife, 1000),
        new("immortal", "game-icons:energy-shield", StatKeys.LongestLife, 1800),
        new("warlord", "game-icons:shield-bash", StatKeys.Kills, 2000),
        new("no-lifer", "game-icons:time-trap", StatKeys.PlaySeconds, 360000),
        new("unstoppable", "game-icons:power-lightning", StatKeys.BestKillsInLife, 20),
        new("titan", "game-icons:vortex", StatKeys.LongestSnake, 500),
        new("myth", "game-icons:all-seeing-eye", StatKeys.BestScore, 10000),
        new("bounty-hunter", "mdi-target-account", StatKeys.Bounties, 1),
        new("maze-runner", "game-icons:running-shoe", StatKeys.MazePrizes, 1),
        new("eye-of-the-storm", "game-icons:ice-bomb", StatKeys.ZonesSurvived, 1),
        new("cannibal", "mdi-food-drumstick", StatKeys.SnakesEaten, 1),
        new("headhunter", "game-icons:lightning-helix", StatKeys.Bounties, 25),
        new("labyrinth-lord", "game-icons:bolt-shield", StatKeys.MazePrizes, 20),
        new("last-one-standing", "game-icons:shield-reflect", StatKeys.ZonesSurvived, 25),
        new("devourer", "mdi-skull-crossbones", StatKeys.SnakesEaten, 25),
        // The hard ones: what one life did, and how fast.
        new("blitz", "game-icons:striking-arrows", StatKeys.BestKillsIn30s, 3),
        new("killing-spree", "game-icons:spinning-sword", StatKeys.BestKillsIn30s, 5),
        new("one-snake-army", "game-icons:grim-reaper", StatKeys.BestKillsIn30s, 10),
        new("exterminator", "game-icons:death-skull", StatKeys.BestKillsInLife, 50),
        new("siege-breaker", "game-icons:broken-wall", StatKeys.BestBossKillsInLife, 3),
        new("turret-crusher", "game-icons:tower-fall", StatKeys.BestBossKillsInLife, 10),
        new("lucky-streak", "game-icons:clover", StatKeys.BestPrizesInLife, 5),
        new("manhunt", "game-icons:wanted-reward", StatKeys.BestBountiesInLife, 3),
        new("feast", "game-icons:shark-jaws", StatKeys.BestSnakesEatenInLife, 5),
        new("meat-grinder", "game-icons:meat-cleaver", StatKeys.BestSegmentsBrokenInLife, 50),
        new("gunslinger", "game-icons:crossed-pistols", StatKeys.BestShotsHitInLife, 200),
        new("deathless", "game-icons:crenulated-shield", StatKeys.LongestLife, 3600),
    ];
}
