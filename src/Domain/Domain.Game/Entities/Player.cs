using System.Text.Json.Serialization;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Entities;
[Serializable]
internal record Player(Guid Guid, string Name) : IPlayer
{
    [JsonIgnore]
    public Guid? AccountId { get; set; }
    [JsonIgnore]
    public string? Badge { get; set; }
    [JsonIgnore]
    public string? BadgeId { get; set; }

    public string? Skin { get; set; }

    public string? Glow { get; set; }

    public string? Wears { get; set; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, int> Skills { get; set; } = new Dictionary<string, int>();
    public IPointAxis CurrentPosition { get; set; } = null!;
    public Direction CurrentDirection { get; set; } 
    public bool IsConnected { get; set; }
    public IMovementDirection Direction { get; set; } = null!;
    public IColor BackgroundColor { get; set; } = null!;
    public IColor? BorderColor { get; set; }
    public IList<IPointAxis> Path { get; set; } = null!;
    [JsonIgnore]
    public IList<IPointAxis> Trail { get; set; } = new List<IPointAxis>();
    public bool IsAlive { get; set; } = true;
    public long Score { get; set; }
    public int FoodsEaten { get; set; }
    public IList<string> Perks { get; set; } = new List<string>();
    public IList<int> PerkTiers { get; set; } = new List<int>();
    [JsonIgnore]
    public IList<string> GrantedPerks { get; set; } = new List<string>();
    [JsonIgnore]
    public IDictionary<string, int> TierSurges { get; set; } = new Dictionary<string, int>();
    [JsonIgnore]
    public int BonusLives { get; set; }
    [JsonIgnore]
    public int LivesUsed { get; set; }
    [JsonIgnore]
    public DateTimeOffset? ProtectedUntil { get; set; }
    [JsonIgnore]
    public DateTimeOffset? SpawnProtectedUntil { get; set; }
    [JsonIgnore]
    public IDictionary<string, AbilityTimer> Abilities { get; set; } = new Dictionary<string, AbilityTimer>();
    [JsonIgnore]
    public IList<ActivePowerUp> PowerUps { get; set; } = new List<ActivePowerUp>();
    [JsonIgnore]
    public bool AutoAbilities { get; set; }
    public int LivesLeft { get; set; }
    public bool AutoFire { get; set; }
    [JsonIgnore]
    public int BurstRemaining { get; set; }
    [JsonIgnore]
    public int BurstTicks { get; set; }
    public bool IsBoosting { get; set; }
    public int BoostTicks { get; set; }
    public int ShotCooldownTicks { get; set; }
    public double Heading { get; set; }
    public double TargetHeading { get; set; }
    public double WidthScale { get; set; } = 1;
    [JsonIgnore]
    public double RegeneratedMass { get; set; }
    [JsonIgnore]
    public double BoostTrailOwed { get; set; }
    public string Id { get; set; } = null!;

    /// <summary>
    /// What killed this snake by collision: direction, mass, width and positions of both snakes at the moment of impact.
    /// Set only when the snake dies from running into another snake; cleared on respawn. Never sent to other players.
    /// Typed as object? to satisfy IPlayer; the snapshot builder reads it via pattern matching on CollisionDeathReport.
    /// </summary>
    [JsonIgnore]
    public object? DeathReport { get; set; }

    /// <summary>The typed death report for internal use within Domain.Game.</summary>
    [JsonIgnore]
    internal CollisionDeathReport? TypedDeathReport
    {
        get => DeathReport as CollisionDeathReport;
        set => DeathReport = value;
    }
}

/// <summary>Snapshot of the collision that killed a snake, captured at the moment of death for the dying player's own HUD.</summary>
public sealed record CollisionDeathReport(
    Direction VictimDirection,
    long VictimMass,
    double VictimWidth,
    double VictimHeadX,
    double VictimHeadY,
    long OtherMass,
    double OtherWidth,
    double OtherSegmentX,
    double OtherSegmentY,
    bool HeadHit);
