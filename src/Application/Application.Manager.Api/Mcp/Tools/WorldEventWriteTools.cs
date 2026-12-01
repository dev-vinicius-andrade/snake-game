using System.ComponentModel;
using System.Text.Json;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>Changes the world events of the gameplay config (docs/WORLD_EVENTS.md). Every tool here takes two calls; see <see cref="McpGameplayWrites"/>.</summary>
[McpServerToolType]
[McpWriteTools]
public sealed class WorldEventWriteTools(McpGameplayWrites writes, IHttpContextAccessor http)
{
    private static readonly IReadOnlySet<string> NotHere = new HashSet<string>(StringComparer.Ordinal) { "rewardIds" };

    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = "change_world_event", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes settings of one world event: lightning, meteors, fruit_shower, mine_field, sugar_rush or maze (the turret, zone, vault and bounty have tools of their own). "
                 + McpDescriptions.TwoCalls + " " + McpDescriptions.Changes + " Which rewards an event gives is changed with save_reward.")]
    public CallToolResult ChangeWorldEvent(
        [Description("The event: lightning, meteors, fruit_shower, mine_field, sugar_rush or maze.")] string kind,
        [Description(McpDescriptions.ChangesParameter)] Dictionary<string, JsonElement> changes,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var id = GameplayParts.Normalize(kind);
        if (!GameplayParts.PlainEventIds.Contains(id))
            return McpResults.Error($"change_world_event changes {string.Join(", ", GameplayParts.PlainEventIds)}; for the turret, zone, vault or bounty use change_turret, change_zone, change_vault or change_bounty. Nothing was changed.");
        return Change("change_world_event", id, changes, confirm);
    }

    [McpServerTool(Name = "switch_world_event", Destructive = false, Idempotent = true, ReadOnly = false, OpenWorld = false)]
    [Description("Switches one world event on or off in every room that does not choose otherwise, or all world events at once with kind 'all'. "
                 + "Events: lightning, meteors, turret, zone, fruit_shower, bounty, mine_field, sugar_rush, maze, vault. " + McpDescriptions.TwoCalls)]
    public CallToolResult SwitchWorldEvent(
        [Description("The event, or 'all' for the switch of every world event.")] string kind,
        [Description("true to switch it on, false to switch it off.")] bool on,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var id = GameplayParts.Normalize(kind);
        var arguments = new { kind = id, on };
        if (id == "all")
            return writes.Run(Caller, "switch_world_event", arguments, confirm, config => config.WorldEvents.Enabled == on
                ? GameplayPlan.Of(config, [])
                : GameplayPlan.Of(config with { WorldEvents = config.WorldEvents with { Enabled = on } },
                    [$"All world events: {(on ? "switched on (each event still follows its own switch)" : "switched off in every room")}, from {Json(!on)} to {Json(on)}."]));
        if (!GameplayParts.EventIds.Contains(id))
            return McpResults.Error($"'{Shorten(kind)}' is not a world event. They are: all, {string.Join(", ", GameplayParts.EventIds)}. Nothing was changed.");
        var change = new Dictionary<string, JsonElement> { ["enabled"] = JsonSerializer.SerializeToElement(on) };
        return writes.Run(Caller, "switch_world_event", arguments, confirm, config => Plan(config, id, change));
    }

    [McpServerTool(Name = "change_zone", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes settings of the shrinking safe zone (how often, warning, shrink and hold seconds, final radius, damage). " + McpDescriptions.TwoCalls + " " + McpDescriptions.Changes)]
    public CallToolResult ChangeZone([Description(McpDescriptions.ChangesParameter)] Dictionary<string, JsonElement> changes, [Description(McpDescriptions.Confirm)] string? confirm = null)
        => Change("change_zone", "zone", changes, confirm);

    [McpServerTool(Name = "change_vault", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes settings of the vault (how often, lifetime, hit points, size, pot mass, foods credit, perk it grants). Which rewards it gives is changed with save_reward. "
                 + McpDescriptions.TwoCalls + " " + McpDescriptions.Changes)]
    public CallToolResult ChangeVault([Description(McpDescriptions.ChangesParameter)] Dictionary<string, JsonElement> changes, [Description(McpDescriptions.Confirm)] string? confirm = null)
        => Change("change_vault", "vault", changes, confirm);

    [McpServerTool(Name = "change_turret", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes settings of the turret boss (how often, lifetime, hit points, volleys, shot speed, reward mass, perk it grants). Which rewards it gives is changed with save_reward. "
                 + McpDescriptions.TwoCalls + " " + McpDescriptions.Changes)]
    public CallToolResult ChangeTurret([Description(McpDescriptions.ChangesParameter)] Dictionary<string, JsonElement> changes, [Description(McpDescriptions.Confirm)] string? confirm = null)
        => Change("change_turret", "turret", changes, confirm);

    [McpServerTool(Name = "change_bounty", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes settings of the bounty (how often, how long a snake stays wanted, reward mass, foods credit, players needed). Which rewards it gives is changed with save_reward. "
                 + McpDescriptions.TwoCalls + " " + McpDescriptions.Changes)]
    public CallToolResult ChangeBounty([Description(McpDescriptions.ChangesParameter)] Dictionary<string, JsonElement> changes, [Description(McpDescriptions.Confirm)] string? confirm = null)
        => Change("change_bounty", "bounty", changes, confirm);

    private CallToolResult Change(string tool, string id, Dictionary<string, JsonElement> changes, string? confirm)
    {
        if (changes is null || changes.Count == 0) return McpResults.Error("No changes were given. Nothing was changed.");
        return writes.Run(Caller, tool, new { kind = id, changes = McpResults.Canonical(changes) }, confirm, config => Plan(config, id, changes));
    }

    private static GameplayPlan Plan(GameplayConfig config, string id, IReadOnlyDictionary<string, JsonElement> changes)
    {
        var current = GameplayParts.EventOf(config.WorldEvents, id)!;
        var label = $"The world event '{id}'";
        var patched = SettingsPatch.ApplyTo(current, changes, label, NotHere);
        if (patched.Error is not null) return GameplayPlan.Refused(patched.Error);
        var lines = patched.Changes.Select(change => $"World event '{id}': {change}.");
        return GameplayPlan.Of(config with { WorldEvents = GameplayParts.WithEvent(config.WorldEvents, id, patched.Value!) }, lines);
    }

    private static string Json(bool value) => value ? "true" : "false";

    private static string Shorten(string? text) => text is null ? "" : text.Length > 64 ? text[..64] + "..." : text;
}
