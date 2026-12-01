using Domain.Game.Rules;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// The parts of the gameplay config the MCP tools name: the world events by the ids the site and the room toggles use (<c>fruit_shower</c>,
/// <c>mine_field</c>...), and what can give a reward from the catalog. Getting and setting only: no rule lives here.
/// </summary>
public static class GameplayParts
{
    /// <summary>Every world event by its id, as the room toggles name them (<c>GET /gameplay/toggles</c>).</summary>
    public static IReadOnlyList<string> EventIds { get; } = ["lightning", "meteors", "turret", "zone", "fruit_shower", "bounty", "mine_field", "sugar_rush", "maze", "vault"];

    /// <summary>The events <c>change_world_event</c> changes; the turret, zone, vault and bounty have tools of their own.</summary>
    public static IReadOnlyList<string> PlainEventIds { get; } = ["lightning", "meteors", "fruit_shower", "mine_field", "sugar_rush", "maze"];

    /// <summary>The settings of the event, or null for an id that is not one.</summary>
    public static object? EventOf(WorldEventOptions events, string? id) => Normalize(id) switch
    {
        "lightning" => events.Lightning,
        "meteors" => events.Meteors,
        "turret" => events.Turret,
        "zone" => events.Zone,
        "fruit_shower" => events.FruitShower,
        "bounty" => events.Bounty,
        "mine_field" => events.Mines,
        "sugar_rush" => events.SugarRush,
        "maze" => events.Maze,
        "vault" => events.Vault,
        _ => null,
    };

    /// <summary>The events with the settings of one replaced.</summary>
    public static WorldEventOptions WithEvent(WorldEventOptions events, string id, object settings) => Normalize(id) switch
    {
        "lightning" => events with { Lightning = (LightningOptions)settings },
        "meteors" => events with { Meteors = (MeteorOptions)settings },
        "turret" => events with { Turret = (TurretOptions)settings },
        "zone" => events with { Zone = (ZoneOptions)settings },
        "fruit_shower" => events with { FruitShower = (FruitShowerOptions)settings },
        "bounty" => events with { Bounty = (BountyOptions)settings },
        "mine_field" => events with { Mines = (MineFieldOptions)settings },
        "sugar_rush" => events with { SugarRush = (SugarRushOptions)settings },
        "maze" => events with { Maze = (MazeOptions)settings },
        "vault" => events with { Vault = (VaultOptions)settings },
        _ => throw new ArgumentException($"'{id}' is not a world event."),
    };

    public static string Normalize(string? id) => (id ?? "").Trim().ToLowerInvariant();

    /// <summary>What can give a catalog reward: the turret, the bounty, the maze prize, the vault, and each kind of prize as <c>prize:id</c>.</summary>
    public static IReadOnlyList<string> GiversOf(GameplayConfig config)
        => ["turret", "bounty", "maze", "vault", .. config.Prize.Definitions().Select(prize => "prize:" + prize.Id)];

    /// <summary>The ids of the rewards the giver gives; null for a giver that is not one.</summary>
    public static IReadOnlyList<string>? RewardIdsOf(GameplayConfig config, string giver)
    {
        var events = config.WorldEvents;
        return Normalize(giver) switch
        {
            "turret" => events.Turret.RewardIds,
            "bounty" => events.Bounty.RewardIds,
            "maze" => events.Maze.RewardIds,
            "vault" => events.Vault.RewardIds,
            var other when other.StartsWith("prize:", StringComparison.Ordinal)
                => config.Prize.Definitions().FirstOrDefault(prize => SameId(prize.Id, giver.Trim()[6..]))?.RewardIds,
            _ => null,
        };
    }

    /// <summary>
    /// The config with the giver giving these rewards. The reward the giver had worked out is cleared, as the admin page never sends it back: the
    /// validation works it out again from the ids (else a giver left with none would keep giving the old one).
    /// </summary>
    public static GameplayConfig WithRewardIds(GameplayConfig config, string giver, List<string> ids)
    {
        var events = config.WorldEvents;
        var empty = new Library.Commons.Game.Domain.Entities.PerkReward();
        return Normalize(giver) switch
        {
            "turret" => config with { WorldEvents = events with { Turret = events.Turret with { RewardIds = ids, Reward = empty } } },
            "bounty" => config with { WorldEvents = events with { Bounty = events.Bounty with { RewardIds = ids, Reward = empty } } },
            "maze" => config with { WorldEvents = events with { Maze = events.Maze with { RewardIds = ids, PrizeReward = empty } } },
            "vault" => config with { WorldEvents = events with { Vault = events.Vault with { RewardIds = ids, Reward = empty } } },
            _ => config with
            {
                Prize = config.Prize with
                {
                    Prizes = config.Prize.Definitions()
                        .Select(prize => SameId("prize:" + prize.Id, giver.Trim()) ? prize with { RewardIds = ids, Reward = empty } : prize)
                        .ToList()
                }
            },
        };
    }

    /// <summary>A giver as people read it.</summary>
    public static string NameOfGiver(string giver) => Normalize(giver) switch
    {
        "turret" => "the turret",
        "bounty" => "the bounty",
        "maze" => "the maze prize",
        "vault" => "the vault",
        _ => $"the prize '{giver.Trim()[6..]}'",
    };

    public static bool SameId(string? left, string? right) => string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
}
