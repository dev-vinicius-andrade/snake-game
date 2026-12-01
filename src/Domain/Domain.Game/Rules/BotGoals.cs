using static Domain.Game.Rules.BotGeometry;

namespace Domain.Game.Rules;

/// <summary>What a bot is set on doing for a while.</summary>
public enum BotGoalKind
{
    /// <summary>Nothing in particular: it goes where it was wandering.</summary>
    Wander,
    /// <summary>Eat a pile of food: a thick patch, or what a dead snake left.</summary>
    Feed,
    /// <summary>Kill a snake it chose: one it can take on that is worth the food it drops, or the wanted one.</summary>
    Hunt,
    /// <summary>Get away from a snake that is too big for it and coming, or that is hurting it.</summary>
    Flee,
    /// <summary>Take the prize every player's compass points at.</summary>
    Prize,
    /// <summary>Go to the vault, to shoot it open for its pot and its prize.</summary>
    Vault,
    /// <summary>Go to the turret, to bring it down.</summary>
    Turret,
    /// <summary>Get inside the safe zone.</summary>
    Zone,
    /// <summary>Get out of a spot a strike is marked on, before it falls.</summary>
    Escape,
    /// <summary>Just born, and safe for a moment: get to open ground rather than fight.</summary>
    Shelter
}

/// <summary>A goal of a bot: what, where, until when, and for a hunt or a flight, which snake.</summary>
/// <param name="Target">Where it is going, or for a flight, where the snake it flees is.</param>
/// <param name="Until">When it drops the goal, done or not.</param>
/// <param name="Rival">The snake it hunts or flees.</param>
/// <param name="Bias">
/// How far off straight a flight goes, in radians, or which way (-1 or 1) a bot circles an objective or breaks off from the snake it hunts:
/// two bots do not do it alike.
/// </param>
public readonly record struct BotGoal(BotGoalKind Kind, Point Target, DateTimeOffset Until, Guid Rival = default, double Bias = 0);

/// <summary>
/// Chooses what a bot is set on, as a person would: it keeps a goal for some seconds instead of deciding from nothing at every thought, and
/// drops it when it is done, when it is hopeless, when its time is up, or when something more urgent comes up; staying alive comes first
/// (just born, it gets to open ground; then out of a strike about to fall, into the zone in time, away from a snake to flee). Among the goals it could take, it draws one, the likelier the better it suits its personality and what it
/// sees, so two bots in the same spot do not do the same; now and then it looks again at what else it could do. Pure: the random numbers
/// are the bot's own, passed in.
/// </summary>
public sealed class BotGoals
{
    /// <summary>The side of a patch of food a bot weighs as one pile, in world units.</summary>
    private const double PatchSide = 160;
    /// <summary>Patches across what a bot can sense: enough for the widest sense (800 each way).</summary>
    private const int Patches = 11;
    /// <summary>How close to the middle of the pile a food must lie to be part of it.</summary>
    private const double PileReach = 200;
    /// <summary>How much less a pile is worth for every this many world units it is away.</summary>
    private const double PileDistanceScale = 400;
    /// <summary>The least mass a snake must have to be worth hunting: one with less drops next to nothing (a newcomer).</summary>
    private const long LeastPrey = 10;
    /// <summary>How likely a bot is, at a thought, to look again at what else it could do.</summary>
    private const double ReconsiderChance = 0.06;
    /// <summary>How much more a bot likes the goal it already has than a new one as good: it does not change its mind on a whim.</summary>
    private const double Stickiness = 2;
    private const double WanderWeight = 0.15;
    /// <summary>How near a bigger snake must come before a bot flees it.</summary>
    private const double FleeReach = 260;
    /// <summary>How directly another snake must head at a bot to be coming for it, in radians (45 degrees).</summary>
    private const double ComingCone = Math.PI / 4;
    /// <summary>How directly another snake must point at a bot that is being hurt to be the one shooting it, in radians (25 degrees).</summary>
    private const double ShootingCone = Math.PI * 25 / 180;
    /// <summary>How long after a hit a bot still knows it is being hurt.</summary>
    private static readonly TimeSpan HurtFor = TimeSpan.FromSeconds(1.5);
    /// <summary>The share of its radius a zone a bot is in is safe to roam: near the edge it heads for the middle.</summary>
    private const double ZoneEdgeShare = 0.85;
    /// <summary>How deep into a zone that closes a bot goes before it is done going in, as a share of its radius now.</summary>
    private const double ZoneDepth = 0.75;
    /// <summary>
    /// How near the circle marked for a zone announced the most careful bot draws, and the greediest, beyond its edge; and how much farther
    /// out a bot may be before it sets out, so it does not set out and stop at every thought.
    /// </summary>
    private const double ApproachLeast = 150;
    private const double ApproachMost = 500;
    private const double ApproachSlack = 200;
    /// <summary>How far from the middle of the circle a zone closes to a bot picks its spot, as a share of its radius.</summary>
    private const double ZoneSpread = 0.4;
    /// <summary>The seconds a bot keeps to spare before the edge of a closing zone reaches it.</summary>
    private const double ZoneSpare = 2;
    /// <summary>How near the middle of a pile the head of another snake must be to make it crowded.</summary>
    private const double PileCrowdReach = 250;
    private const double FarFuture = 3600;

