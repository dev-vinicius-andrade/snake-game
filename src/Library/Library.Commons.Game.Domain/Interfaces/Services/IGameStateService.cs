using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Library.Commons.Game.Domain.Interfaces.Services;

public interface IGameStateService
{
    Task<IPlayer?> CreatePlayerInRoom(string playerId, string nickname, Guid roomId,
        CancellationToken cancellationToken=default);

    IList<IPointAxis> GenerateInitialPath(IPointAxis initialPosition, IPointAxis initialDirection);
    KeyValuePair<Direction, IPointAxis>? RandomDirection() ;

    IPointAxis GenerateInitialPosition(in int snakeConfigurationHeadSize,
        in int xMaxValue, in int yMaxValue);

    IColor GetAvailableColor(IRoom room);
    IPointAxis GetAvailablePosition(IRoom room);
    IFood GenerateFood(IRoom room);
    string GetRandomAvailableColor(IRoom room);
    bool IsColorBeeingUsed(IRoom room, string color);
    bool AnyCharWithColor(IRoom room, string color);
    bool AnyFoodWithColor(IRoom room, string color);
    bool HasPositionBeeingUsed(IRoom room, IPointAxis position, int delta = 0);
    bool AnyCharInPosition(IRoom room, IPointAxis position, int delta = 0);
    bool AnyFoodInPosition(IRoom room, IPointAxis position, int delta = 0);
    IGameState? GetGameState(ITrackableId roomId);
    IGameState CreateGameState(IRoom room);
    void RemoveGameState(ITrackableId roomId);
    bool ChangeDirectionByPlayerId(string playerConnectionId, Direction? direction = null);
    bool SetBoostByPlayerId(string playerConnectionId, bool active);
    /// <summary>Uses every cooldown ability of the snake that is ready (shield burst, dash, heal pulse, vacuum burst). False when none was.</summary>
    bool UseAbilityByPlayerId(string playerConnectionId);
    /// <summary>Makes the snake use its ready cooldown abilities by itself when they would help, for controls that have no key for them.</summary>
    bool SetAutoAbilitiesByPlayerId(string playerConnectionId, bool active);
    bool SteerByPlayerId(string playerConnectionId, double angle);
    Task MovePlayer(IGameState gameState, IPlayer player);
    bool CanGenerateFood(IGameState gameState);
    /// <summary>How many foods the room is given in this pass of the food generator: more a pass the more the room holds.</summary>
    int FoodsToGenerate(IGameState gameState);
    Task<(IPlayer player,string oldPlayerConnectionId)?> ReconnectPlayer(ITrackableId roomTrackableId, ITrackableId playerTrackableId, string playerConnectionId);
    Task<bool> DisconnectPlayer(ITrackableId roomTrackableId, ITrackableId playerTrackableId);
    Task CheckFoodCollision(IGameState gameState, IPlayer player);
    Task<IList<IScore>> GetScore(IGameState gameState, int skip=0, int take=10);
    Task Shoot(IGameState gameState, IRoom room, IPlayer player);
    Task CheckObstacleCollision(IGameState gameState, IPlayer player);
    Task MoveObstacles(IGameState gameState);
    Task ResolveSnakeCollisions(IGameState gameState);
    /// <summary>Fires a shot from the boss of the room along each angle (radians, 0 to the right, clockwise on screen). Nothing without a boss.</summary>
    void FireTurret(IGameState gameState, IReadOnlyList<double> angles);

    /// <summary>
    /// Lets the shots of snakes hurt the boss: each takes one hit point and is spent (a piercing one hits once and goes on). The snake
    /// that lands the last one gets the reward: food where the boss stood, and its perk.
    /// </summary>
    Task ResolveBossHits(IGameState gameState);

    /// <summary>
    /// Lets the shots of snakes hurt the vault, like the boss: each takes one hit point and is spent (a piercing one hits once and goes on).
    /// The shot that takes the last one opens it: the snake that fired it gets the prize, and every snake that damaged it its share of the pot.
    /// </summary>
    Task ResolveVaultHits(IGameState gameState);

