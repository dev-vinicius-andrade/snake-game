using System.ComponentModel;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// Survival mode (docs/SURVIVAL_MODE.md), step 1: nothing of it is administered yet, so this only reads. Whether a room is a survival room is in the rooms tool.
/// </summary>
[McpServerToolType]
public sealed class SurvivalReadTools
{
    private static readonly int[] Minutes = [0, 1, 2, 5, 10];

    [McpServerTool(Name = "survival_settings", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The numbers of survival mode (waves of enemies coming at one to four players in a private room, docs/SURVIVAL_MODE.md): the swarm's size and speed curve, where enemies "
                 + "are born, the Mite's speed, bite and drop, and the mass a snake starts with. THESE ARE THE DEFAULTS built into the game (SurvivalOptions), not values read from "
                 + "a running server: they are not a setting anywhere (no configuration reaches them, a game server uses these exact numbers, changing one is a code change), so the manager "
                 + "has no live value to read and there is nothing to change here yet. A game server of another build than this manager may differ. Which rooms are survival rooms "
                 + "is in the rooms tool (mode).")]
    public CallToolResult SurvivalSettings()
    {
        var options = new SurvivalOptions();
        var swarm = new SwarmRules(options);
        object Curve(int people) => Minutes.Select(minute => new { minute, alive = swarm.AliveTarget(minute, people), spawnsPerSecond = Math.Round(swarm.SpawnsPerSecond(minute), 2) }).ToList();
        return McpResults.Ok(new
        {
            valuesAre = "defaults",
            note = "These are the defaults compiled into the game, not a setting of the manager or of the game servers: nothing in the configuration changes them, so a game server "
                   + "uses these same numbers (as of this manager's build). Starting values to be tuned by playtest.",
            settings = options,
            enemiesAlive = new
            {
                meaning = "How many enemies the swarm aims at being alive, by minutes since the run began, for one person and for a party of four (capped at settings.cap); spawnsPerSecond is the most born a second.",
                onePerson = Curve(1),
                fourPeople = Curve(4),
            },
            rooms = new[]
            {
                "A survival room is a private room whose mode is survival (see mode in the rooms tool); the mode is fixed when the room is made.",
                "It takes 1 to 4 people, has no bot snakes, no world events, and a snake is born there with settings.startMass.",
                "Step 1 only: the swarm is Mites; a survival life pays no coins or experience and is on no board yet.",
            },
        });
    }
}