    private readonly BotOptions _options;

    public BotGoals(BotOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <summary>The goal the bot has after this thought: the one it had, or a more urgent one, or a new one drawn.</summary>
    public BotGoal Next(BotView view, BotSkill skill, BotMemory memory, ref BotDice dice)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(skill);
        if (view.BornSeconds > 0) return new BotGoal(BotGoalKind.Shelter, view.Head, view.Now.AddSeconds(view.BornSeconds));
        if (StrikeOver(view) is { } strike) return new BotGoal(BotGoalKind.Escape, strike.At, view.Now.AddSeconds(strike.SecondsLeft + 0.3));
        if (ZoneCalls(view, skill, memory.Goal))
            return memory.Goal.Kind == BotGoalKind.Zone ? memory.Goal : IntoZone(view, ref dice);
        if (Threat(view, skill, memory) is { } threat)
            return memory.Goal.Kind == BotGoalKind.Flee && memory.Goal.Rival == threat.Id && memory.Goal.Until > view.Now
                ? memory.Goal with { Target = threat.Head }
                : new BotGoal(BotGoalKind.Flee, threat.Head, view.Now.AddSeconds(dice.Between(1.5, 3) * (1.5 - 0.5 * skill.Aggression)), threat.Id,
                    dice.Between(-0.6, 0.6));
        var kept = IsOn(view, skill, memory.Goal) ? Refreshed(view, memory.Goal) : (BotGoal?)null;
        if (kept is { } going && !dice.Chance(ReconsiderChance)) return going;
        return Choose(view, skill, kept, ref dice);
    }

    /// <summary>
    /// Whether the bot must get into the zone now, as a person who has seen one close does: it stays near the edge, inside, rather than
    /// pile on the middle with everyone. Announced (nobody pays yet, the room is still all safe): it draws near the circle marked, to within
    /// <see cref="ApproachLeast"/> to <see cref="ApproachMost"/> of its edge (the greedier, the farther it stays out), and goes on with what
    /// it does there. Closing: when it is near the edge, or when the edge, at the speed it closes, will reach it before it can get inside the
    /// circle it closes to, with 2 s to spare; then until it is 75% of the way in. Held: near the edge.
    /// </summary>
    private static bool ZoneCalls(BotView view, BotSkill skill, BotGoal goal)
    {
        if (view.Zone is not { } zone) return false;
        var distance = Distance(view, zone.Middle);
        var going = goal.Kind == BotGoalKind.Zone;
        if (zone.Announced)
        {
            var near = zone.Final + ApproachLeast + (ApproachMost - ApproachLeast) * Math.Clamp(skill.Greed, 0, 1);
            return distance > (going ? near : near + ApproachSlack);
        }
        if (going) return distance > zone.Radius * ZoneDepth;
        var timeIn = Math.Max(0, distance - zone.Final * ZoneDepth) / Math.Max(1, view.Speed);
        return distance > zone.Radius * ZoneEdgeShare || (distance > zone.Final && zone.EdgeSeconds(distance) < timeIn + ZoneSpare);
    }

