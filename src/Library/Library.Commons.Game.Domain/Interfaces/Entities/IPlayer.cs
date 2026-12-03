using System.Text.Json.Serialization;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;

namespace Library.Commons.Game.Domain.Interfaces.Entities;

public interface IPlayer : IId, ITrackableId
{
    string Name { get; }
    /// <summary>The account of a signed-in player; null for a guest. Its stats are counted only when set. Never sent to clients.</summary>
    [JsonIgnore]
    Guid? AccountId { get; set; }
    /// <summary>The icon of the badge of its account (the manager tells, docs/ACHIEVEMENTS.md); null without one. Shown next to its name.</summary>
    [JsonIgnore]
    string? Badge { get; set; }
    /// <summary>The id of the achievement the badge is; null without a badge.</summary>
    [JsonIgnore]
    string? BadgeId { get; set; }

    /// <summary>The id of the skin the snake wears (docs/COSMETICS.md); null for none. Only drawn: no rule reads it.</summary>
    string? Skin { get; set; }

    /// <summary>The id of the glow around the snake; null for none. Only drawn: no rule reads it.</summary>
    string? Glow { get; set; }

    /// <summary>The ids of what else the snake wears (eyes, a trail, a burst), separated by commas; null for none. Only drawn: no rule reads it.</summary>
    string? Wears { get; set; }

    /// <summary>
    /// The ranks of the skills of its account (docs/PROGRESSION.md), by skill id; empty for a guest. What they give is scaled by how much the
    /// room counts skills, which is nothing in a room that does not. Never sent to clients.
    /// </summary>
    [JsonIgnore]
    IReadOnlyDictionary<string, int> Skills { get; set; }
    IPointAxis CurrentPosition { get; set; }
    Direction CurrentDirection { get; set; }
    IMovementDirection Direction { get; set; }
    IColor BackgroundColor { get; set; }
    IColor? BorderColor { get; set; }
    IList<IPointAxis> Path { get; set; }
    /// <summary>
    /// Where the head has been, oldest first and the head last. The body is laid out along it, so it never goes to clients.
    /// </summary>
    [JsonIgnore]
    IList<IPointAxis> Trail { get; set; }
    bool IsAlive { get; set; }
    long Score { get; set; }
    /// <summary>How many times wider than a new snake the head and body are (1 for a new snake). It grows with the score.</summary>
    double WidthScale { get; set; }
    /// <summary>Mass regeneration has given that does not make a whole one yet (0 to 1); it goes to the score once it does. Never sent to clients.</summary>
    [JsonIgnore]
    double RegeneratedMass { get; set; }
    /// <summary>Mass of food a boost owes the floor behind the snake that does not make a whole pellet yet (0 to 1); it drops once it does. Never sent to clients.</summary>
    [JsonIgnore]
    double BoostTrailOwed { get; set; }
    /// <summary>
    /// What killed this snake by collision: direction, mass, width and positions of both snakes at the moment of impact.
    /// Set only when the snake dies from running into another snake; cleared on respawn. Never sent to other players.
    /// The concrete type is internal to Domain.Game; the snapshot builder reads it via pattern matching.
    /// </summary>
    [JsonIgnore]
    object? DeathReport { get; set; }
    /// <summary>True while the player holds the boost control.</summary>
    /// <summary>Foods eaten in this life. Perks are earned from it.</summary>
    int FoodsEaten { get; set; }
    /// <summary>Ids of the perks the snake has, in the order they were earned.</summary>
    IList<string> Perks { get; set; }
    /// <summary>The tier each of <see cref="Perks"/> is at, 1 for the first, in the same order.</summary>
    IList<int> PerkTiers { get; set; }
    /// <summary>Ids of perks the snake was given, for example by a prize, whatever the foods it has eaten. Lost with the snake.</summary>
    [JsonIgnore]
    IList<string> GrantedPerks { get; set; }
    /// <summary>Tiers a reward lifted each perk by, beyond its foods. Lost with the snake.</summary>
    [JsonIgnore]
    IDictionary<string, int> TierSurges { get; set; }
    /// <summary>Lives rewards gave, on top of the ones perks give.</summary>
    [JsonIgnore]
    int BonusLives { get; set; }
    /// <summary>Lives already used up in this life, to be saved from dying.</summary>
    [JsonIgnore]
    int LivesUsed { get; set; }
    /// <summary>Nothing can hurt the snake until this moment (after it was born, a life saved it, a shield or a power-up). Null: not protected.</summary>
    [JsonIgnore]
    DateTimeOffset? ProtectedUntil { get; set; }
    /// <summary>
    /// Until this moment the snake has just been born: it cannot be hurt, and it neither dies on another snake nor kills one that runs into
    /// it. Cleared when it shoots. Null: not just born. Never sent to clients.
    /// </summary>
    [JsonIgnore]
    DateTimeOffset? SpawnProtectedUntil { get; set; }
    /// <summary>For each cooldown perk (by id): when it can be used again and until when it is on.</summary>
    [JsonIgnore]
    IDictionary<string, AbilityTimer> Abilities { get; set; }
    /// <summary>The power-ups a reward gave the snake, each with the moment it wears off. Lost with the snake.</summary>
    [JsonIgnore]
    IList<ActivePowerUp> PowerUps { get; set; }
    /// <summary>True when the player asked for cooldown perks to be used by themselves (for the eye controls, which have no spare gesture).</summary>
    [JsonIgnore]
    bool AutoAbilities { get; set; }
    /// <summary>Times the snake can still be saved from dying (perks and rewards, minus the ones used). For the HUD.</summary>
    int LivesLeft { get; set; }
    /// <summary>True when a perk lets the snake keep shooting while the shoot control is held.</summary>
    bool AutoFire { get; set; }
    /// <summary>Shots of a burst still to fire.</summary>
    [JsonIgnore]
    int BurstRemaining { get; set; }
    /// <summary>Ticks until the next shot of the burst.</summary>
    [JsonIgnore]
    int BurstTicks { get; set; }
    bool IsBoosting { get; set; }
    /// <summary>Boosted ticks since the last mass was spent.</summary>
    int BoostTicks { get; set; }
    /// <summary>Simulation ticks left before the next shot is allowed.</summary>
    int ShotCooldownTicks { get; set; }
    /// <summary>Direction of travel in radians: 0 is right, positive turns clockwise on screen (up is -PI/2).</summary>
    double Heading { get; set; }
    /// <summary>Heading the snake is turning toward. Equal to <see cref="Heading"/> when not steering.</summary>
    double TargetHeading { get; set; }
    //DateTime LastDirectionChange { get; set; }
}