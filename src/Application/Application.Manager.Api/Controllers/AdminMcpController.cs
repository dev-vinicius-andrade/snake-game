using Application.Manager.Api.Mcp;
using Application.Manager.Api.Rooms;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// What the MCP server offers and has done, for the MCP tab of the admin page (docs/MCP.md). Read only. Same admin auth as the rest of <c>/admin/...</c>:
/// a signed-in administrator or the site's admin key, and both see the same: counts, the tool list, the guarantees and the history, never a key.
/// </summary>
[Route("admin/mcp")]
[ApiController]
[AdminAuth]
public class AdminMcpController(McpOverview overview, McpChangeLog history, McpKeys keys, Mcp.Generated.McpGeneratedTools? generated = null,
    Gameplay.GameSettingsHistory? settings = null) : Controller
{
    /// <summary>The public path of the server on the site (the site passes <c>/api</c> on to the manager without it).</summary>
    public const string PublicPath = "/api" + McpServiceCollectionExtensions.Path;

    [HttpGet]
    public IActionResult Get([FromQuery] int skip = 0, [FromQuery] int take = McpChangeLog.DefaultPage)
    {
        var read = keys.CountOf(McpLevel.Read);
        var admin = keys.CountOf(McpLevel.Admin);
        return Json(new
        {
            // keys: every key that works now; fromSettings and stored: the same split by where the key comes from (numbers only).
            status = new
            {
                on = keys.IsOn,
                keys = new { read = read.FromSettings + read.Stored, admin = admin.FromSettings + admin.Stored },
                fromSettings = new { read = overview.ReadKeys, admin = overview.AdminKeys },
                stored = new { read = read.Stored, admin = admin.Stored },
                notes = overview.Notes,
            },
            address = PublicPath,
            tools = McpToolCatalog.With(generated),
            guarantees = McpDescriptions.Guarantees,
            // The game settings only the owner sees are taken out of the entries for anyone else.
            history = settings is null || AdminAuth.IsOwner(HttpContext)
                ? history.Page(skip, take)
                : history.Page(skip, take, view: entry => settings.View(entry, isOwner: false)),
        });
    }
}
