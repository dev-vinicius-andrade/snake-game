using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>The history of the changes made through this server. Read only. What tools exist and whether the server is on is what any client sees already, so nothing else is offered.</summary>
[McpServerToolType]
public sealed class McpHistoryTools(McpChangeLog history, Gameplay.GameSettingsHistory settings, IHttpContextAccessor http)
{
    [McpServerTool(Name = "mcp_changes", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The history of the changes made through this MCP server, newest first, kept across restarts: when (UTC), which key (its label such as admin-1, never the key), "
                 + "the tool, the plain-words summary that was shown for confirmation, whether it was applied or refused (and why), and the gameplay revision before and after. "
                 + "Changes of the game settings are here from every channel: their keyLevel is the channel (mcp, or admin for the admin page) and their keyLabel "
                 + "the key's label, or owner / admin for the page. "
                 + "Paged. 'stored' is false when the manager keeps no history (no database, or its table is not there yet). " + McpDescriptions.Data)]
    public CallToolResult McpChanges(
        [Description("How many of the newest changes to skip. Default 0.")] int skip = 0,
        [Description("How many changes to give, 1 to 100. Default 25.")] int take = McpChangeLog.DefaultPage)
    {
        // The game settings only the owner sees are taken out of the entries, unless the key speaks for the owner.
        var isOwner = McpToolGate.IsOwner(McpCaller.Of(http.HttpContext?.RequestServices));
        return McpResults.Ok(history.Page(skip, take, withAdminPage: false, view: entry => settings.View(entry, isOwner)));
    }
}
