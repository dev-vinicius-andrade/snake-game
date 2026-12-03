using System.ComponentModel;
using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// Survival mode (docs/SURVIVAL_MODE.md): its numbers as they are in force, read only. They are the game settings group <c>survival</c> (docs/GAME_SETTINGS.md),
/// changed through the game settings tools. Whether a room is a survival room is in the rooms tool.
/// </summary>
[McpServerToolType]
public sealed class SurvivalReadTools(IGameplayConfigStore store)
{
    private static readonly int[] Minutes = [0, 1, 2, 5, 10];

    [McpServerTool(Name = "survival_settings", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The numbers of survival mode (waves of enemies coming at one player or a party of up to settings.maxPlayers, 4 by default, in a private room, docs/SURVIVAL_MODE.md): the swarm's size and speed curve, where enemies "
                 + "are born, the Mite's speed, bite and drop, and the mass a snake starts with, AS THEY ARE IN FORCE in the gameplay config (the game settings group survival, "
                 + "category Survival). Change them with the game settings tools (keys survival.*). Which rooms are survival rooms is in the rooms tool (mode).")]
    public CallToolResult SurvivalSettings()
    {
        var options = store.Current.Config.Survival ?? new SurvivalOptions();
        var swarm = new SwarmRules(options);
        object Curve(int people) => Minutes.Select(minute => new { minute, alive = swarm.AliveTarget(minute, people), spawnsPerSecond = Math.Round(swarm.SpawnsPerSecond(minute), 2) }).ToList();
        return McpResults.Ok(new
        {
            valuesAre = "inForce",
            note = "These are the numbers of the gameplay config in force, which the game servers apply within seconds: the game settings group survival (keys survival.*), "
                   + "changed with the game settings tools. Starting values to be tuned by playtest.",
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
                "It takes 1 to settings.maxPlayers people (a room made without a number takes that many), has no bot snakes, no world events, and a snake is born there with settings.startMass.",
                "Step 1 only: the swarm is Mites; a survival life pays no coins or experience and is on no board yet.",
            },
        });
    }
}
