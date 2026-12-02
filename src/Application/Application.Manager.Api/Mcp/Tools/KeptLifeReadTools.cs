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
                 + "paused: the player stepped away on purpose), how many were given back and how many expired in the last 24 hours. Also the settings: how long "
                 + "a life is kept (the manager's), and the grace a dropped snake stays in the world (a game server setting the manager does not know).")]
    public CallToolResult KeptLives()
    {
        var options = kept.Options;
        var settings = new
        {
            keptMinutesAfterADropOrRestart = (int)options.KeepFor(KeptLifeKinds.Dropped).TotalMinutes,
            keptHoursWhenPaused = (int)options.KeepFor(KeptLifeKinds.Paused).TotalHours,
            graceSeconds = "a setting of each game server (LifeKeeping__GraceSeconds, 10 unless set there); the manager does not know the value they run with",
            minutesBetweenSteppingAway = "a setting of each game server (LifeKeeping__PauseCooldownMinutes, 3 unless set there)",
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
