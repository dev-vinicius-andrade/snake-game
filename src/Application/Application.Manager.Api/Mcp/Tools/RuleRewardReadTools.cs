using System.ComponentModel;
using Application.Manager.Api.Accounts;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// The coins and experience rule mechanics paid (docs/RULE_MECHANICS.md; docs/MCP.md), as caps and counts only: which accounts were paid is never told, so
/// nothing here sets a bot apart from a person.
/// </summary>
[McpServerToolType]
public sealed class RuleRewardReadTools(CosmeticsService cosmetics, ProgressionService progression, TimeProvider time)
{
    [McpServerTool(Name = "rule_rewards", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The coins and experience the GiveCoins and GiveXp effects of rule mechanics paid. The caps the manager holds whatever a game server sends "
                 + "(per firing and per life as the game server counts them, per account and UTC day as the manager pays them; fixed in code, not settings), and "
                 + "for today (UTC): how many accounts were paid, how much in all, and how many reached the cap of the day. Counts only, no account is named. "
                 + "A death screen shows the part as 'rules' in coins and experience. rule_mechanic_options lists every limit of rules.")]
    public CallToolResult RuleRewards()
    {
        var coins = cosmetics.RuleCoinsPaidToday();
        var xp = progression.RuleXpPaidToday();
        return McpResults.Ok(new
        {
            day = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            caps = new
            {
                coinsPerFiring = (long)RuleMechanicLimits.MaxCoinsPerFiring,
                coinsPerLife = RuleMechanicLimits.MaxCoinsPerLife,
                coinsPerAccountDay = RuleMechanicLimits.MaxCoinsPerAccountDay,
                xpPerFiring = (long)RuleMechanicLimits.MaxXpPerFiring,
                xpPerLife = RuleMechanicLimits.MaxXpPerLife,
                xpPerAccountDay = RuleMechanicLimits.MaxXpPerAccountDay,
            },
            today = new
            {
                coins = new { accounts = coins.Accounts, paid = coins.Paid, atCap = coins.AtCap },
                xp = new { accounts = xp.Accounts, paid = xp.Paid, atCap = xp.AtCap },
            },
        });
    }
}
