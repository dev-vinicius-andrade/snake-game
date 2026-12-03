using System.ComponentModel;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// The gameplay config in readable parts, and the skill tree. Read only. The settings of each part are listed by the names the write tools take. A perk's
/// script is never shown (only whether it has one). Nothing about bots is shown here: their numbers are the owner-only settings groups <c>bots</c> and
/// <c>botBrain</c>, which only the owner's key sees, through the game settings tools (<see cref="McpToolGate"/>). Every description here is seen by read
/// keys too, so none of them names bots.
/// </summary>
[McpServerToolType]
public sealed class GameplayReadTools(IGameplayConfigStore store, SkillService skills)
{
    /// <summary>How much a host may let skills count in a private room: the same choices <c>GET /gameplay/toggles</c> offers (a test keeps them equal).</summary>
    internal static readonly double[] SkillCaps = [0, 0.5, 1];

    private static readonly string[] Parts = ["overview", "perks", "perk", "perk_options", "rewards", "prizes", "world_events", "rooms"];

    [McpServerTool(Name = "gameplay_config", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("One part of the gameplay config in force: 'overview' (revision, main switches, counts), 'perks' (each perk in short), 'perk' (one perk in full, id needed), "
                 + "'perk_options' (options all perks share, shot spread among them), 'rewards' (the reward catalog and what gives each), 'prizes', 'world_events' (all "
                 + "events, or one with id: lightning, meteors, turret, zone, fruit_shower, bounty, mine_field, sugar_rush, maze, vault), 'rooms' (how long private rooms "
                 + "live). Settings are listed by the names the change tools take. " + McpDescriptions.Data)]
    public CallToolResult GameplayConfig(
        [Description("overview, perks, perk, perk_options, rewards, prizes, world_events or rooms.")] string part = "overview",
        [Description("For 'perk': the perk's id. For 'world_events': one event's id; left out, all of them.")] string? id = null)
    {
        var document = store.Current;
        var config = document.Config;
        switch (GameplayParts.Normalize(part))
        {
            case "overview":
                return McpResults.Ok(new
                {
                    revision = document.Revision,
                    perksEnabled = config.Perks.Enabled,
                    perks = config.Perks.Perks.Count,
                    prizesEnabled = config.Prize.Enabled,
                    prizes = config.Prize.Definitions().Count,
                    rewards = config.Rewards.Count,
                    worldEventsEnabled = config.WorldEvents.Enabled,
                    worldEvents = GameplayParts.EventIds.ToDictionary(eventId => eventId, eventId => SettingsPatch.Describe(GameplayParts.EventOf(config.WorldEvents, eventId)!).GetValueOrDefault("enabled") is true ? "on" : "off"),
                    privateRooms = SettingsPatch.Describe(config.Rooms),
                });
            case "perks":
                return McpResults.Ok(new
                {
                    enabled = config.Perks.Enabled,
                    perks = config.Perks.Perks.Select(perk => new
                    {
                        id = perk.Id, name = perk.Name, enabled = perk.Enabled, foodsRequired = perk.FoodsRequired, rewardOnly = perk.RewardOnly,
                        effects = perk.AllEffects(), tiers = perk.Tiers.Count, hasScript = perk.HasScript,
                    }),
                });
            case "perk":
                var perk = config.Perks.Perks.FirstOrDefault(candidate => GameplayParts.SameId(candidate.Id, id));
                if (perk is null) return McpResults.Error($"Give the id of a perk: {string.Join(", ", config.Perks.Perks.Select(candidate => candidate.Id))}.");
                return McpResults.Ok(new { settings = WithoutScript(SettingsPatch.Describe(perk)), effects = perk.AllEffects(), tiers = perk.Tiers, hasScript = perk.HasScript });
            case "perk_options":
                return McpResults.Ok(SettingsPatch.Describe(config.Perks));
            case "rewards":
                var givers = GameplayParts.GiversOf(config);
                return McpResults.Ok(new
                {
                    givers,
                    rewards = config.Rewards.Select(reward => new
                    {
                        id = reward.Id,
                        name = reward.Name,
                        settings = SettingsPatch.Describe(reward.Reward),
                        givenBy = givers.Where(giver => GameplayParts.RewardIdsOf(config, giver)!.Any(rewardId => GameplayParts.SameId(rewardId, reward.Id))).ToList(),
                    }),
                    powerUpEffects = Library.Commons.Game.Domain.Entities.PerkReward.PowerUpKinds.Select(kind => kind.Effect),
                });
            case "prizes":
                return McpResults.Ok(new { enabled = config.Prize.Enabled, prizes = config.Prize.Definitions().Select(SettingsPatch.Describe) });
            case "world_events":
                if (!string.IsNullOrWhiteSpace(id))
                {
                    var one = GameplayParts.EventOf(config.WorldEvents, id);
                    return one is null
                        ? McpResults.Error($"'{id}' is not a world event. They are: {string.Join(", ", GameplayParts.EventIds)}.")
                        : McpResults.Ok(new { id = GameplayParts.Normalize(id), settings = SettingsPatch.Describe(one) });
                }
                return McpResults.Ok(new
                {
                    enabled = config.WorldEvents.Enabled,
                    events = GameplayParts.EventIds.ToDictionary(eventId => eventId, eventId => SettingsPatch.Describe(GameplayParts.EventOf(config.WorldEvents, eventId)!)),
                });
            case "rooms":
                return McpResults.Ok(new
                {
                    privateRooms = SettingsPatch.Describe(config.Rooms),
                    mapSize = $"A room's map follows how many people it is for, from {config.RoomMap.MinShare:P0} of the full map up, in steps of {config.RoomMap.Unit} world units "
                              + "(docs/ROOMS.md; the game settings roomMap.*). The full map is a setting of the game servers, not of this config.",
                });
            default:
                return McpResults.Error($"part is one of {string.Join(", ", Parts)}.");
        }
    }

    [McpServerTool(Name = "skill_tree", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The skill tree of accounts (docs/PROGRESSION.md) as the site shows it: the points each level gives and every skill with its branch, effect, what each "
                 + "rank adds, its most ranks and what it needs first. Also how much skills count in rooms: in full by default and in every open room; the host of a "
                 + "private room may pick one of hostChoices (0 not at all, 0.5 half, 1 in full). The tree's numbers are the game settings group skillTree: "
                 + "they are read and changed with the owner's key through the game settings tools (game_settings, change_game_settings), not here.")]
    public CallToolResult SkillTree()
        => McpResults.Ok(new
        {
            pointsPerLevel = skills.Tree.PointsPerLevel,
            skills = skills.Tree.Skills.Select(skill => (SkillResponse)skill).ToList(),
            skillsCount = new
            {
                @default = 1.0,
                openRooms = 1.0,
                hostChoices = SkillCaps,
                note = "A private room's own choice is in the rooms tool, as skillsCount.",
            },
        });

    private static Dictionary<string, object?> WithoutScript(IReadOnlyDictionary<string, object?> settings)
        => settings.Where(setting => setting.Key != "script").ToDictionary(setting => setting.Key, setting => setting.Value);
}
