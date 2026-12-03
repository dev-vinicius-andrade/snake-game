using System.ComponentModel;
using Application.Manager.Api.Accounts;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>Lives in keeping (docs/GAME_DESIGN.md, 5c and 5d; docs/MCP.md), as counts and settings only: whose they are is never told.</summary>
[McpServerToolType]
public sealed class KeptLifeReadTools(KeptLifeService kept)
{
    [McpServerTool(Name = "kept_lives", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Lives in keeping: snakes that left the world alive and can be picked up again by their owner. Counts only, no names: how many are kept now, "
                 + "by why (dropped: the player's link to the game was lost and it did not come back within the grace; restart: the game server was going away; "
                 + "paused: the player stepped away on purpose), how many were given back and how many expired in the last 24 hours. Also the settings in force "
                 + "(the game settings category 'Kept lives', changed with the game settings tools): how long a life is kept, the grace a dropped snake stays in "
                 + "the world and the time between steps away.")]
    public CallToolResult KeptLives()
    {
        var options = kept.Options;
        var settings = new
        {
            keptMinutesAfterADropOrRestart = (int)options.KeepFor(paused: false).TotalMinutes,
            keptHoursWhenPaused = (int)options.KeepFor(paused: true).TotalHours,
            graceSeconds = (int)options.Grace().TotalSeconds,
            minutesBetweenSteppingAway = (int)options.PauseCooldown().TotalMinutes,
        };
        if (kept.Counts() is not { } counts)
            return McpResults.Ok(new { stored = false, note = "Lives are not kept right now (the database has no table for them yet, see the migration KeptLives): every player starts fresh.", settings });
        return McpResults.Ok(new
        {
            stored = true,
            inKeepingNow = new SortedDictionary<string, int>(counts.InKeeping.ToDictionary(pair => pair.Key, pair => pair.Value), StringComparer.Ordinal),
            lastDay = new { givenBack = counts.GivenBack, expired = counts.Expired },
            settings,
        });
    }
}