    /// <summary>On its way into the zone, to a spot of its own well inside the circle it closes to, so the bots do not all pile on its middle.</summary>
    private static BotGoal IntoZone(BotView view, ref BotDice dice)
    {
        var zone = view.Zone!.Value;
        var (angle, reach) = (dice.Next() * 2 * Math.PI, Math.Sqrt(dice.Next()) * zone.Final * ZoneSpread);
        var spot = new Point(zone.Middle.X + Math.Cos(angle) * reach, zone.Middle.Y + Math.Sin(angle) * reach);
        return new BotGoal(BotGoalKind.Zone, spot, view.Now.AddSeconds(FarFuture));
    }

    /// <summary>The strike marked over its head that falls soonest, if any: the head is within its reach, the width of its own head to spare.</summary>
    private static BotStrike? StrikeOver(BotView view)
    {
        BotStrike? soonest = null;
        for (var index = 0; index < view.Strikes.Count; index++)
        {
            var strike = view.Strikes[index];
            if (Distance(view, strike.At) > strike.Radius + view.Width) continue;
            if (soonest is { } found && found.SecondsLeft <= strike.SecondsLeft) continue;
            soonest = strike;
        }
        return soonest;
    }

    /// <summary>
    /// The snake to flee, if any: the nearest one that is coming at it and much bigger than it (the bolder the bot, the bigger it must be),
    /// or one pointing at it while it is being hurt.
    /// </summary>
    private static BotRival? Threat(BotView view, BotSkill skill, BotMemory memory)
    {
        var hurt = view.Now - memory.HurtAt < HurtFor;
        var outsize = 1.2 + 1.3 * Math.Clamp(skill.Aggression, 0, 1);
        BotRival? nearest = null;
        var nearestDistance = double.MaxValue;
        for (var index = 0; index < view.Rivals.Count; index++)
        {
            var rival = view.Rivals[index];
            var delta = Delta(view, rival.Head);
            var distance = Length(delta);
            if (distance >= nearestDistance) continue;
            var toBot = Math.Atan2(-delta.Y, -delta.X);
            var off = Math.Abs(Normalize(rival.Heading - toBot));
            var bigAndComing = distance <= FleeReach + rival.Width && off <= ComingCone && rival.Score >= view.Score * outsize + 10;
            var shootingIt = hurt && distance <= view.ShotRange && off <= ShootingCone && rival.Score >= view.Score * 0.8;
            if (!bigAndComing && !shootingIt) continue;
            nearest = rival;
            nearestDistance = distance;
        }
        return nearest;
    }

    /// <summary>
    /// Whether the goal is still worth going on with: not over, not done, not hopeless, and not where the zone will kill. A flight goes on
    /// for its time while the snake fled is in sight, even once it no longer comes.
    /// </summary>
    private bool IsOn(BotView view, BotSkill skill, BotGoal goal)
    {
        if (goal.Until <= view.Now) return false;
        return goal.Kind switch
        {
            BotGoalKind.Wander => true,
            BotGoalKind.Feed => IsSafe(view, goal.Target) && PileAt(view, goal.Target) >= 1,
            BotGoalKind.Hunt => Find(view, goal.Rival) is { } prey && !prey.Shielded && IsSafe(view, prey.Head)
                                && prey.Score <= view.Score * (1.5 + skill.Aggression) && view.MassToSpend >= _options.MinScoreToShoot,
            BotGoalKind.Prize => view.Prize is { } prize && Length(Delta(prize, goal.Target, view.RoomWidth, view.RoomHeight)) < 60 && IsSafe(view, prize),
            BotGoalKind.Vault => view.Vault is { } vault && IsSafe(view, vault.At) && view.MassToSpend >= _options.MinScoreForObjectives / 2,
            BotGoalKind.Turret => view.Turret is { } turret && IsSafe(view, turret.At) && view.MassToSpend >= _options.MinScoreForObjectives / 2,
            BotGoalKind.Flee => Find(view, goal.Rival) is not null,
            _ => false
        };
    }

    /// <summary>The goal with where its target is now: a snake hunted or fled moves.</summary>
    private static BotGoal Refreshed(BotView view, BotGoal goal) => goal.Kind switch
    {
        BotGoalKind.Hunt or BotGoalKind.Flee when Find(view, goal.Rival) is { } rival => goal with { Target = rival.Head },
        BotGoalKind.Vault when view.Vault is { } vault => goal with { Target = vault.At },
        BotGoalKind.Turret when view.Turret is { } turret => goal with { Target = turret.At },
        _ => goal
    };

