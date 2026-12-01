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
public sealed class BotAccountsController(BotAccountService bots, CosmeticsService? cosmetics = null, ILogger<BotAccountsController>? logger = null,
    SkillService? skills = null, ProgressionService? progression = null) : Controller
{
    [HttpPost]
    [ApiKeyAuth]
    public IActionResult Ensure([FromBody] AccountNamesRequest request)
    {
        var roster = bots.Ensure(request?.Names);
        var levels = LevelsOf(roster.Accounts.Values.ToArray());
        return Json(new
        {
            bots = roster.Accounts.Select(pair => (Name: pair.Key, AccountId: pair.Value, Worn: WornBy(pair.Value)))
                .Select(bot => new
                {
                    name = bot.Name, accountId = bot.AccountId, skin = bot.Worn.Skin, glow = bot.Worn.Glow, wears = bot.Worn.Wears,
                    skills = SkillsOf(bot.AccountId, levels),
                }),
            retired = roster.Retired,
        });
    }

    private IReadOnlyDictionary<Guid, int> LevelsOf(IReadOnlyCollection<Guid> accountIds)
    {
        if (progression is null || skills is null) return new Dictionary<Guid, int>();
        try
        {
            return progression.LevelsOf(accountIds);
        }
        catch (Exception exception)
        {
            logger?.LogError(exception, "Could not read the levels of the bot accounts");
            return new Dictionary<Guid, int>();
        }
    }

    /// <summary>
    /// The skills of the bot (docs/PROGRESSION.md, docs/BOTS.md): every point of its level, spent as a player might, so its skills are those
    /// of a person of its level. Nothing of it is stored.
    /// </summary>
    private string? SkillsOf(Guid accountId, IReadOnlyDictionary<Guid, int> levels)
        => skills is not null && levels.TryGetValue(accountId, out var level) ? skills.BotRanks(accountId, level) : null;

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
