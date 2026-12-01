using static Domain.Game.Rules.BotGeometry;

namespace Domain.Game.Rules;

/// <summary>
/// A bot's personality, drawn once when it is born: how good it is, and its taste. Bots differ, so some are easy to trap and some are not,
/// and no two play alike.
/// </summary>
/// <param name="Lookahead">How far ahead it sees what is in its way, in world units.</param>
/// <param name="SenseRadius">How far it sees food and the other snakes' heads.</param>
/// <param name="Aggression">How bold it is: 0 never shoots or chases, 1 does whenever it can.</param>
/// <param name="ReactionMilliseconds">How long it takes to act on what it sees, and between two of its thoughts, on average.</param>
/// <param name="Aim">How well it aims, 0 to 1: how close to right it leads a moving target, and how small the error of its hand.</param>
/// <param name="Greed">How much it cares for food and prizes, 0 to 1. A taste, not a skill.</param>
/// <param name="Composure">How steady it is, 0 to 1: how little its hand shakes when it steers, and how seldom it slips.</param>
public sealed record BotSkill(
    double Lookahead, double SenseRadius, double Aggression, double ReactionMilliseconds, double Aim = 0.5, double Greed = 0.5, double Composure = 0.5)
{
    /// <summary>A personality between the clumsiest and the sharpest, from a number in [0, 1) for each trait.</summary>
    public static BotSkill From(double sight, double aggression, double reaction, double aim = 0.5, double greed = 0.5, double composure = 0.5)
        => new(Lookahead: 140 + 160 * sight, SenseRadius: 350 + 450 * sight, Aggression: aggression, ReactionMilliseconds: 110 + 240 * reaction,
            Aim: aim, Greed: greed, Composure: composure);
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

/// <summary>
/// Another snake as a bot sees it: what a person sees of it on the screen, and no more (no perks, no cooldowns).
/// </summary>
/// <param name="Id">Which snake it is, so a bot can follow it from one thought to the next.</param>
/// <param name="Boosting">Whether it is going fast: a person sees it.</param>
/// <param name="Shielded">Whether nothing can hurt it now: a person sees the blinking ring.</param>
public readonly record struct BotRival(Guid Id, Point Head, double Heading, long Score, double Width, bool Boosting = false, bool Shielded = false);

/// <summary>What a bot sees when it decides.</summary>
/// <param name="Snakes">The segments of the other snakes, their heads marked, and where their heads are going: in the way, and what a shot is aimed at.</param>
/// <param name="Hazards">Mines, shots, strikes, the boss: in the way only.</param>
public sealed record BotView(
    Point Head, double Heading, long Score, double Width, double RoomWidth, double RoomHeight,
    IReadOnlyList<BotFood> Foods, IReadOnlyList<BotThreat> Snakes, IReadOnlyList<BotThreat> Hazards, BotZone? Zone = null)
{
    /// <summary>The moment it sees this.</summary>
    public DateTimeOffset Now { get; init; }

    /// <summary>The heads of the other snakes it sees, whole: where each goes, how big it is.</summary>
    public IReadOnlyList<BotRival> Rivals { get; init; } = [];

    /// <summary>How far its shots fly in this room (docs/GAME_DESIGN.md, Range).</summary>
    public double ShotRange { get; init; } = 900;

    /// <summary>How fast a snake goes, in world units a second.</summary>
    public double Speed { get; init; } = 225;

    /// <summary>How fast a shot flies, in world units a second.</summary>
    public double ShotSpeed { get; init; } = 450;

    /// <summary>Whether it is boosting itself, and so going 1.8 times as fast.</summary>
    public bool Boosting { get; init; }
}

/// <summary>What a bot does until it decides again.</summary>
/// <param name="Angle">The heading it steers to.</param>
/// <param name="ShotLinedUp">As far as the bot can tell, another snake is straight ahead, in range, and it has the mass to shoot.</param>
/// <param name="HeadLinedUp">
/// What a shot straight ahead would reach first is the head of another snake: a hit there takes about three times what one on the body
/// does, so the bot is keener to shoot.
/// </param>
/// <param name="Shoot">Whether it fires: it does now and then when a shot is lined up, more readily the bolder it is.</param>
public readonly record struct BotDecision(double Angle, bool Boost, bool ShotLinedUp, bool HeadLinedUp = false, bool Shoot = false);

/// <summary>What a bot keeps from one thought to the next.</summary>
/// <param name="Wander">Where it heads when nothing attracts it: it drifts a little at each thought.</param>
/// <param name="Aimed">The snake it aimed at last, if any.</param>
/// <param name="AimedHeading">Where that snake was going then, to tell how fast it turns.</param>
/// <param name="AimedAt">When it aimed at it.</param>
public readonly record struct BotMemory(double Wander, Guid Aimed = default, double AimedHeading = 0, DateTimeOffset AimedAt = default)
{
    /// <summary>The mind of a bot just born, heading where it was born heading.</summary>
    public static BotMemory Fresh(double heading) => new(heading);
}

/// <summary>A thought of a bot: what it does, what it keeps in mind, how long until it acts on it and until it thinks again.</summary>
public readonly record struct BotThought(BotDecision Decision, BotMemory Memory, TimeSpan ReactAfter, TimeSpan ThinkAgainAfter);

/// <summary>
/// Decides what a bot snake does, from what it sees and what it keeps in mind, as a person would and with a person's faults. It goes for the
/// food that is worth most for the way, turns away from what is in its path (other snakes kill, mines and shots hurt), stays in the safe zone,
/// and shoots now and then when a shot is lined up. A bot that likes a fight turns to the head of another snake that its body does not cover,
/// near the way it goes, and leads it as well as its aim lets it (<see cref="BotAim"/>): a hit on the head pays three times one on the body.
/// It is no machine: it acts a reaction time after it sees, which varies, its hand shakes as much as its composure lets it, and now and then
/// it slips (overshoots a turn, acts late). Pure: the random numbers are the bot's own, passed in, so the same view, mind and seed give the
/// same thought. Distances are the short way round the world, which wraps.
/// </summary>
public sealed class BotBrain
{
    /// <summary>Ways it considers besides the one it wants, as turns from its heading, in degrees.</summary>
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
    /// <summary>The farthest a bot shoots from when its shots fly farther: a person does not fire at what is half a screen away.</summary>
    private const double ShotDistance = 420;
    private const double RichFoodValue = 5;
    private const double ChaseAggression = 0.5;
    /// <summary>How far to either side of its heading a bot looks for a head to turn to, in radians (30 degrees).</summary>
    private const double AimCone = Math.PI / 6;
    /// <summary>How much faster a boosting snake goes.</summary>
    private const double BoostFactor = 1.8;
    /// <summary>How much the way a bot wanders drifts at each thought, either way, in radians.</summary>
    private const double WanderTurn = 0.3;
    /// <summary>How much of the width of a head a bot lets its aim be off by before it holds fire.</summary>
    private const double AimTolerance = 0.75;
    /// <summary>
    /// How much quicker a bot is, to act and to look again, while something is in the way it goes: startled, a person acts sooner than when
    /// it chooses where to go.
    /// </summary>
    private const double AlarmShare = 0.6;
    /// <summary>The share of <see cref="BotOptions.SlipChance"/> the most composed bot keeps.</summary>
    private const double SteadiestSlipShare = 0.15;
    private static readonly double OvershootLeast = Radians(15);
    private static readonly double OvershootMost = Radians(40);

    private readonly BotOptions _options;
    private readonly BotAim _aim;

    public BotBrain(BotOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.EnsureValid();
        _options = options;
        _aim = new BotAim(options);
    }

    public BotThought Think(BotView view, BotSkill skill, BotMemory memory, ref BotDice dice)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(skill);

        var wander = Normalize(memory.Wander + dice.Between(-WanderTurn, WanderTurn));
        var food = BestFood(view, skill);
        var aimed = RivalToAim(view, skill);
        double? aim = aimed is { } rival ? _aim.AngleAt(view, rival, TurnRateOf(view, rival, memory), skill, ref dice) : null;
        var steered = Steer(view, skill, WantedAngle(view, food, aim, wander));
        var (angle, late) = Unsteady(view, skill, steered, ref dice);
        var boost = IsWorthBoosting(view, skill, food) && Danger(view, skill, angle) == 0;
        var (linedUp, head) = aimed is { } target && IsAimedAt(view, target, aim!.Value) ? (true, true) : LinedUp(view, skill, ref dice);
        var shoot = linedUp && dice.Chance(ShotChanceOf(skill, head));
        var alarm = Danger(view, skill, view.Heading) > 0 ? AlarmShare : 1;
        var react = alarm * Spread(skill, ref dice) + (late ? skill.ReactionMilliseconds * dice.Between(0.5, 1.2) : 0);
        var again = alarm * Spread(skill, ref dice);
        var kept = aimed is { } seen ? new BotMemory(wander, seen.Id, seen.Heading, view.Now) : new BotMemory(wander);
        return new BotThought(
            new BotDecision(Normalize(angle), boost, linedUp, head, shoot), kept, TimeSpan.FromMilliseconds(react), TimeSpan.FromMilliseconds(again));
    }

    /// <summary>The reaction time of the bot, varied either way by <see cref="BotOptions.ReactionSpread"/>.</summary>
    private double Spread(BotSkill skill, ref BotDice dice)
        => Math.Max(1, skill.ReactionMilliseconds * (1 + _options.ReactionSpread * (2 * dice.Next() - 1)));

    /// <summary>How fast the snake it aims at turns, as it saw it between its last thought and this one; 0 for a snake it did not aim at then.</summary>
    private static double TurnRateOf(BotView view, BotRival rival, BotMemory memory)
    {
        if (memory.Aimed != rival.Id) return 0;
        var seconds = (view.Now - memory.AimedAt).TotalSeconds;
        return seconds is > 0 and <= 2 ? Normalize(rival.Heading - memory.AimedHeading) / seconds : 0;
    }

    /// <summary>
    /// The hand of the bot: it shakes as much as its composure lets it, and now and then it slips, overshooting a turn (never into more
    /// danger than the turn it meant) or acting a beat late.
    /// </summary>
    private (double Angle, bool Late) Unsteady(BotView view, BotSkill skill, double angle, ref BotDice dice)
    {
        var steadiness = Math.Clamp(skill.Composure, 0, 1);
        var shaken = angle + dice.Bell() * Radians(_options.SteeringNoiseDegrees) * (1 - steadiness);
        if (!dice.Chance(_options.SlipChance * (1 - (1 - SteadiestSlipShare) * steadiness))) return (shaken, false);
        if (dice.Next() < 0.5) return (shaken, true);
        var turn = Normalize(shaken - view.Heading);
        if (Math.Abs(turn) < OvershootLeast) return (shaken, false);
        var overshot = shaken + Math.Sign(turn) * dice.Between(OvershootLeast, OvershootMost);
        return (Danger(view, skill, overshot) <= Danger(view, skill, shaken) ? overshot : shaken, false);
    }

    /// <summary>The way it wants, unless something is in it; then the way nearest to it that is clear, or the least blocked one.</summary>
    private static double Steer(BotView view, BotSkill skill, double wanted)
    {
        if (Danger(view, skill, wanted) == 0) return wanted;
        var best = wanted;
        var bestAppeal = Appeal(view, skill, wanted, wanted);
        foreach (var turn in TurnsInDegrees)
        {
            var candidate = view.Heading + Radians(turn);
            var appeal = Appeal(view, skill, candidate, wanted);
            if (!(appeal > bestAppeal)) continue;
            best = candidate;
            bestAppeal = appeal;
        }
        return best;
    }

    private static double Appeal(BotView view, BotSkill skill, double candidate, double wanted)
        => Math.Cos(candidate - wanted)
           - DangerWeight * Danger(view, skill, candidate)
           - TurnCostPerRadian * Math.Abs(Normalize(candidate - view.Heading));

    /// <summary>The zone first when the bot is near its edge or out, then a head to shoot, then food, then wherever it was wandering.</summary>
    private static double WantedAngle(BotView view, BotFood? food, double? aim, double wander)
    {
        if (view.Zone is { } zone && Distance(view, zone.Middle) > zone.Radius * ZoneEdgeShare)
            return AngleTo(view, zone.Middle);
        if (aim is { } toHead) return toHead;
        return food is { } target ? AngleTo(view, target.At) : wander;
    }

    /// <summary>The farthest the bot shoots from: <see cref="ShotDistance"/>, or less where shots do not fly so far.</summary>
    private static double Reach(BotView view) => Math.Min(ShotDistance, view.ShotRange);

    /// <summary>
    /// For a bot that likes a fight and has the mass to shoot: the nearest head of another snake in range, near the way it goes, that a
    /// shot would reach before any body, and that a shot can hurt; null when there is none.
    /// </summary>
    private BotRival? RivalToAim(BotView view, BotSkill skill)
    {
        if (skill.Aggression < ChaseAggression || view.Score < _options.MinScoreToShoot) return null;
        BotRival? nearest = null;
        var nearestDistance = double.MaxValue;
        var reach = Reach(view);
        for (var index = 0; index < view.Rivals.Count; index++)
        {
            var rival = view.Rivals[index];
            if (rival.Shielded) continue;
            var distance = Distance(view, rival.Head);
            if (distance > reach || distance >= nearestDistance) continue;
            var angle = AngleTo(view, rival.Head);
            if (Math.Abs(Normalize(angle - view.Heading)) > AimCone || FirstReached(view, angle, reach) != BotSnakePart.Head) continue;
            nearest = rival;
            nearestDistance = distance;
        }
        return nearest;
    }

    /// <summary>Whether its heading is as near to where it aims as the width of the head it aims at, from where it is, allows.</summary>
    private static bool IsAimedAt(BotView view, BotRival target, double aim)
        => Math.Abs(Normalize(view.Heading - aim)) <= Math.Atan2(target.Width * AimTolerance, Math.Max(1, Distance(view, target.Head)));

    /// <summary>
    /// Whether, as far as the bot can tell, a shot straight ahead would reach another snake in range, and whether a head first. It judges
    /// its heading with the error of its aim, so now and then it fires at what is not quite in line and holds fire at what is.
    /// </summary>
    private (bool LinedUp, bool Head) LinedUp(BotView view, BotSkill skill, ref BotDice dice)
    {
        if (skill.Aggression <= 0 || view.Score < _options.MinScoreToShoot) return (false, false);
        var perceived = _aim.Perceived(view, skill, ref dice);
        var reach = Reach(view);
        if (!AnyAhead(view, perceived, reach)) return (false, false);
        return (true, FirstReached(view, perceived, reach) == BotSnakePart.Head);
    }

    /// <summary>How likely the bot is to shoot now: its aggression times the shot chance, and as many times more as the options say when a head is lined up.</summary>
    private double ShotChanceOf(BotSkill skill, bool head)
    {
        var chance = skill.Aggression * _options.ShotChance;
        return head ? Math.Min(1, chance * _options.HeadShotEagerness) : chance;
    }

    /// <summary>
    /// The part of another snake a shot fired along <paramref name="angle"/> would reach first, in range: a head, a body, or none. Where a
    /// head is going is not there yet and stops no shot.
    /// </summary>
    private static BotSnakePart? FirstReached(BotView view, double angle, double range)
    {
        BotSnakePart? first = null;
        var nearest = double.MaxValue;
        for (var index = 0; index < view.Snakes.Count; index++)
        {
            var threat = view.Snakes[index];
            if (threat.Part == BotSnakePart.Way) continue;
            var (along, across) = Along(view, threat.At, angle);
            if (along <= 0 || along > range || across > threat.Radius) continue;
            // A head as near as a body wins the tie, as it does for the shot itself.
            if (along > nearest || (along == nearest && threat.Part != BotSnakePart.Head)) continue;
            first = threat.Part;
            nearest = along;
        }
        return first;
    }

    private static bool AnyAhead(BotView view, double angle, double range)
    {
        for (var index = 0; index < view.Snakes.Count; index++)
        {
            var (along, across) = Along(view, view.Snakes[index].At, angle);
            if (along > 0 && along <= range && across <= view.Snakes[index].Radius) return true;
        }
        return false;
    }

    private static BotFood? BestFood(BotView view, BotSkill skill)
    {
        BotFood? best = null;
        var bestWorth = double.NegativeInfinity;
        // The first of the best, as the foods are listed.
        for (var index = 0; index < view.Foods.Count; index++)
        {
            var food = view.Foods[index];
            var distance = Distance(view, food.At);
            if (distance > skill.SenseRadius) continue;
            var worth = food.Value / (distance + FoodDistanceBias);
            if (best is not null && !(worth > bestWorth)) continue;
            best = food;
            bestWorth = worth;
        }
        return best;
    }

    /// <summary>
    /// 0 when the way is clear as far as the bot looks; else from <see cref="DangerAtSight"/> to 1 the closer the nearest thing in it is. It
    /// looks as far ahead as it sees, and as far again as it goes before it can react (farther when it boosts): a person who knows it is
    /// slow keeps its distance.
    /// </summary>
    private static double Danger(BotView view, BotSkill skill, double angle)
    {
        var danger = 0.0;
        var lookahead = skill.Lookahead + view.Speed * (view.Boosting ? BoostFactor : 1) * skill.ReactionMilliseconds / 1000;
        for (var index = 0; index < view.Snakes.Count; index++) danger = Math.Max(danger, Closeness(view, view.Snakes[index], angle, lookahead));
        for (var index = 0; index < view.Hazards.Count; index++) danger = Math.Max(danger, Closeness(view, view.Hazards[index], angle, lookahead));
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

    /// <summary>A bot that likes a chase spends mass to get to a rich food (a prize, what a dead snake left) first.</summary>
    private bool IsWorthBoosting(BotView view, BotSkill skill, BotFood? food)
        => food is { } target
           && target.Value >= RichFoodValue
           && skill.Aggression >= ChaseAggression
           && view.Score >= _options.MinScoreToBoost;
}
