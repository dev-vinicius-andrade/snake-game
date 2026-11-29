using System.Collections.Concurrent;

namespace Application.Game.Server.Services;

/// <summary>How much of the world a screen shows, in world units.</summary>
/// <param name="FoodChanges">The client takes the foods as changes instead of the whole list each time.</param>
/// <param name="SnakeChanges">The client keeps what seldom changes of each snake and takes it only when it is new or changed (<see cref="SnakesTold"/>).</param>
public readonly record struct ViewSize(double Width, double Height, bool FoodChanges = false, bool SnakeChanges = false);

/// <summary>
/// What each connection said its screen shows. The game loop sends a player the snakes, shots and foods in that part of the world, so a
/// big room costs a player no more than a small one. A connection that said nothing is sent the whole room.
/// </summary>
public sealed class PlayerViews
{
    /// <summary>No screen is taken to show less than this, so a wrong number never hides what is next to the snake.</summary>
    public const double Smallest = 300;

    /// <summary>The most a screen is taken to show: a very wide monitor with the fattest snake. A larger claim is cut to it.</summary>
    public const double Largest = 3200;

    private readonly ConcurrentDictionary<string, ViewSize> _views = new();

    public void Set(string connectionId, double width, double height, bool foodChanges = false, bool snakeChanges = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionId);
        if (!double.IsFinite(width) || !double.IsFinite(height)) return;
        _views[connectionId] = new ViewSize(Math.Clamp(width, Smallest, Largest), Math.Clamp(height, Smallest, Largest), foodChanges, snakeChanges);
    }

    public ViewSize? Of(string connectionId)
        => _views.TryGetValue(connectionId, out var view) ? view : null;

    public void Remove(string connectionId) => _views.TryRemove(connectionId, out _);
}
