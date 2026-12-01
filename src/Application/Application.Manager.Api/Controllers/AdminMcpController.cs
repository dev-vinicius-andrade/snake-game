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
public class AdminMcpController(McpOverview overview, McpChangeLog history) : Controller
{
    /// <summary>The public path of the server on the site (the site passes <c>/api</c> on to the manager without it).</summary>
    public const string PublicPath = "/api" + McpServiceCollectionExtensions.Path;

    [HttpGet]
    public IActionResult Get([FromQuery] int skip = 0, [FromQuery] int take = McpChangeLog.DefaultPage)
        => Json(new
        {
            status = new { on = overview.On, keys = new { read = overview.ReadKeys, admin = overview.AdminKeys }, notes = overview.Notes },
            address = PublicPath,
            tools = McpToolCatalog.Tools,
            guarantees = McpDescriptions.Guarantees,
            history = history.Page(skip, take),
        });
}
