using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Domain.Game.Settings;

namespace Domain.Game.Keeping;

/// <summary>
/// Keeping lives (docs/GAME_DESIGN.md, 5c and 5d), the settings group <c>keptLives</c> of the gameplay config: the grace of a dropped snake and the time
/// between steps away are read by the game servers (from the config they fetch, at each dropped link and each step away), how long a life is kept by the
/// manager (at each life it keeps).
/// </summary>
public sealed record LifeKeepingOptions : ISettingsGroup
{
    /// <summary>The longest grace that may be set: a snake coasting for longer would only be a free target.</summary>
    public const int MaxGraceSeconds = 60;

    /// <summary>
    /// Seconds a snake stays in the world, going straight on, after its player's connection dropped (10). 0 is the old way: the snake leaves at
    /// once and its life ends, nothing is kept.
    /// </summary>
    [Setting("Grace after a dropped link", Category = SettingCategories.KeptLives, Description = "Seconds a snake stays in the world, going straight on, after its player's link dropped; coming back in time takes it over. 0: it leaves at once and nothing is kept.", Min = 0, Max = MaxGraceSeconds, Step = 1, Unit = SettingUnits.Seconds)]
    public int GraceSeconds { get; init; } = 10;

    /// <summary>Minutes from coming back after stepping away to the next step away (3): nobody blinks in and out of the room to shake off pursuers.</summary>
    [Setting("Time between steps away", Category = SettingCategories.KeptLives, Description = "Minutes from coming back after stepping away to the next step away, so nobody blinks in and out of the room to shake off pursuers.", Min = 0, Max = 120, Step = 1, Unit = SettingUnits.Minutes)]
    public int PauseCooldownMinutes { get; init; } = 3;

    /// <summary>Minutes a life lost to a dropped connection or a restart of the server is kept (10; 1 to 120).</summary>
    [Setting("Kept after a drop or restart", Category = SettingCategories.KeptLives, Description = "Minutes the manager keeps a life lost to a dropped link or a restart of the server; a change counts for lives kept from then on.", Min = 1, Max = 120, Step = 1, Unit = SettingUnits.Minutes)]
    public int KeepMinutes { get; init; } = 10;

    /// <summary>Hours a life the player put away on purpose is kept (24; 1 to 168).</summary>
    [Setting("Kept when put away", Category = SettingCategories.KeptLives, Description = "Hours the manager keeps a life its player put away on purpose; a change counts for lives kept from then on.", Min = 1, Max = 168, Step = 1, Unit = SettingUnits.Hours)]
    public int PausedHours { get; init; } = 24;

    public TimeSpan Grace() => TimeSpan.FromSeconds(Math.Clamp(GraceSeconds, 0, MaxGraceSeconds));

    public TimeSpan PauseCooldown() => TimeSpan.FromMinutes(Math.Clamp(PauseCooldownMinutes, 0, 120));

    /// <summary>
    /// How long a step away counts down before the snake leaves: the grace, or 10 seconds when there is no grace for a lost link, so stepping away is never
    /// instant (docs/GAME_DESIGN.md, 5d).
    /// </summary>
    public TimeSpan StepAwayCountdown() => Grace() > TimeSpan.Zero ? Grace() : TimeSpan.FromSeconds(10);

    /// <summary>How long the manager keeps a life: <see cref="PausedHours"/> when its player put it away, else <see cref="KeepMinutes"/>.</summary>
    public TimeSpan KeepFor(bool paused) => paused
        ? TimeSpan.FromHours(Math.Clamp(PausedHours, 1, 168))
        : TimeSpan.FromMinutes(Math.Clamp(KeepMinutes, 1, 120));

    /// <summary>Throws an <see cref="ArgumentOutOfRangeException"/> naming the first setting out of its range.</summary>
    public void EnsureValid() => SettingRanges.EnsureInRange(this);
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
