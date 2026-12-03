namespace Application.Manager.Api.Accounts;

/// <summary>What one payout of the rules gives, the UTC day it counts for and all that day has been paid with it.</summary>
public sealed record RulePayout(long Paid, DateOnly Day, long PaidThatDay);

/// <summary>What the rules paid on one UTC day: how many accounts got any, how much in all, and how many reached the cap of a day.</summary>
public sealed record RulePaidCount(int Accounts, long Paid, int AtCap)
{
    public static RulePaidCount None { get; } = new(0, 0, 0);
}

/// <summary>
/// The caps of the coins and experience of rule mechanics (docs/RULE_MECHANICS.md; numbers in <see cref="Domain.Game.Rules.RuleMechanicLimits"/>). The game
/// server counts them within the caps of a life, but the manager holds the caps again whatever it is sent, so a game server cannot make it mint more: what a
/// life asks for is kept within 0 and the cap of a life, then within what is left of the cap of the account's UTC day. One rule for every account.
/// </summary>
public static class RulePayouts
{
    /// <param name="asked">What the report says the rules gave in the life.</param>
    /// <param name="perLife">The most one life is paid.</param>
    /// <param name="perDay">The most one account is paid in a UTC day.</param>
    /// <param name="day">The day <paramref name="paidThatDay"/> is of; null when nothing was ever paid.</param>
    /// <param name="paidThatDay">What the account was paid that day.</param>
    /// <param name="today">The UTC day of the report.</param>
    public static RulePayout Pay(long asked, long perLife, long perDay, DateOnly? day, long paidThatDay, DateOnly today)
    {
        var soFar = day == today ? Math.Clamp(paidThatDay, 0, perDay) : 0;
        var paid = Math.Min(Math.Clamp(asked, 0, perLife), perDay - soFar);
        return new RulePayout(paid, today, soFar + paid);
    }
}
