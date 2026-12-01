namespace Domain.Game.Rules;

/// <summary>How good a bot is. Bots differ, so some are easy to trap and some are not.</summary>
/// <param name="Lookahead">How far ahead it sees what is in its way, in world units.</param>
/// <param name="SenseRadius">How far it sees food.</param>
/// <param name="Aggression">0 never shoots or chases, 1 does whenever it can.</param>
/// <param name="ReactionMilliseconds">How long it takes between two decisions.</param>
public sealed record BotSkill(double Lookahead, double SenseRadius, double Aggression, double ReactionMilliseconds)
{
    /// <summary>A skill between the clumsiest and the sharpest, from a number in [0, 1) for each trait.</summary>
    public static BotSkill From(double sight, double aggression, double reaction)
        => new(Lookahead: 140 + 160 * sight, SenseRadius: 350 + 450 * sight, Aggression: aggression, ReactionMilliseconds: 110 + 240 * reaction);
}

/// <summary>What a point of another snake is: a segment of its body, its head, or a spot its head is heading for.</summary>
public enum BotSnakePart
{
    Body,
    Head,
    Way
}

/// <summary>Something a bot had better not run into: a point and how far around it reaches, and for a snake, which part of it.</summary>
public readonly record struct BotThreat(Point At, double Radius, BotSnakePart Part = BotSnakePart.Body);

public readonly record struct BotFood(Point At, long Value);

/// <summary>A circle a bot had better stay in.</summary>
public readonly record struct BotZone(Point Middle, double Radius);

/// <summary>What a bot sees when it decides.</summary>
/// <param name="Wander">Where it heads when nothing attracts it.</param>
/// <param name="Snakes">The segments of the other snakes, their heads marked, and where their heads are going: in the way, and what a shot is aimed at.</param>
/// <param name="Hazards">Mines, shots, strikes, the boss: in the way only.</param>
public sealed record BotView(
    Point Head, double Heading, long Score, double Width, double RoomWidth, double RoomHeight, double Wander,
    IReadOnlyList<BotFood> Foods, IReadOnlyList<BotThreat> Snakes, IReadOnlyList<BotThreat> Hazards, BotZone? Zone = null);

/// <summary>What a bot does until it decides again.</summary>
/// <param name="Angle">The heading it steers to.</param>
/// <param name="ShotLinedUp">Another snake is straight ahead, in range, and it has the mass to shoot.</param>
/// <param name="HeadLinedUp">
/// What a shot straight ahead would reach first is the head of another snake: a hit there takes about three times what one on the body
/// does, so the bot is keener to shoot.
/// </param>
public sealed record BotDecision(double Angle, bool Boost, bool ShotLinedUp, bool HeadLinedUp = false);

/// <summary>
/// Decides what a bot snake does, from what it sees: it goes for the food that is worth most for the way, turns away from what is
/// in its path (other snakes kill, mines and shots hurt), stays in the safe zone, and tells when a shot is lined up. A bot that likes a
/// fight turns to the head of another snake that its body does not cover, near the way it goes: a hit on the head pays three times one
/// on the body. No state and no randomness: the same view gives the same decision. Distances are the short way round the world, which wraps.
/// </summary>
public sealed class BotBrain
{
    /// <summary>Ways it considers, as turns from its heading, in degrees.</summary>
    private static readonly double[] TurnsInDegrees = [0, 25, -25, 50, -50, 80, -80, 120, -120, 160, -160];
    /// <summary>Heavier than anything a way can be wanted for: a blocked way is taken only when every way is blocked.</summary>
    private const double DangerWeight = 4;
    /// <summary>What a blocked way costs at the far end of what the bot sees; it grows to 1 as the thing gets close.</summary>
    private const double DangerAtSight = 0.55;
    /// <summary>How much wider than itself the bot wants its way: it turns in a curve, and cuts the corner.</summary>
    private const double WidthMargin = 1.5;
    private const double TurnCostPerRadian = 0.05;
    private const double ZoneEdgeShare = 0.85;
    private const double FoodDistanceBias = 30;
    private const double ShotRange = 420;
    private const double RichFoodValue = 5;
    private const double ChaseAggression = 0.5;
    /// <summary>How far to either side of its heading a bot looks for a head to turn to, in radians (30 degrees).</summary>
    private const double AimCone = Math.PI / 6;

    private readonly BotOptions _options;

    public BotBrain(BotOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    public BotDecision Decide(BotView view, BotSkill skill)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(skill);

        var food = BestFood(view, skill);
        var wanted = WantedAngle(view, food, HeadToAim(view, skill));
        var angle = TurnsInDegrees
            .Select(turn => view.Heading + turn * Math.PI / 180)
            .MaxBy(candidate => Appeal(view, skill, candidate, wanted));
        var boost = IsWorthBoosting(view, skill, food) && Danger(view, skill, angle) == 0;
        var linedUp = IsShotLinedUp(view, skill);
        return new BotDecision(Normalize(angle), boost, linedUp, linedUp && FirstReached(view, view.Heading) == BotSnakePart.Head);
    }

    private static double Appeal(BotView view, BotSkill skill, double candidate, double wanted)
        => Math.Cos(candidate - wanted)
           - DangerWeight * Danger(view, skill, candidate)
           - TurnCostPerRadian * Math.Abs(Normalize(candidate - view.Heading));

    /// <summary>The zone first when the bot is near its edge or out, then a head to shoot, then food, then wherever it was wandering.</summary>
    private static double WantedAngle(BotView view, BotFood? food, Point? head)
    {
        if (view.Zone is { } zone && Length(Delta(view, zone.Middle)) > zone.Radius * ZoneEdgeShare)
            return AngleTo(view, zone.Middle);
        if (head is { } aim) return AngleTo(view, aim);
        return food is { } target ? AngleTo(view, target.At) : view.Wander;
    }

