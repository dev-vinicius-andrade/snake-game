using System.ComponentModel;
using Application.Manager.Api.Accounts;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// How the players choose to steer, as counts and nothing else (docs/MCP.md). A player's preferences are personal: there is no tool to read or change one
/// player's, and none that lists who has any.
/// </summary>
[McpServerToolType]
public sealed class ControlPreferenceReadTools(ControlPreferenceService preferences)
{
    [McpServerTool(Name = "control_preferences_summary", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("How many accounts chose each way to steer in their saved control preferences: keyboard (with a controller or touch), mouse (mouse aim), head (head and face "
                 + "control) and eyes. Counts only, no names. A way chosen by fewer than 5 accounts is told as \"fewer than 5\" so nobody is singled out, and there is no "
                 + "total. Accounts that never saved a choice are not counted. Players' own choices are private: this is the only view of them.")]
    public CallToolResult ControlPreferencesSummary()
    {
        if (preferences.Summary() is not { } summary) return McpResults.Error("The control preferences are not kept right now, so there is nothing to count.");
        var steering = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var way in ControlPreferenceRules.Steerings)
            steering[way] = summary.Counts[way] is { } count ? count : $"fewer than {ControlPreferenceService.SmallGroup}";
        return McpResults.Ok(new
        {
            steering,
            note = $"Counts of accounts by the way they steer. A group of 1 to {ControlPreferenceService.SmallGroup - 1} is not told. Keyboard, controller and touch always work next to any way.",
        });
    }
}
