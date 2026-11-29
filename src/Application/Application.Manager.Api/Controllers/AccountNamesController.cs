using Application.Manager.Api.Accounts;
using Library.Commons.Api.Attributes.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public sealed class AccountNamesRequest
{
    public IReadOnlyList<string>? Names { get; set; }
}

/// <summary>
/// Lets a game server ask which names the accounts of people have (the accounts of bot snakes do not count), so its bot snakes never play
/// under the name of a real player. It answers only
/// about the names it is asked, to the game servers (API key): it is not a way to list accounts.
/// </summary>
[Route("accounts/names")]
[ApiController]
public class AccountNamesController(IAccountStore store) : Controller
{
    /// <summary>The most names looked at in one request; the rest are ignored.</summary>
    public const int MaxNames = 500;

    [HttpPost("in-use")]
    [ApiKeyAuth]
    public IActionResult InUse([FromBody] AccountNamesRequest request)
    {
        var names = (request?.Names ?? []).Where(name => !string.IsNullOrWhiteSpace(name)).Take(MaxNames).ToArray();
        return Json(new { inUse = store.NamesInUse(names, includeBots: false) });
    }
}
