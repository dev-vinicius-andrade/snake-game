using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Library.Commons.Game.Domain.Interfaces.Services;

public interface IObstacleService
{
    /// <param name="range">How far the shot flies, in world units; it never leaves the room. Left out, it flies to the edge.</param>
    IObstacle Create(ITrackableId trackableId, IRoom room, IPointAxis initialPosition, IMovementDirection direction,
        int size, ITrackableId createdBy, double range = double.PositiveInfinity);

    bool IsOnEndPosition(IObstacle obstacle);
}