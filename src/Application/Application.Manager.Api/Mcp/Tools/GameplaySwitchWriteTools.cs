using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// The global switch of the prizes and how long private rooms live (docs/ROOMS.md), the two parts of the gameplay config the admin page changes that had no
/// write of their own here (docs/research/CONFIG_ENGINE.md, 2.5). Two calls each; see <see cref="McpGameplayWrites"/>.
/// </summary>
[McpServerToolType]
[McpWriteTools]
public sealed class GameplaySwitchWriteTools(McpGameplayWrites writes, IHttpContextAccessor http)
{
    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = "switch_prizes", Destructive = false, Idempotent = true, ReadOnly = false, OpenWorld = false)]
    [Description("Switches all prizes on or off in every room (each kind of prize still follows its own switch, changed with change_prize). " + McpDescriptions.TwoCalls)]
    public CallToolResult SwitchPrizes(
        [Description("true to switch the prizes on, false to switch them off.")] bool on,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
        => writes.Run(Caller, "switch_prizes", new { on }, confirm, config => config.Prize.Enabled == on
            ? GameplayPlan.Of(config, [])
            : GameplayPlan.Of(config with { Prize = config.Prize with { Enabled = on } },
                [$"All prizes: {(on ? "switched on (each kind still follows its own switch)" : "switched off in every room")}, from {Json(!on)} to {Json(on)}."]));

    [McpServerTool(Name = "change_private_rooms", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes how long private rooms live: emptyPrivateRoomMinutes (minutes a private room may stay empty before it is closed, 1 to a week) and "
                 + "maxPrivateRoomMinutes (minutes after which it is closed whoever is in it, 0 for no limit). gameplay_config part 'rooms' shows them. "
                 + McpDescriptions.TwoCalls + " " + McpDescriptions.Changes)]
    public CallToolResult ChangePrivateRooms(
        [Description(McpDescriptions.ChangesParameter)] Dictionary<string, JsonElement> changes,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        if (changes is null || changes.Count == 0) return McpResults.Error("No changes were given. Nothing was changed.");
        return writes.Run(Caller, "change_private_rooms", new { changes = McpResults.Canonical(changes) }, confirm, config =>
        {
            var patched = SettingsPatch.Apply(config.Rooms, changes, "Private rooms");
            if (patched.Error is not null) return GameplayPlan.Refused(patched.Error);
            return GameplayPlan.Of(config with { Rooms = patched.Value! }, patched.Changes.Select(change => $"Private rooms: {change}."));
        });
    }

    private static string Json(bool value) => value ? "true" : "false";
}