    /// <summary>
    /// For a bot that likes a fight and has the mass to shoot: the nearest head of another snake in range, near the way it goes, that a
    /// shot would reach before any body; null when there is none.
    /// </summary>
    private Point? HeadToAim(BotView view, BotSkill skill)
    {
        if (skill.Aggression < ChaseAggression || view.Score < _options.MinScoreToShoot) return null;
        Point? nearest = null;
        var nearestDistance = double.MaxValue;
        for (var index = 0; index < view.Snakes.Count; index++)
        {
            var threat = view.Snakes[index];
            if (threat.Part != BotSnakePart.Head) continue;
            var distance = Length(Delta(view, threat.At));
            if (distance > ShotRange || distance >= nearestDistance) continue;
            var angle = AngleTo(view, threat.At);
            if (Math.Abs(Normalize(angle - view.Heading)) > AimCone || FirstReached(view, angle) != BotSnakePart.Head) continue;
            nearest = threat.At;
            nearestDistance = distance;
        }
        return nearest;
    }

    /// <summary>
    /// The part of another snake a shot fired along <paramref name="angle"/> would reach first, in range: a head, a body, or none. Where a
    /// head is going is not there yet and stops no shot.
    /// </summary>
    private static BotSnakePart? FirstReached(BotView view, double angle)
    {
        BotSnakePart? first = null;
        var nearest = double.MaxValue;
        for (var index = 0; index < view.Snakes.Count; index++)
        {
            var threat = view.Snakes[index];
            if (threat.Part == BotSnakePart.Way) continue;
            var (along, across) = Along(view, threat.At, angle);
            if (along <= 0 || along > ShotRange || across > threat.Radius) continue;
            // A head as near as a body wins the tie, as it does for the shot itself.
            if (along > nearest || (along == nearest && threat.Part != BotSnakePart.Head)) continue;
            first = threat.Part;
            nearest = along;
        }
        return first;
    }

    private static BotFood? BestFood(BotView view, BotSkill skill)
    {
        BotFood? best = null;
        var bestWorth = double.NegativeInfinity;
        // The first of the best, as the foods are listed.
        for (var index = 0; index < view.Foods.Count; index++)
        {
            var food = view.Foods[index];
            var distance = Length(Delta(view, food.At));
            if (distance > skill.SenseRadius) continue;
            var worth = food.Value / (distance + FoodDistanceBias);
            if (best is not null && !(worth > bestWorth)) continue;
            best = food;
            bestWorth = worth;
        }
        return best;
    }

    /// <summary>0 when the way is clear as far as the bot sees; else from <see cref="DangerAtSight"/> to 1 the closer the nearest thing in it is.</summary>
    private static double Danger(BotView view, BotSkill skill, double angle)
    {
        var danger = 0.0;
        for (var index = 0; index < view.Snakes.Count; index++) danger = Math.Max(danger, Closeness(view, view.Snakes[index], angle, skill.Lookahead));
        for (var index = 0; index < view.Hazards.Count; index++) danger = Math.Max(danger, Closeness(view, view.Hazards[index], angle, skill.Lookahead));
        return danger;
    }

    private static double Closeness(BotView view, BotThreat threat, double angle, double lookahead)
    {
        var (along, across) = Along(view, threat.At, angle);
        var reach = view.Width * WidthMargin + threat.Radius;
        var sight = lookahead + threat.Radius;
        var blocked = along > 0 && along <= sight && across <= reach;
        return blocked ? DangerAtSight + (1 - DangerAtSight) * (1 - along / sight) : 0;
    }

    private bool IsShotLinedUp(BotView view, BotSkill skill)
        => skill.Aggression > 0
           && view.Score >= _options.MinScoreToShoot
           && AnyAhead(view);

    private static bool AnyAhead(BotView view)
    {
        for (var index = 0; index < view.Snakes.Count; index++)
            if (IsAhead(view, view.Snakes[index], ShotRange)) return true;
        return false;
    }

    private static bool IsAhead(BotView view, BotThreat segment, double range)
    {
        var (along, across) = Along(view, segment.At, view.Heading);
        return along > 0 && along <= range && across <= segment.Radius;
    }

    /// <summary>A bot that likes a chase spends mass to get to a rich food (a prize, what a dead snake left) first.</summary>
    private bool IsWorthBoosting(BotView view, BotSkill skill, BotFood? food)
        => food is { } target
           && target.Value >= RichFoodValue
           && skill.Aggression >= ChaseAggression
           && view.Score >= _options.MinScoreToBoost;

    /// <summary>How far ahead of the head a point is along a heading, and how far to the side.</summary>
    private static (double Along, double Across) Along(BotView view, Point point, double angle)
    {
        var delta = Delta(view, point);
        var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
        return (delta.X * cos + delta.Y * sin, Math.Abs(delta.Y * cos - delta.X * sin));
    }

    private static double AngleTo(BotView view, Point point)
    {
        var delta = Delta(view, point);
        return Math.Atan2(delta.Y, delta.X);
    }

    /// <summary>From the head to a point, the short way round the world.</summary>
    private static Point Delta(BotView view, Point point)
        => new(Wrapped(point.X - view.Head.X, view.RoomWidth), Wrapped(point.Y - view.Head.Y, view.RoomHeight));

    private static double Wrapped(double delta, double size)
    {
        if (size <= 0) return delta;
        var turned = (delta % size + size) % size;
        return turned > size / 2 ? turned - size : turned;
    }

    private static double Length(Point delta) => Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);

    private static double Normalize(double angle) => Math.Atan2(Math.Sin(angle), Math.Cos(angle));
}
