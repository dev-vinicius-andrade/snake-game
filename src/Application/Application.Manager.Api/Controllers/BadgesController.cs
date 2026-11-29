using Application.Manager.Api.Accounts;
using Library.Commons.Api.Attributes.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public sealed class BadgesRequest
{
    public List<Guid>? AccountIds { get; set; }
}

/// <summary>Gives a game server the badges of the accounts playing on it (docs/ACHIEVEMENTS.md), to show them in the room. API key.</summary>
[Route("accounts/badges")]
[ApiController]
public sealed class BadgesController(BadgeService badges) : Controller
{
    [HttpPost]
    [ApiKeyAuth]
    public IActionResult Of([FromBody] BadgesRequest request)
        => Json(new { badges = badges.Of(request?.AccountIds).Select(pair => new { accountId = pair.Key, id = pair.Value.Id, icon = pair.Value.Icon }) });
}
