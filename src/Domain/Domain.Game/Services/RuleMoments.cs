using System.Collections.Concurrent;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Services;

/// <summary>The inputs every trigger has: what the snake of a moment is like at that moment.</summary>
public readonly record struct RuleSnake(double Mass, double Length, double AliveSeconds, double Boosting);

/// <summary>What hurt a snake, as the <c>cause</c> input of <see cref="RuleTrigger.Hurt"/> says it.</summary>
public enum RuleHurtCause
{
    Shot = 0,
    Strike = 1,
    Mine = 2,
    Zone = 3
}

/// <summary>
/// One game moment a rule may answer: the trigger, the snake (and the other snake, when it has one), what the snake was like (<see cref="Self"/>;
/// a <see cref="Late"/> moment is read when the runner gets to it, as for a birth, whose life is settled later in the same frame) and the trigger's
/// own inputs in their order.
/// </summary>
internal struct RuleMoment
{
    public RuleTrigger Trigger;
    public IPlayer Snake;
    public IPlayer? Other;
    public RuleSnake Self;
    public bool Late;
    public double A;
    public double B;
    public double C;
}

/// <summary>
/// Where the game tells the rule mechanics (docs/RULE_MECHANICS.md) of its moments, room by room, for the rule runner of each room's loop to answer
/// in the same frame. A moment of a trigger without a rule costs one array check (<see cref="Wants"/>) and is not kept. While the runner applies an
/// effect, no moment is kept (<see cref="Quiet"/>): an effect never fires a trigger, so rules never chain or loop. It also keeps, per account, the level
/// a life's report reached (the manager's <c>xp.leveledUp</c>) until that account's next spawn, in memory only.
/// </summary>
public sealed class RuleMoments(RuleMechanicCatalog catalog)
{
    /// <summary>The most accounts whose level-up is kept at once; past it the list starts over (a level-up nobody came back for is lost).</summary>
    private const int MostLevelUps = 10_000;

    private sealed class RoomMoments
    {
        public readonly object Gate = new();
        public RuleMoment[] Items = new RuleMoment[16];
        public int Count;
    }

    private readonly ConcurrentDictionary<Guid, RoomMoments> _rooms = new();
    private readonly ConcurrentDictionary<Guid, int> _levelUps = new();

    [ThreadStatic] private static int t_quiet;

    /// <summary>The rules these moments are for.</summary>
    public RuleMechanicCatalog Catalog { get; } = catalog ?? throw new ArgumentNullException(nameof(catalog));

    /// <summary>Whether a moment of <paramref name="trigger"/> is worth telling: a rule answers it, and no effect is being applied on this thread.</summary>
    public bool Wants(RuleTrigger trigger) => Catalog.Wants(trigger) && t_quiet == 0;

    /// <summary>Keeps a moment of the room, its snake as it is now.</summary>
    public void Record(Guid room, RuleTrigger trigger, IPlayer snake, IPlayer? other, RuleSnake self, double a = 0, double b = 0, double c = 0)
    {
        ArgumentNullException.ThrowIfNull(snake);
        if (t_quiet != 0) return;
        Add(room, new RuleMoment { Trigger = trigger, Snake = snake, Other = other, Self = self, A = a, B = b, C = c });
    }

    /// <summary>Keeps a moment of the room whose inputs are read when the runner gets to it (a birth, a level-up: the life is settled later in the frame).</summary>
    public void RecordLate(Guid room, RuleTrigger trigger, IPlayer snake, double a = 0)
    {
        ArgumentNullException.ThrowIfNull(snake);
        if (t_quiet != 0) return;
        Add(room, new RuleMoment { Trigger = trigger, Snake = snake, Late = true, A = a });
    }

    private void Add(Guid room, in RuleMoment moment)
    {
        var moments = _rooms.GetOrAdd(room, static _ => new RoomMoments());
        lock (moments.Gate)
        {
            if (moments.Count == moments.Items.Length)
            {
                if (moments.Items.Length >= RuleMechanicLimits.MaxWaitingMoments) return;
                Array.Resize(ref moments.Items, Math.Min(moments.Items.Length * 2, RuleMechanicLimits.MaxWaitingMoments));
            }
            moments.Items[moments.Count++] = moment;
        }
    }

    /// <summary>
    /// Hands the moments the room kept to the runner: they are put in <paramref name="spare"/> (whose place the runner's emptied array takes), and how
    /// many they are is returned. Allocates nothing.
    /// </summary>
    internal int Take(Guid room, ref RuleMoment[] spare)
    {
        if (!_rooms.TryGetValue(room, out var moments)) return 0;
        lock (moments.Gate)
        {
            var count = moments.Count;
            if (count == 0) return 0;
            (moments.Items, spare) = (spare, moments.Items);
            moments.Count = 0;
            return count;
        }
    }

    /// <summary>A room that closed, or has no rule any more.</summary>
    public void Forget(Guid room) => _rooms.TryRemove(room, out _);

    /// <summary>
    /// While the returned scope lives, nothing this thread does is kept as a moment: the runner applies effects inside one, so an effect never
    /// fires a trigger. Dispose it on the same thread.
    /// </summary>
    public static QuietScope Quiet()
    {
        t_quiet++;
        return new QuietScope();
    }

    /// <summary>Ends a <see cref="Quiet"/>.</summary>
    public readonly struct QuietScope : IDisposable
    {
        public void Dispose() => t_quiet--;
    }

    /// <summary>A life's report took <paramref name="account"/> to <paramref name="level"/>: kept until its next spawn.</summary>
    public void LeveledUp(Guid account, int level)
    {
        if (level < 1) return;
        if (_levelUps.Count >= MostLevelUps) _levelUps.Clear();
        _levelUps[account] = level;
    }

    /// <summary>The level <paramref name="account"/> reached since its last spawn, taken: asked again, there is none.</summary>
    public bool TakeLevelUp(Guid account, out int level) => _levelUps.TryRemove(account, out level);
}
