namespace Library.Commons.Game.Domain.Interfaces.Entities;

public interface IObstacle: ITrackableId
{
    IPointAxis InitialPosition { get; }
    IPointAxis CurrentPosition { get; set; }
    IPointAxis EndPosition { get; }
    /// <summary>
    /// How far the shot flies, in world units. A shot with a range goes round the edge of the world like a snake does and ends when it
    /// has flown that far; one without (infinity) ends at the edge of the room.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    double Range { get; }
    /// <summary>How far the shot has flown.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    double Travelled { get; set; }
    IMovementDirection Direction { get; }
    long Size { get; }
    ITrackableId CreatedyBy { get; init; }
    /// <summary>How fast the shot flies compared with a plain one, 1 without perks.</summary>
    double SpeedFactor { get; set; }
    /// <summary>A piercing shot goes on through snakes instead of ending at the first one.</summary>
    bool Piercing { get; set; }
    /// <summary>Snakes a piercing shot has already hit, so each is hit once.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    ISet<Guid> HitPlayers { get; }
    /// <summary>Snakes a piercing shot has already hit on the head: after their body it can still reach their head, once.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    ISet<Guid> HitHeads { get; }
}