    /// <summary>
    /// The swarm of a survival room (docs/SURVIVAL_MODE.md), once a tick: the shots of snakes hit its enemies, and every second tick it is
    /// born, moves, is rammed and bites. Nothing in any other room. A snake a bite killed is left dead for the caller to remove.
    /// </summary>
    Task ResolveSwarm(IGameState gameState);

    /// <summary>
    /// Makes every snake whose head is outside a circle (the short way round the world) pay: it loses up to <paramref name="mass"/> mass,
    /// which falls as food where it is, and a snake with none left dies. The invulnerable are skipped. Returns the snakes that died.
    /// </summary>
    IReadOnlyList<IPlayer> ApplyZoneDamage(IGameState gameState, double x, double y, double radius, long mass);

    /// <summary>
    /// Sets off every armed mine that a living head touches (the invulnerable pass over them): the mine goes, and every snake within its
    /// blast loses the mass of its segments in it, like a strike on the body. It never kills.
    /// </summary>
    void ResolveMines(IGameState gameState);

    /// <summary>
    /// Lightning or a meteor on a spot: a snake loses the mass of its body segments within the radius, or, when its head is within it, what a
    /// shot of a new snake on its head takes, which kills it when that is the last of its mass. The mass falls as food where it was hit.
    /// Snakes that cannot be harmed are skipped. Returns the snakes that died, for the caller to notify and remove.
    /// </summary>
    /// <param name="kind">What falls: a snake that loses mass to it counts a hit of this kind in its stats.</param>
    IReadOnlyList<IPlayer> StrikeArea(IGameState gameState, double x, double y, double radius, WorldStrikeKind kind = WorldStrikeKind.Lightning);
    IPlayer? GetPlayer(IGameState gameState, ITrackableId trackableId);

    /// <summary>
    /// Tags a player with the account it signed in with: from now on the stats of its life are counted, and they are reported
    /// (<see cref="IStatsReporter"/>) once, when the player is removed (<see cref="DisconnectPlayer"/>), whether it died or left.
    /// </summary>
    void AttachAccount(IPlayer player, Guid accountId);

    /// <summary>A shrinking zone of the room came to its end: every snake alive lived through it, which its stats count.</summary>
    void CountZoneSurvived(IGameState gameState);

    /// <summary>The stats of a signed-in snake that died and is not removed yet (they are reported then); null otherwise.</summary>
    LifeStatsReport? FinishedStatsOf(IPlayer player);

    /// <summary>What the snake has done in the life it is playing (kills, turrets, vaults, prizes, bounties), for its own HUD; empty for a snake not alive.</summary>
    LifeTally TallyOf(IPlayer player);

    /// <summary>
    /// A strike of a custom event: as <see cref="StrikeArea(IGameState, double, double, double, WorldStrikeKind)"/>, but with
    /// <paramref name="headsToo"/> false a head inside it is not hit: the strike takes only the body segments it reaches and never kills.
    /// </summary>
    IReadOnlyList<IPlayer> StrikeArea(IGameState gameState, double x, double y, double radius, WorldStrikeKind kind, bool headsToo);

    /// <summary>
    /// Food of a custom event's rain, worth <paramref name="value"/>, at a spot, through the food field like any food. Null, and nothing added,
    /// when the room already holds <paramref name="roomShare"/> times its normal food count.
    /// </summary>
    IFood? RainFood(IGameState gameState, double x, double y, long value, double roomShare);

    /// <summary>
    /// Gives a snake a power-up effect until <paramref name="until"/>, as an area of a custom event does many times a second; one the snake
    /// already has for longer is left as it is. Auto fire and invulnerability are shown as a reward's are.
    /// </summary>
    void RefreshPowerUp(IGameState gameState, IPlayer player, string effect, double amount, DateTimeOffset until);
}