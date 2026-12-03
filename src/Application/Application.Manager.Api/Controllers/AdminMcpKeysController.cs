using Application.Manager.Api.Mcp;
using Application.Manager.Api.Rooms;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// The MCP keys of the admin page (docs/MCP.md): list, make, revoke. Same admin auth as the rest of <c>/admin/...</c>, so an MCP key never gets in. Any
/// administrator sees the list (labels, levels, prefixes, dates, which keys speak for the owner: nothing secret); only the owner (a request with the site admin
/// key, or an account with the owner role) makes and revokes keys, and an admin-level key the owner makes speaks for the owner. A new key is in the answer to
/// its create request only, and nowhere ever again.
/// </summary>
[Route("admin/mcp/keys")]
[ApiController]
[AdminAuth]
public class AdminMcpKeysController(McpKeyAdmin admin) : Controller
{
    public const string OwnerOnlyMessage = "Only the owner (with the site admin key) can make or revoke MCP keys.";

    [HttpGet]
    public IActionResult List()
    {
        var list = admin.List();
        return Json(new
        {
            canManage = IsOwner,
            available = list.Available,
            note = list.Note,
            limits = new { maxActive = McpKeyAdmin.MaxActive, maxLabel = McpKeyAdmin.MaxLabel, expiries = McpKeyAdmin.Expiries.Select(option => option.Name) },
            keys = list.Keys,
        });
    }

    public sealed record CreateBody(string? Label, string? Level, string? Expiry);

    /// <summary>Makes a key. 201 with the key, once; 400 invalid; 403 ownerOnly; 409 labelTaken, tooManyKeys, unavailable (no database or no table) or clash.</summary>
    [HttpPost]
    public IActionResult Create([FromBody] CreateBody? body)
    {
        if (!IsOwner) return OwnerOnly();
        if (body is null) return BadRequest(new { error = "invalidBody", message = "Send a label, a level (read or admin) and an expiry (never, 30d, 90d or 1y)." });
        // Only the owner gets here, so an admin-level key made here speaks for the owner (docs/research/CONFIG_ENGINE.md, decision 1).
        var result = admin.Create(body.Label, body.Level, body.Expiry, byOwner: IsOwner);
        if (result.Outcome != McpKeyOutcome.Done) return Answer(result);
        Response.Headers.CacheControl = "no-store";
        return StatusCode(StatusCodes.Status201Created, new { key = result.Key, entry = result.Listing });
    }

    /// <summary>Revokes a key made on the page: it stops working at once here, and within seconds on every other instance. 204; 403 ownerOnly; 404; 409.</summary>
    [HttpDelete("{id:guid}")]
    public IActionResult Revoke(Guid id)
    {
        if (!IsOwner) return OwnerOnly();
        var result = admin.Revoke(id);
        return result.Outcome == McpKeyOutcome.Done ? NoContent() : Answer(result);
    }

    /// <summary>The owner is the holder of the admin key: a request let in by a signed-in admin's role carries the account (as for custom events).</summary>
    private bool IsOwner => AdminAuth.IsOwner(HttpContext);

    private ObjectResult OwnerOnly() => StatusCode(StatusCodes.Status403Forbidden, new { error = "ownerOnly", message = OwnerOnlyMessage });

    private IActionResult Answer(McpKeyResult result) => result.Outcome switch
    {
        McpKeyOutcome.InvalidLabel => BadRequest(new { error = "invalidLabel", message = result.Reason }),
        McpKeyOutcome.InvalidLevel => BadRequest(new { error = "invalidLevel", message = result.Reason }),
        McpKeyOutcome.InvalidExpiry => BadRequest(new { error = "invalidExpiry", message = result.Reason }),
        McpKeyOutcome.LabelTaken => Conflict(new { error = "labelTaken", message = result.Reason }),
        McpKeyOutcome.TooManyKeys => Conflict(new { error = "tooManyKeys", message = result.Reason }),
        McpKeyOutcome.AlreadyRevoked => Conflict(new { error = "alreadyRevoked", message = result.Reason }),
        McpKeyOutcome.Clash => Conflict(new { error = "clash", message = result.Reason }),
        McpKeyOutcome.NotFound => NotFound(new { error = "notFound", message = result.Reason }),
        _ => Conflict(new { error = "unavailable", message = result.Reason }),
    };
}
