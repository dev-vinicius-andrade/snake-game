using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Keeping;

/// <summary>How long a snake whose player dropped stays in the world, from <c>LifeKeeping:GraceSeconds</c> (docs/GAME_DESIGN.md, 5c).</summary>
public sealed record LifeKeepingOptions
{
    public const string SectionName = "LifeKeeping";

    /// <summary>The longest grace that may be set: a snake coasting for longer would only be a free target.</summary>
    public const int MaxGraceSeconds = 60;

    /// <summary>
    /// Seconds a snake stays in the world, going straight on, after its player's connection dropped (10). 0 is the old way: the snake leaves at
    /// once and its life ends, nothing is kept.
    /// </summary>
    public int GraceSeconds { get; init; } = 10;

    public TimeSpan Grace => TimeSpan.FromSeconds(Math.Clamp(GraceSeconds, 0, MaxGraceSeconds));

    /// <summary>Minutes from coming back after stepping away to the next step away (3): nobody blinks in and out of the room to shake off pursuers.</summary>
    public int PauseCooldownMinutes { get; init; } = 3;

    public TimeSpan PauseCooldown => TimeSpan.FromMinutes(Math.Clamp(PauseCooldownMinutes, 0, 120));

    /// <summary>
    /// How long a step away counts down before the snake leaves: the grace, or 10 seconds when there is no grace for a lost link, so stepping away is never
    /// instant (docs/GAME_DESIGN.md, 5d).
    /// </summary>
    public TimeSpan StepAwayCountdown => Grace > TimeSpan.Zero ? Grace : TimeSpan.FromSeconds(10);
}

/// <summary>
/// A snake that left the world alive with its life in keeping: the life, whose it is, where it may come back, and the report of the life to send
/// for its account if it never comes back (applied by the manager when the kept life expires, never when it is taken).
/// </summary>
public sealed record Departure(IPlayer Player, KeptLife Life, string Owner, string Origin, Guid? AccountId, LifeStatsReport? AbandonReport,
    KeepReason Reason = KeepReason.Dropped);

/// <summary>Why a life went into keeping. It decides how long it is kept (the manager's settings) and is counted apart by the MCP tool.</summary>
public enum KeepReason
{
    /// <summary>The player's connection dropped and it did not come back within the grace time.</summary>
    Dropped,

    /// <summary>The server was going away (a deploy, maintenance).</summary>
    Restart,

    /// <summary>The player stepped away on purpose (docs/GAME_DESIGN.md, 5d).</summary>
    Paused,
}

/// <summary>What became of asking to step away (docs/GAME_DESIGN.md, 5d).</summary>
public enum StepAwayAnswer
{
    /// <summary>The countdown runs (or already ran): the snake leaves when it is over, if it is still alive.</summary>
    Started,

    /// <summary>The snake is dead, gone, a bot, or its link already dropped.</summary>
    NotPlaying,

    /// <summary>Its life cannot be kept: a survival run, or a guest whose page has no key.</summary>
    CannotKeep,

    /// <summary>It is the wanted snake of a bounty: no stepping away while wanted.</summary>
    Wanted,

    /// <summary>It came back from stepping away a moment ago.</summary>
    TooSoon,

    /// <summary>Its owner already has a snake waiting, which this would replace.</summary>
    AlreadyKept,
}

/// <summary>A snake taken over by a connection: the snake, and the connection it had.</summary>
public sealed record TakenOver(IPlayer Player, string OldConnectionId);

/// <summary>
/// Keeping lives (docs/GAME_DESIGN.md, 5c): a snake whose player dropped coasts for a grace time, a snake still alive after it leaves with its life
/// in keeping, and a kept life comes back into a newborn snake. Only the room's loop calls it, like the rest of the game state.
/// </summary>
public interface ILifeKeeper
{
    /// <summary>Remembers the hash of the device key the snake's player joined with: only that key takes the snake over again.</summary>
    void SetResumeKey(IPlayer player, string? keyHash);

    /// <summary>The owner of the snake's life (<see cref="KeptLifeRules.OwnerOf"/>); null when it has none (a guest whose browser sent no key).</summary>
    string? OwnerOf(IPlayer player);

    /// <summary>
    /// The player's connection dropped: the snake goes straight on with no steering (and stops boosting) until <paramref name="until"/>, still
    /// able to die and be hit like any other. False when it is not alive.
    /// </summary>
    bool StartCoasting(IPlayer player, DateTimeOffset until, KeepReason reason = KeepReason.Dropped);

    bool IsCoasting(IPlayer player);

    /// <summary>
    /// The coasting snakes of the room whose grace is over: each one still alive leaves the world without dropping its mass (it is not dead), its life
    /// in keeping; one whose life cannot be kept (a survival run, a guest with no key) leaves as a snake that left always did.
    /// </summary>
    Task<IReadOnlyList<Departure>> DepartCoastedAsync(IGameState gameState);

    /// <summary>
    /// Takes a living snake out of the world with its life in keeping: no mass dropped, nothing reported (the life is not over). Null, and nothing
    /// done, when the snake is dead, a bot, or its life cannot be kept (<see cref="KeptLifeRules.OriginOf"/>, <see cref="OwnerOf"/>).
    /// </summary>
    Departure? Depart(IGameState gameState, IPlayer player, KeepReason reason = KeepReason.Dropped);

    /// <summary>
    /// Gives a snake just born (with the usual safe spawn and birth protection) the life that was kept: the same life goes on. Nothing in a survival room.
    /// </summary>
    void ResumeLife(IGameState gameState, IPlayer player, KeptLife life);

    /// <summary>
    /// Gives a connection the snake whose player it is: the snake of <paramref name="playerId"/> when the key matches (a snake that has a key needs it;
    /// one that has none, from an older page, is taken as before), or null.
    /// </summary>
    TakenOver? TakeOver(IGameState gameState, Guid playerId, string connectionId, string? keyHash);

    /// <summary>A coasting snake of the room whose life is <paramref name="owner"/>'s, taken over by the connection; null when there is none.</summary>
    TakenOver? TakeOverCoasting(IGameState gameState, string owner, string connectionId, string? keyHash);

    /// <summary>
    /// The player asks to step away (docs/GAME_DESIGN.md, 5d): the snake stays in the world, steered as before and as hittable as ever, until
    /// <paramref name="until"/>, then leaves with its life in keeping. Refused while it is wanted, within <paramref name="between"/> of its last return
    /// from a step away, and when its life cannot be kept.
    /// </summary>
    StepAwayAnswer StepAway(IGameState gameState, IPlayer player, DateTimeOffset until, TimeSpan between);

    /// <summary>Calls the step away off: the snake plays on. False when it was not stepping away.</summary>
    bool CancelStepAway(IPlayer player);

    /// <summary>How long until the snake steps away; null when it is not stepping away.</summary>
    TimeSpan? StepAwayLeft(IPlayer player);
}
