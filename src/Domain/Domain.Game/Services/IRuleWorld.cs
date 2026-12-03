using Domain.Game.Rules;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Services;

/// <summary>
/// What the rule runner asks of the game (docs/RULE_MECHANICS.md): how a snake is now, and the paths an effect goes through, the ones the game already
/// has, so a rule is held by the same rules as everything else. Food and strikes go through <see cref="Library.Commons.Game.Domain.Interfaces.Services.IGameStateService"/>.
/// </summary>
public interface IRuleWorld
{
    /// <summary>The inputs every trigger has, for the snake as it is now.</summary>
    RuleSnake Describe(IPlayer player);

    /// <summary>The middle of the snake's head.</summary>
    Point HeadOf(IPlayer player);

    /// <summary>Whether the snake came back with a life that was kept (docs/GAME_DESIGN.md, 5c) since it was last asked; asked once per birth.</summary>
    bool CameBack(IPlayer player);

    /// <summary>Gives the snake <paramref name="mass"/> it did nothing for (already granted by the counted path of minted mass). Returns what it gave.</summary>
    long GiveMass(IGameState gameState, IPlayer player, long mass);

    /// <summary>
    /// Takes up to <paramref name="mass"/> from the snake through the mass damage path (it falls as food by the head), never more than
    /// <see cref="Rules.RuleMechanicLimits.MaxTakeShare"/> of what it has; a snake that cannot be hurt is left alone. Without
    /// <paramref name="canKill"/> it leaves at least <see cref="Rules.RuleMechanicLimits.LeastMassLeft"/>; with it, a take that finds no mass kills, as a
    /// hit does (an extra life saves it). True when the snake died.
    /// </summary>
    bool TakeMass(IGameState gameState, IPlayer player, long mass, bool canKill);

    /// <summary>Gives the snake a power-up as a reward does: <paramref name="kind"/> at <paramref name="amount"/> for <paramref name="seconds"/>.</summary>
    void GivePowerUp(IGameState gameState, IPlayer player, string kind, double amount, int seconds);

    /// <summary>Counts coins for the life's report (the manager pays them), within the caps of a life; nothing for a guest. Returns what it counted.</summary>
    long CountRuleCoins(IPlayer player, long coins);

    /// <summary>Counts experience for the life's report (the manager pays it), within the caps of a life; nothing for a guest. Returns what it counted.</summary>
    long CountRuleXp(IPlayer player, long xp);
}