    /// <summary>
    /// Draws a goal among the ones the bot could take, each as likely as it suits the bot and what it sees; the one it has counts
    /// <see cref="Stickiness"/> times.
    /// </summary>
    private BotGoal Choose(BotView view, BotSkill skill, BotGoal? kept, ref BotDice dice)
    {
        var draw = new Draw(stackalloc double[6], stackalloc BotGoal[6], kept);
        var greed = Math.Clamp(skill.Greed, 0, 1);
        var boldness = Math.Clamp(skill.Aggression, 0, 1);
        var seconds = _options.GoalSeconds * dice.Between(0.6, 1.4);
        var side = dice.Next() < 0.5 ? -1 : 1;
        if (BestPile(view, skill) is { } pile)
            draw.Offer(new BotGoal(BotGoalKind.Feed, pile.At, view.Now.AddSeconds(seconds)), (0.4 + greed) * Math.Min(1.5, 0.3 + pile.Value / 6.0));
        if (Prey(view, skill) is { } prey)
            draw.Offer(new BotGoal(BotGoalKind.Hunt, prey.Rival.Head, view.Now.AddSeconds(seconds * 1.5), prey.Rival.Id, side), boldness * 1.5 * prey.Worth);
        if (view.Prize is { } prize && IsSafe(view, prize))
            draw.Offer(new BotGoal(BotGoalKind.Prize, prize, view.Now.AddSeconds(seconds * 4)), (0.3 + greed) * 1.4 * Near(view, prize, 1500));
        var objectives = view.MassToSpend >= _options.MinScoreForObjectives;
        if (objectives && view.Vault is { } vault && IsSafe(view, vault.At))
            draw.Offer(new BotGoal(BotGoalKind.Vault, vault.At, view.Now.AddSeconds(seconds * 6), Bias: side),
                (0.3 + 0.5 * (greed + boldness)) * 1.2 * Near(view, vault.At, 2000));
        if (objectives && boldness >= 0.4 && view.Turret is { } turret && IsSafe(view, turret.At))
            draw.Offer(new BotGoal(BotGoalKind.Turret, turret.At, view.Now.AddSeconds(seconds * 4), Bias: side), boldness * Near(view, turret.At, 1500));
        draw.Offer(new BotGoal(BotGoalKind.Wander, view.Head, view.Now.AddSeconds(seconds * 0.5)), WanderWeight);
        return draw.Pick(dice.Next());
    }

    /// <summary>The goals a bot could take, each with how likely it is to be drawn; the one it has counts <see cref="Stickiness"/> times.</summary>
    private ref struct Draw(Span<double> weights, Span<BotGoal> goals, BotGoal? kept)
    {
        private readonly Span<double> _weights = weights;
        private readonly Span<BotGoal> _goals = goals;
        private int _count;

        public void Offer(BotGoal goal, double weight)
        {
            if (!(weight > 0)) return;
            if (kept is { } going && going.Kind == goal.Kind) (goal, weight) = (going, weight * Stickiness);
            (_weights[_count], _goals[_count]) = (weight, goal);
            _count++;
        }

        /// <summary>The goal a number in [0, 1) falls on, each taking as much of the range as its weight.</summary>
        public readonly BotGoal Pick(double roll)
        {
            var total = 0.0;
            for (var index = 0; index < _count; index++) total += _weights[index];
            roll *= total;
            for (var index = 0; index < _count - 1; index++)
            {
                if (roll < _weights[index]) return _goals[index];
                roll -= _weights[index];
            }
            return _goals[_count - 1];
        }
    }

    /// <summary>1 next to the bot, a half at <paramref name="scale"/> away, less the farther.</summary>
    private static double Near(BotView view, Point point, double scale) => 1 / (1 + Distance(view, point) / scale);

    /// <summary>Where the zone, if there is one, lets a bot go: near the circle announced, or well inside the one closing.</summary>
    private static bool IsSafe(BotView view, Point point)
    {
        if (view.Zone is not { } zone) return true;
        var distance = Length(Delta(point, zone.Middle, view.RoomWidth, view.RoomHeight));
        return distance <= (zone.Announced ? zone.Final + ApproachLeast : zone.Radius * ZoneEdgeShare);
    }

