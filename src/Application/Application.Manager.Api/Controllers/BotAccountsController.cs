using Application.Manager.Api.Accounts;
using Library.Commons.Api.Attributes.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// Gives a game server the accounts its bot snakes play on (docs/BOTS.md), making the ones missing, and the names of the bots that stopped
/// playing, which no bot uses again. Game servers only (API key).
/// </summary>
[Route("accounts/bots")]
[ApiController]
public sealed class BotAccountsController(BotAccountService bots) : Controller
{
    [HttpPost]
    [ApiKeyAuth]
    public IActionResult Ensure([FromBody] AccountNamesRequest request)
    {
        var roster = bots.Ensure(request?.Names);
        return Json(new { bots = roster.Accounts.Select(pair => new { name = pair.Key, accountId = pair.Value }), retired = roster.Retired });
    }
}
