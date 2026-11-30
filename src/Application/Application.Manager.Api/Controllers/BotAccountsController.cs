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
public sealed class BotAccountsController(BotAccountService bots, CosmeticsService? cosmetics = null, ILogger<BotAccountsController>? logger = null) : Controller
{
    [HttpPost]
    [ApiKeyAuth]
    public IActionResult Ensure([FromBody] AccountNamesRequest request)
    {
        var roster = bots.Ensure(request?.Names);
        return Json(new
        {
            bots = roster.Accounts.Select(pair => (Name: pair.Key, AccountId: pair.Value, Worn: WornBy(pair.Value)))
                .Select(bot => new { name = bot.Name, accountId = bot.AccountId, skin = bot.Worn.Skin, glow = bot.Worn.Glow, wears = bot.Worn.Wears }),
            retired = roster.Retired,
        });
    }

    /// <summary>What the bot bought with its coins and wears (docs/COSMETICS.md), as a player would.</summary>
    private Worn WornBy(Guid accountId)
    {
        if (cosmetics is null) return Worn.Nothing;
        try
        {
            return cosmetics.WornBy(accountId);
        }
        catch (Exception exception)
        {
            logger?.LogError(exception, "Could not read what account {AccountId} wears", accountId);
            return Worn.Nothing;
        }
    }
}