    private static int HeadsNear(BotView view, Point point)
    {
        var count = 0;
        for (var index = 0; index < view.Rivals.Count; index++)
            if (Length(Delta(view.Rivals[index].Head, point, view.RoomWidth, view.RoomHeight)) <= PileCrowdReach) count++;
        return count;
    }

    private static BotRival? Find(BotView view, Guid id)
    {
        for (var index = 0; index < view.Rivals.Count; index++)
            if (view.Rivals[index].Id == id) return view.Rivals[index];
        return null;
    }

    /// <summary>The food left near a point: what a pile is worth now.</summary>
    private static double PileAt(BotView view, Point at)
    {
        var value = 0.0;
        for (var index = 0; index < view.Foods.Count; index++)
            if (Length(Delta(view.Foods[index].At, at, view.RoomWidth, view.RoomHeight)) <= PileReach) value += view.Foods[index].Value;
        return value;
    }

    /// <summary>
    /// The pile of food worth the trip most, among what the bot senses: the foods are summed by patches round its head, and the patch with
    /// the most for the way wins (what a dead snake left, a shower, a thick patch), each other head near it halving and thirding what it is
    /// worth (a crowd is where snakes die). Its middle is where the food of the patch lies. Null with no food in sense.
    /// </summary>
    private static (Point At, double Value)? BestPile(BotView view, BotSkill skill)
    {
        Span<double> values = stackalloc double[Patches * Patches];
        Span<double> sumX = stackalloc double[Patches * Patches];
        Span<double> sumY = stackalloc double[Patches * Patches];
        values.Clear();
        sumX.Clear();
        sumY.Clear();
        const double half = Patches / 2.0;
        for (var index = 0; index < view.Foods.Count; index++)
        {
            var food = view.Foods[index];
            var delta = Delta(view, food.At);
            if (Length(delta) > skill.SenseRadius) continue;
            var column = (int)Math.Floor(delta.X / PatchSide + half);
            var row = (int)Math.Floor(delta.Y / PatchSide + half);
            if (column is < 0 or >= Patches || row is < 0 or >= Patches) continue;
            var patch = row * Patches + column;
            values[patch] += food.Value;
            sumX[patch] += food.Value * delta.X;
            sumY[patch] += food.Value * delta.Y;
        }
        var best = -1;
        var bestWorth = 0.0;
        for (var patch = 0; patch < values.Length; patch++)
        {
            if (values[patch] <= 0) continue;
            var middle = new Point(sumX[patch] / values[patch], sumY[patch] / values[patch]);
            var worth = values[patch] / (1 + Length(middle) / PileDistanceScale) / (1 + HeadsNear(view, new Point(view.Head.X + middle.X, view.Head.Y + middle.Y)));
            if (worth <= bestWorth) continue;
            best = patch;
            bestWorth = worth;
        }
        if (best < 0) return null;
        var at = new Point(view.Head.X + sumX[best] / values[best], view.Head.Y + sumY[best] / values[best]);
        return (at, values[best]);
    }

    /// <summary>
    /// The snake most worth hunting, and how much (0 to 2): one the bot can take on (the bolder, the bigger), worth the food it would drop
    /// (none under <see cref="LeastPrey"/> mass: a newcomer drops nothing), the nearer the better, twice as much when it is wanted (a bounty
    /// on it, which everyone sees). None protected, none for a bot without the mass to fight.
    /// </summary>
    private (BotRival Rival, double Worth)? Prey(BotView view, BotSkill skill)
    {
        if (view.MassToSpend < 2 * _options.MinScoreToShoot) return null;
        var most = view.Score * (1.2 + 0.6 * Math.Clamp(skill.Aggression, 0, 1));
        (BotRival Rival, double Worth)? best = null;
        for (var index = 0; index < view.Rivals.Count; index++)
        {
            var rival = view.Rivals[index];
            if (rival.Shielded || rival.Score > most || (rival.Score < LeastPrey && !rival.Wanted) || !IsSafe(view, rival.Head)) continue;
            var worth = Math.Min(1, rival.Score / (double)Math.Max(1, view.Score)) * Near(view, rival.Head, 500) * (rival.Wanted ? 2 : 1);
            if (best is { } found && worth <= found.Worth) continue;
            best = (rival, worth);
        }
        return best;
    }
}
