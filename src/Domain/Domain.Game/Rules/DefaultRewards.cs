using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

/// <summary>
/// The rewards a game starts with, so a player meets power-ups in an ordinary room without an administrator making any (docs/PERKS.md,
/// Power-ups). None of them makes a shot take more: a power-up that shoots faster or boosts only costs the snake more mass, and the damage rules
/// (docs/GAME_DESIGN.md, sections 3 and 4) hold as they are. The administrator can change or delete every one of them.
/// </summary>
public static class DefaultRewards
{
    public const string TurretId = "turret-shield";
    public const string VaultId = "vault-rapid-fire";
    public const string BountyId = "bounty-sprint";
    public const string PrizeId = "prize-magnet";

    /// <summary>The starting catalog: a shield for the one that brings the turret down, quick reloads for the one that opens the vault, a sprint for the bounty hunter, a magnet for a prize.</summary>
    public static IReadOnlyList<RewardDefinition> Catalog { get; } =
    [
        Make(TurretId, "Turret shield", "Invulnerable", 0, 5),
        Make(VaultId, "Vault rapid fire", "FasterReload", 0.4, 15),
        Make(BountyId, "Bounty sprint", "BoostSpeed", 0.4, 12),
        Make(PrizeId, "Prize magnet", "Magnet", 90, 10),
    ];

    private static RewardDefinition Make(string id, string name, string effect, double amount, int seconds)
        => new() { Id = id, Name = name, Reward = new PerkReward { PowerUpEffect = effect, PowerUpAmount = amount, PowerUpSeconds = seconds } };

    /// <summary>
    /// True when nothing of the rewards has been made yet: the catalog is empty and no prize, turret, bounty, vault or maze picks one. Then, and
    /// only then, the defaults may be put in; anything an administrator made is never touched.
    /// </summary>
    public static bool IsUntouched(GameplayConfig config)
    {
        var events = config.WorldEvents;
        return config.Rewards.Count == 0
               && config.Prize.Definitions().All(prize => prize.RewardIds.Count == 0 && prize.Reward.IsEmpty)
               && events.Turret.RewardIds.Count == 0 && events.Turret.Reward.IsEmpty
               && events.Bounty.RewardIds.Count == 0 && events.Bounty.Reward.IsEmpty
               && events.Vault.RewardIds.Count == 0 && events.Vault.Reward.IsEmpty
               && events.Maze.RewardIds.Count == 0 && events.Maze.PrizeReward.IsEmpty;
    }

    /// <summary>The config with the default rewards in the catalog and picked by the turret, the vault, the bounty and every prize kind.</summary>
    public static GameplayConfig Apply(GameplayConfig config)
    {
        var events = config.WorldEvents;
        return (config with
        {
            Rewards = [.. Catalog],
            Prize = config.Prize with { Prizes = config.Prize.Definitions().Select(prize => prize with { RewardIds = [PrizeId] }).ToList() },
            WorldEvents = events with
            {
                Turret = events.Turret with { RewardIds = [TurretId] },
                Vault = events.Vault with { RewardIds = [VaultId] },
                Bounty = events.Bounty with { RewardIds = [BountyId] },
            }
        }).WithRewardsResolved();
    }

    /// <summary>The config as it was before any reward existed: an empty catalog, and nothing that picks or carries a reward.</summary>
    public static GameplayConfig Without(GameplayConfig config)
    {
        var events = config.WorldEvents;
        return config with
        {
            Rewards = [],
            Prize = config.Prize with { Prizes = config.Prize.Definitions().Select(prize => prize with { RewardIds = [], PickedRewards = [], Reward = new PerkReward() }).ToList() },
            WorldEvents = events with
            {
                Turret = events.Turret with { RewardIds = [], PickedRewards = [], Reward = new PerkReward() },
                Vault = events.Vault with { RewardIds = [], PickedRewards = [], Reward = new PerkReward() },
                Bounty = events.Bounty with { RewardIds = [], PickedRewards = [], Reward = new PerkReward() },
                Maze = events.Maze with { RewardIds = [], PickedRewards = [], PrizeReward = new PerkReward() },
            }
        };
    }

    /// <summary>The config with the defaults put in when it is <see cref="IsUntouched"/>; else the very same config.</summary>
    public static GameplayConfig ApplyIfUntouched(GameplayConfig config) => IsUntouched(config) ? Apply(config) : config;
}
