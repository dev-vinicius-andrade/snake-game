namespace Library.Commons.Game.Domain.Entities;

/// <summary>
/// What the snake being played has done in its present life, for its own HUD (docs/GAME_DESIGN.md, the HUD). Kept for every snake, with
/// an account or without, and gone when the life ends: the next one starts at nothing.
/// </summary>
public readonly record struct LifeTally(int Kills, int Turrets, int Vaults, int Prizes, int Bounties)
{
    /// <summary>Nothing done yet: a new life, and what a snake that is not there has.</summary>
    public static LifeTally None => default;

    public bool IsEmpty => Kills == 0 && Turrets == 0 && Vaults == 0 && Prizes == 0 && Bounties == 0;
}
