using Domain.Game.Settings;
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
    /// <summary>
    /// A personality between the clumsiest and the sharpest, from a number in [0, 1) for each trait; how far it sees and how slowly it reacts
    /// between the ends <paramref name="brain"/> gives (<see cref="BotBrainOptions.LookaheadLeast"/>, ...), the defaults when left out.
    /// </summary>
    public static BotSkill From(
        double sight, double aggression, double reaction, double aim = 0.5, double greed = 0.5, double composure = 0.5, BotBrainOptions? brain = null)
    {
        brain ??= BotBrainOptions.Defaults;
        return new(Lookahead: brain.LookaheadLeast + brain.LookaheadMore * sight, SenseRadius: brain.SenseLeast + brain.SenseMore * sight,
            Aggression: aggression, ReactionMilliseconds: brain.ReactionLeastMilliseconds + brain.ReactionMoreMilliseconds * reaction,
            Aim: aim, Greed: greed, Composure: composure);
    }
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

/// <summary>A circle a bot had better stay in, as every player is shown it.</summary>
/// <param name="Radius">How far it reaches now: the whole room while it is only announced.</param>
/// <param name="FinalRadius">How far it will reach once closed: the circle marked on the map; 0 when not told, and then the radius now.</param>
/// <param name="Announced">Whether it is only announced yet (the warning): nobody pays, and the circle it will close to is marked.</param>
/// <param name="SecondsLeft">Seconds until the phase it is in ends, as the banner counts them down.</param>
public readonly record struct BotZone(Point Middle, double Radius, double FinalRadius = 0, bool Announced = false, double SecondsLeft = 0)
{
    /// <summary>How far it will reach once closed.</summary>
    public double Final => FinalRadius > 0 ? FinalRadius : Radius;

    /// <summary>
    /// Seconds until the edge reaches a point this far from the middle, at the speed it closes (what is left of it over the seconds left):
    /// 0 for a point already outside, and never for one inside the circle it closes to, or while it is only announced or holding.
    /// </summary>
    public double EdgeSeconds(double distance)
    {
        if (distance >= Radius) return 0;
        if (Announced || distance <= Final || SecondsLeft <= 0 || Radius <= Final) return double.PositiveInfinity;
        return (Radius - distance) / ((Radius - Final) / SecondsLeft);
    }
}

/// <summary>A spot a strike is marked on, as every player sees it, and the seconds until it falls.</summary>
public readonly record struct BotStrike(Point At, double Radius, double SecondsLeft);

/// <summary>Something that stands still on the map and that every player is pointed to: the vault, the turret.</summary>
public readonly record struct BotTarget(Point At, double Size);

/// <summary>The cooldown perks of a bot that are ready now, as its own HUD shows them, and how far its vacuum reaches.</summary>
public readonly record struct BotKit(bool Shield = false, bool Dash = false, bool Heal = false, bool Vacuum = false, double VacuumReach = 0);

/// <summary>A shot of another snake or of the turret, and the way it flies (a unit vector).</summary>
public readonly record struct BotShot(Point At, double DirectionX, double DirectionY);

/// <summary>
/// Another snake as a bot sees it: what a person sees of it on the screen, and no more (no perks, no cooldowns).
/// </summary>
/// <param name="Id">Which snake it is, so a bot can follow it from one thought to the next.</param>
/// <param name="Boosting">Whether it is going fast: a person sees it.</param>
/// <param name="Shielded">Whether nothing can hurt it now: a person sees the blinking ring.</param>
/// <param name="Wanted">Whether a bounty is on it: everyone sees the mark over its head.</param>
public readonly record struct BotRival(
    Guid Id, Point Head, double Heading, long Score, double Width, bool Boosting = false, bool Shielded = false, bool Wanted = false);

/// <summary>What a bot sees when it decides.</summary>
/// <param name="Snakes">The segments of the other snakes, their heads marked, and where their heads are going: in the way, and what a shot is aimed at.</param>
/// <param name="Hazards">Mines, shots, strikes: in the way only.</param>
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

    /// <summary>Whether it is boosting itself, and so going <see cref="BoostSpeed"/> times as fast.</summary>
    public bool Boosting { get; init; }

    /// <summary>How many times faster a boosting snake goes (<see cref="SnakeRulesOptions.BoostSpeedMultiplier"/> in force).</summary>
    public double BoostSpeed { get; init; } = 1.8;

    /// <summary>How many times faster than a snake's speed a dash of its own makes it go now; 1 while none is on.</summary>
    public double DashFactor { get; init; } = 1;

    /// <summary>The nearest prize, wherever it is: every player's compass points at it.</summary>
    public Point? Prize { get; init; }

    /// <summary>The vault, wherever it is: every player's banner points at it.</summary>
    public BotTarget? Vault { get; init; }

    /// <summary>The turret, wherever it is: every player's banner points at it. Touching it is safe; its shots are not.</summary>
    public BotTarget? Turret { get; init; }

    /// <summary>Its own cooldown perks that are ready.</summary>
    public BotKit Kit { get; init; }

    /// <summary>The shots of others near it, and where they fly.</summary>
    public IReadOnlyList<BotShot> Shots { get; init; } = [];

    /// <summary>Whether a sugar rush is on: boosting costs nothing (everyone sees the banner).</summary>
    public bool SugarRush { get; init; }

    /// <summary>The strikes marked near it, and when each falls.</summary>
    public IReadOnlyList<BotStrike> Strikes { get; init; } = [];

    /// <summary>Seconds left of the protection it was born with (its ring blinks); 0 once it is gone.</summary>
    public double BornSeconds { get; init; }

    /// <summary>
    /// What one pull of its trigger costs it now, in mass: every shot of its volleys at the price its mass sets
    /// (<see cref="ShotCostRules"/>), as it works out from its own mass and perks. 1 for a snake of a shot a pull and little mass.
    /// </summary>
    public long ShotCost { get; init; } = 1;

    /// <summary>
    /// Its mass, less what a pull of its trigger costs beyond the one mass the thresholds of <see cref="BotOptions"/> (<c>MinScoreToShoot</c>
    /// and the like) were set for: the mass it weighs against them, so a bot whose shots are dear keeps more and does not shoot itself thin.
    /// </summary>
    public long MassToSpend => Score - Math.Max(0, ShotCost - 1);
}

/// <summary>What a bot does until it decides again.</summary>
/// <param name="Angle">The heading it steers to.</param>
/// <param name="ShotLinedUp">As far as the bot can tell, another snake is straight ahead, in range, and it has the mass to shoot.</param>
/// <param name="HeadLinedUp">
/// What a shot straight ahead would reach first is the head of another snake: a hit there takes about three times what one on the body
/// does, so the bot is keener to shoot.
/// </param>
/// <param name="Shoot">Whether it fires: it does now and then when a shot is lined up, more readily the bolder it is.</param>
/// <param name="UseAbility">Whether it presses the key of its cooldown perks: it uses every one that is ready, as a person's press does.</param>
public readonly record struct BotDecision(double Angle, bool Boost, bool ShotLinedUp, bool HeadLinedUp = false, bool Shoot = false, bool UseAbility = false);

/// <summary>What a bot keeps from one thought to the next.</summary>
/// <param name="Wander">Where it heads when nothing attracts it: it drifts a little at each thought.</param>
/// <param name="Aimed">The snake it aimed at last, if any.</param>
/// <param name="AimedHeading">Where that snake was going then, to tell how fast it turns.</param>
/// <param name="AimedAt">When it aimed at it.</param>
/// <param name="Goal">What it is set on doing for a while (<see cref="BotGoals"/>).</param>
/// <param name="LastScore">Its mass at its last thought, to tell that it is being hurt.</param>
/// <param name="HurtAt">When it last lost mass to a hit, as it felt it.</param>
public readonly record struct BotMemory(
    double Wander, Guid Aimed = default, double AimedHeading = 0, DateTimeOffset AimedAt = default,
    BotGoal Goal = default, long LastScore = 0, DateTimeOffset HurtAt = default)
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
    private readonly LiveSettings<BotOptions> _options;
    private readonly LiveSettings<BotBrainOptions> _brain;
    private volatile Engine _engine;

    /// <param name="options">The bot settings in force (<c>bots.*</c>), read at each thought.</param>
    /// <param name="brain">The constants of the brain in force (<c>botBrain.*</c>), read at each thought; the defaults when left out.</param>
    public BotBrain(LiveSettings<BotOptions> options, LiveSettings<BotBrainOptions>? brain = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _brain = brain ?? new LiveSettings<BotBrainOptions>(BotBrainOptions.Defaults);
        _engine = new Engine(options.Current, _brain.Current);
    }

    /// <summary>What a bot does now, with the settings in force: a change counts from its next thought.</summary>
    public BotThought Think(BotView view, BotSkill skill, BotMemory memory, ref BotDice dice)
    {
        var (options, brain) = (_options.Current, _brain.Current);
        var engine = _engine;
        // Settings change seldom: the engine of the ones in force is made once and kept.
        if (!ReferenceEquals(engine.Options, options) || !ReferenceEquals(engine.Brain, brain)) _engine = engine = new Engine(options, brain);
        return engine.Think(view, skill, memory, ref dice);
    }

    /// <summary>
    /// The brain with one set of settings: immutable, so the room loops of every thread share it. A change of the settings makes a new one.
    /// </summary>
    private sealed class Engine
    {
        /// <summary>Ways it considers besides the one it wants, as turns from its heading, in degrees: the candidates of the search, not a rule.</summary>
        private static readonly double[] TurnsInDegrees = [0, 25, -25, 50, -50, 80, -80, 120, -120, 160, -160];

        private readonly BotOptions _options;
        private readonly BotBrainOptions _t;
        private readonly BotAim _aim;
        private readonly BotGoals _goals;
        private readonly double _overshootLeast;
        private readonly double _overshootMost;
        private readonly double _aimCone;
        private readonly double _breakOffTurn;
        private readonly double _sweepTurn;
        private readonly double _circleTurn;
        private readonly TimeSpan _healAfterHurt;

        public Engine(BotOptions options, BotBrainOptions brain)
        {
            _options = options;
            _t = brain;
            _aim = new BotAim(options, brain);
            _goals = new BotGoals(options, brain);
            _overshootLeast = Radians(brain.OvershootLeastDegrees);
            _overshootMost = Radians(brain.OvershootMostDegrees);
            _aimCone = BotBrainOptions.Angle(brain.AimConeDegrees);
            _breakOffTurn = BotBrainOptions.Angle(brain.BreakOffTurnDegrees);
            _sweepTurn = BotBrainOptions.Angle(brain.SweepTurnDegrees);
            _circleTurn = BotBrainOptions.Angle(brain.CircleTurnDegrees);
            _healAfterHurt = TimeSpan.FromSeconds(brain.HealAfterHurtSeconds);
        }

        public BotOptions Options => _options;
        public BotBrainOptions Brain => _t;

        public BotThought Think(BotView view, BotSkill skill, BotMemory memory, ref BotDice dice)
        {
            ArgumentNullException.ThrowIfNull(view);
            ArgumentNullException.ThrowIfNull(skill);

            var felt = memory with { HurtAt = memory.LastScore - view.Score >= _t.HurtMass ? view.Now : memory.HurtAt };
            var goal = _goals.Next(view, skill, felt, ref dice);
            var wander = Normalize(memory.Wander + dice.Between(-_t.WanderTurnRadians, _t.WanderTurnRadians));
            var food = FoodFor(view, skill, goal);
            var aimed = goal.Kind == BotGoalKind.Shelter ? null : RivalFor(view, skill, goal);
            double? aim = aimed is { } rival ? _aim.AngleAt(view, rival, TurnRateOf(view, rival, memory), skill, ref dice) : null;
            var objective = ObjectiveOf(view, goal);
            double? objectiveAim = objective is { } shotAt && Distance(view, shotAt.At) <= Reach(view) ? _aim.AngleAt(view, shotAt.At, skill, ref dice) : null;
            var steered = Steer(view, skill, WantedAngle(view, skill, goal, food, aim ?? objectiveAim, wander));
            var (angle, late) = Unsteady(view, skill, steered, ref dice);
            var boost = Boosts(view, skill, goal, food) && (view.Score >= _options.MinScoreToBoost || view.SugarRush) && Danger(view, skill, angle, boosting: true) == 0;
            var (linedUp, head) = aimed is { } target && IsAimedAt(view, target, aim!.Value) && CanShoot(view, skill)
                ? (true, true)
                : LinedUp(view, skill, ref dice);
            var shoot = linedUp && goal.Kind != BotGoalKind.Shelter && (head || view.MassToSpend >= 2 * _options.MinScoreToShoot)
                        && dice.Chance(ShotChanceOf(skill, head) * (goal.Kind == BotGoalKind.Hunt && aimed is not null ? _t.HuntFocus : 1));
            if (!shoot && objective is { } shotTarget && objectiveAim is { } onIt && IsAimedAt(view, shotTarget, onIt)
                && skill.Aggression > 0 && view.MassToSpend >= _options.MinScoreForObjectives / 2)
                (linedUp, shoot) = (true, dice.Chance(_options.ObjectiveShotChance));
            var ability = UsesAbility(view, goal, felt, ref dice);
            var alarm = Danger(view, skill, view.Heading) > 0 ? _t.AlarmShare : 1;
            var react = alarm * Spread(skill, ref dice) + (late ? skill.ReactionMilliseconds * dice.Between(_t.LateLeastShare, _t.LateMostShare) : 0);
            var again = alarm * Spread(skill, ref dice);
            var kept = felt with
            {
                Wander = wander, Goal = goal, LastScore = view.Score,
                Aimed = aimed?.Id ?? default, AimedHeading = aimed?.Heading ?? 0, AimedAt = aimed is null ? default : view.Now
            };
            return new BotThought(
                new BotDecision(Normalize(angle), boost, linedUp, head, shoot, ability), kept, TimeSpan.FromMilliseconds(react), TimeSpan.FromMilliseconds(again));
        }

        /// <summary>The vault or the turret, when it is what the bot is set on.</summary>
        private BotTarget? ObjectiveOf(BotView view, BotGoal goal) => goal.Kind switch
        {
            BotGoalKind.Vault => view.Vault,
            BotGoalKind.Turret => view.Turret,
            _ => null
        };

        /// <summary>
        /// Whether it boosts, and only when it pays, never all the time: to get away from the snake it flees once it is close, to close in on a
        /// snake it hunts that is much smaller than it, to reach a prize another snake is near too, into the zone when it would be late, out of
        /// a strike that would fall on it first, to a rich food when it likes a chase and no other head is near it, and during a sugar rush, when
        /// boosting is free, whenever it goes somewhere. Never just born: it keeps its mass. The caller checks the way is clear as far as it
        /// looks when boosting.
        /// </summary>
        private bool Boosts(BotView view, BotSkill skill, BotGoal goal, BotFood? food)
        {
            var distance = Distance(view, goal.Target);
            if (view.SugarRush && goal.Kind is not (BotGoalKind.Wander or BotGoalKind.Vault or BotGoalKind.Turret or BotGoalKind.Shelter)) return true;
            return goal.Kind switch
            {
                BotGoalKind.Flee => distance <= _t.EscapeBoostReach,
                BotGoalKind.Hunt => skill.Aggression >= _t.ChaseAggression && distance <= Reach(view)
                                    && Find(view, goal.Rival) is { } prey && prey.Score <= view.Score * _t.KillShare,
                BotGoalKind.Prize => distance <= _t.PrizeRush && IsContested(view, goal.Target),
                BotGoalKind.Zone => view.Zone is { } zone && IsLate(view, zone),
                BotGoalKind.Escape => view.Strikes.Count > 0 && IsLate(view, goal.Target),
                BotGoalKind.Shelter => false,
                _ => food is { } rich && rich.Value >= _t.RichFoodValue && skill.Aggression >= _t.ChaseAggression && !IsCrowded(view)
            };
        }

        /// <summary>Whether the head of another snake is near it: no place to race for a crumb.</summary>
        private bool IsCrowded(BotView view)
        {
            for (var index = 0; index < view.Rivals.Count; index++)
                if (Distance(view, view.Rivals[index].Head) <= _t.CrowdReach) return true;
            return false;
        }

        /// <summary>Whether it pays outside the zone already, or the edge will reach it before it gets inside the circle it closes to.</summary>
        private bool IsLate(BotView view, BotZone zone)
        {
            var distance = Distance(view, zone.Middle);
            return distance > zone.Radius || (distance > zone.Final && zone.EdgeSeconds(distance) < (distance - zone.Final) / Math.Max(1, view.Speed));
        }

        /// <summary>Whether the strike it is under, at <paramref name="at"/>, falls before it gets out at its speed.</summary>
        private bool IsLate(BotView view, Point at)
        {
            for (var index = 0; index < view.Strikes.Count; index++)
            {
                var strike = view.Strikes[index];
                if (Length(Delta(strike.At, at, view.RoomWidth, view.RoomHeight)) > 1) continue;
                var outIn = (strike.Radius + view.Width - Distance(view, strike.At)) / Math.Max(1, view.Speed);
                return strike.SecondsLeft < outIn + _t.StrikeSpare;
            }
            return false;
        }

        /// <summary>Whether another snake is about as near to a point as the bot, or nearer.</summary>
        private bool IsContested(BotView view, Point point)
        {
            var mine = Distance(view, point);
            for (var index = 0; index < view.Rivals.Count; index++)
                if (Length(Delta(view.Rivals[index].Head, point, view.RoomWidth, view.RoomHeight)) <= mine * _t.ContestMargin) return true;
            return false;
        }

        /// <summary>
        /// Whether it presses the key of its cooldown perks, when one that is ready would help (a press uses them all, as a person's does): a
        /// shield burst when a shot is about to hit its head; a dash to get away from what it flees, or to finish a much smaller snake it hunts,
        /// or into the zone or out of a strike when it would be late; a heal pulse when it is being hurt, or now and then once ready; a vacuum
        /// burst when food lies thick around it. With a dash ready that it does not want, it presses only for a shield: anything else would
        /// send it off fast where it did not mean to go.
        /// </summary>
        private bool UsesAbility(BotView view, BotGoal goal, BotMemory memory, ref BotDice dice)
        {
            var kit = view.Kit;
            if (kit.Shield && ShotComing(view)) return true;
            if (kit.Dash)
                return goal.Kind switch
                {
                    BotGoalKind.Flee => Distance(view, goal.Target) <= _t.EscapeBoostReach,
                    BotGoalKind.Hunt => Find(view, goal.Rival) is { } prey && prey.Score <= view.Score * _t.KillShare && Distance(view, prey.Head) <= Reach(view),
                    BotGoalKind.Zone => view.Zone is { } zone && IsLate(view, zone),
                    BotGoalKind.Escape => IsLate(view, goal.Target),
                    _ => false
                };
            if (kit.Heal && (view.Now - memory.HurtAt < _healAfterHurt || dice.Chance(_t.HealAnyway))) return true;
            return kit.Vacuum && FoodsWithin(view, kit.VacuumReach) >= _t.VacuumFoods;
        }

        /// <summary>Whether a shot of another flies at its head and gets there soon.</summary>
        private bool ShotComing(BotView view)
        {
            for (var index = 0; index < view.Shots.Count; index++)
            {
                var shot = view.Shots[index];
                var toHead = Delta(shot.At, view.Head, view.RoomWidth, view.RoomHeight);
                var along = toHead.X * shot.DirectionX + toHead.Y * shot.DirectionY;
                var across = Math.Abs(toHead.Y * shot.DirectionX - toHead.X * shot.DirectionY);
                if (along > 0 && along <= view.ShotSpeed * _t.ShieldWarningSeconds && across <= view.Width + _t.ShotWidth) return true;
            }
            return false;
        }

        private int FoodsWithin(BotView view, double reach)
        {
            var count = 0;
            for (var index = 0; index < view.Foods.Count; index++)
                if (Distance(view, view.Foods[index].At) <= reach) count++;
            return count;
        }

        /// <summary>The reaction time of the bot, varied either way by <see cref="BotOptions.ReactionSpread"/>.</summary>
        private double Spread(BotSkill skill, ref BotDice dice)
            => Math.Max(1, skill.ReactionMilliseconds * (1 + _options.ReactionSpread * (2 * dice.Next() - 1)));

        /// <summary>How fast the snake it aims at turns, as it saw it between its last thought and this one; 0 for a snake it did not aim at then.</summary>
        private double TurnRateOf(BotView view, BotRival rival, BotMemory memory)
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
            if (!dice.Chance(_options.SlipChance * (1 - (1 - _t.SteadiestSlipShare) * steadiness))) return (shaken, false);
            if (dice.Next() < 0.5) return (shaken, true);
            var turn = Normalize(shaken - view.Heading);
            if (Math.Abs(turn) < _overshootLeast) return (shaken, false);
            var overshot = shaken + Math.Sign(turn) * dice.Between(_overshootLeast, _overshootMost);
            return (Danger(view, skill, overshot) <= Danger(view, skill, shaken) ? overshot : shaken, false);
        }

        /// <summary>
        /// The way it wants, unless something is in it; then the way nearest to it that is clear, or the least blocked one. A big turn sweeps
        /// the ground between: what is near in the middle of the turn blocks it as much as what is at its end.
        /// </summary>
        private double Steer(BotView view, BotSkill skill, double wanted)
        {
            if (Blocked(view, skill, wanted) == 0) return wanted;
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

        private double Appeal(BotView view, BotSkill skill, double candidate, double wanted)
            => Math.Cos(candidate - wanted)
               - _t.DangerWeight * Blocked(view, skill, candidate)
               - _t.TurnCostPerRadian * Math.Abs(Normalize(candidate - view.Heading));

        /// <summary>How blocked a way is, the sweep of turning to it counted: for a turn past <see cref="BotBrainOptions.SweepTurnDegrees"/>, what is near halfway.</summary>
        private double Blocked(BotView view, BotSkill skill, double candidate)
        {
            var danger = Danger(view, skill, candidate);
            var turn = Normalize(candidate - view.Heading);
            return Math.Abs(turn) < _sweepTurn ? danger : Math.Max(danger, Danger(view, skill, view.Heading + turn / 2, lookahead: _t.SweepReach));
        }

        /// <summary>
        /// Where its goal takes it: into the zone; away from the snake it flees (off straight by the bias of the flight); at the snake it hunts,
        /// leading it, and off to one side once it is too close (it would run into it); to the prize; to the vault or the turret, then, within
        /// the reach of its shots, pointing at it to shoot it, and off round it when it gets too close; to the pile it feeds on. Feeding or
        /// wandering, it turns to a head it can hit near its way, and a wandering bot eats what is close on its way.
        /// </summary>
        private double WantedAngle(BotView view, BotSkill skill, BotGoal goal, BotFood? food, double? aim, double wander)
        {
            switch (goal.Kind)
            {
                case BotGoalKind.Zone:
                case BotGoalKind.Prize when aim is null:
                    return AngleTo(view, goal.Target);
                case BotGoalKind.Flee:
                    return AngleTo(view, goal.Target) + Math.PI + goal.Bias;
                case BotGoalKind.Escape:
                    return Distance(view, goal.Target) < 1 ? view.Heading : AngleTo(view, goal.Target) + Math.PI;
                case BotGoalKind.Shelter:
                    return OpenWay(view);
                case BotGoalKind.Hunt when Distance(view, goal.Target) < _t.BreakOffLeast + _t.BreakOffMore * Math.Clamp(skill.Composure, 0, 1):
                    return AngleTo(view, goal.Target) + (goal.Bias < 0 ? -1 : 1) * _breakOffTurn;
                case BotGoalKind.Hunt:
                    return aim ?? AngleTo(view, goal.Target);
                case BotGoalKind.Vault:
                case BotGoalKind.Turret:
                    var toward = AngleTo(view, goal.Target);
                    var away = Distance(view, goal.Target);
                    if (away > Standoff(view)) return toward;
                    return away < Standoff(view) * _t.TooCloseShare ? toward + goal.Bias * _circleTurn : aim ?? toward;
                case BotGoalKind.Feed:
                    return aim ?? (food is { } bite ? AngleTo(view, bite.At) : AngleTo(view, goal.Target));
                default:
                    return aim ?? (food is { } nibble ? AngleTo(view, nibble.At) : wander);
            }
        }

        /// <summary>
        /// The way to open ground: away from the snakes near it, the nearer the more (each pushes it off by one over its distance); straight on
        /// when none is near.
        /// </summary>
        private double OpenWay(BotView view)
        {
            var (awayX, awayY) = (0.0, 0.0);
            for (var index = 0; index < view.Snakes.Count; index++)
            {
                var delta = Delta(view, view.Snakes[index].At);
                var distance = Length(delta);
                if (distance < 1 || distance > _t.ShelterReach) continue;
                (awayX, awayY) = (awayX - delta.X / (distance * distance), awayY - delta.Y / (distance * distance));
            }
            return awayX == 0 && awayY == 0 ? view.Heading : Math.Atan2(awayY, awayX);
        }

        /// <summary>How near an objective a bot comes before it circles it: within the reach of its shots, not on top of it.</summary>
        private double Standoff(BotView view) => Math.Min(Reach(view) * _t.StandoffShare, _t.StandoffMost);

        /// <summary>
        /// The food it goes for: the one worth most for the way in the pile it feeds on; when wandering, one close on its way; none for any other
        /// goal.
        /// </summary>
        private BotFood? FoodFor(BotView view, BotSkill skill, BotGoal goal) => goal.Kind switch
        {
            BotGoalKind.Feed => BestFood(view, skill.SenseRadius, goal.Target, _t.PileReach),
            BotGoalKind.Wander => BestFood(view, _t.NibbleReach, view.Head, _t.NibbleReach),
            _ => null
        };

        /// <summary>The snake it aims at: the one it hunts, wherever it is; feeding, wandering or racing to a prize, a head it can hit near its way; else none.</summary>
        private BotRival? RivalFor(BotView view, BotSkill skill, BotGoal goal) => goal.Kind switch
        {
            BotGoalKind.Hunt => Find(view, goal.Rival),
            BotGoalKind.Feed or BotGoalKind.Wander or BotGoalKind.Prize => RivalToAim(view, skill),
            _ => null
        };

        private BotRival? Find(BotView view, Guid id)
        {
            for (var index = 0; index < view.Rivals.Count; index++)
                if (view.Rivals[index].Id == id) return view.Rivals[index];
            return null;
        }

        /// <summary>Whether it would shoot at all: it is not peaceful, and it has the mass to spend.</summary>
        private bool CanShoot(BotView view, BotSkill skill) => skill.Aggression > 0 && view.MassToSpend >= _options.MinScoreToShoot;

        /// <summary>The farthest the bot shoots from: <see cref="BotBrainOptions.ShotDistance"/>, or less where shots do not fly so far.</summary>
        private double Reach(BotView view) => Math.Min(_t.ShotDistance, view.ShotRange);

        /// <summary>
        /// For a bot that likes a fight and has the mass to shoot: the nearest head of another snake in range, near the way it goes, that a
        /// shot would reach before any body, and that a shot can hurt; null when there is none.
        /// </summary>
        private BotRival? RivalToAim(BotView view, BotSkill skill)
        {
            if (skill.Aggression < _t.ChaseAggression || view.MassToSpend < _options.MinScoreToShoot) return null;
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
                if (Math.Abs(Normalize(angle - view.Heading)) > _aimCone || FirstReached(view, angle, reach) != BotSnakePart.Head) continue;
                nearest = rival;
                nearestDistance = distance;
            }
            return nearest;
        }

        /// <summary>Whether the head it aims at is in range, and its heading as near to where it aims as the width of that head, from where it is, allows.</summary>
        private bool IsAimedAt(BotView view, BotRival target, double aim)
        {
            var distance = Distance(view, target.Head);
            return distance <= Reach(view) && Math.Abs(Normalize(view.Heading - aim)) <= Math.Atan2(target.Width * _t.AimTolerance, Math.Max(1, distance));
        }

        /// <summary>Whether the vault or the turret is in range, and its heading as near to where it aims as half its side, from where it is, allows.</summary>
        private bool IsAimedAt(BotView view, BotTarget target, double aim)
        {
            var distance = Distance(view, target.At);
            return distance <= Reach(view) && Math.Abs(Normalize(view.Heading - aim)) <= Math.Atan2(target.Size / 2, Math.Max(1, distance));
        }

        /// <summary>
        /// Whether, as far as the bot can tell, a shot straight ahead would reach another snake in range, and whether a head first. It judges
        /// its heading with the error of its aim, so now and then it fires at what is not quite in line and holds fire at what is.
        /// </summary>
        private (bool LinedUp, bool Head) LinedUp(BotView view, BotSkill skill, ref BotDice dice)
        {
            if (!CanShoot(view, skill)) return (false, false);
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
        private BotSnakePart? FirstReached(BotView view, double angle, double range)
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

        private bool AnyAhead(BotView view, double angle, double range)
        {
            for (var index = 0; index < view.Snakes.Count; index++)
            {
                var (along, across) = Along(view, view.Snakes[index].At, angle);
                if (along > 0 && along <= range && across <= view.Snakes[index].Radius) return true;
            }
            return false;
        }

        /// <summary>The food worth most for the way among the ones it senses within <paramref name="reach"/> of a point.</summary>
        private BotFood? BestFood(BotView view, double sense, Point near, double reach)
        {
            BotFood? best = null;
            var bestWorth = double.NegativeInfinity;
            // The first of the best, as the foods are listed.
            for (var index = 0; index < view.Foods.Count; index++)
            {
                var food = view.Foods[index];
                var distance = Distance(view, food.At);
                if (distance > sense || Length(Delta(food.At, near, view.RoomWidth, view.RoomHeight)) > reach) continue;
                var worth = food.Value / (distance + _t.FoodDistanceBias);
                if (best is not null && !(worth > bestWorth)) continue;
                best = food;
                bestWorth = worth;
            }
            return best;
        }

        /// <summary>
        /// 0 when the way is clear as far as the bot looks; else from <see cref="BotBrainOptions.DangerAtSight"/> to 1 the closer the nearest thing in it is. It
        /// looks as far ahead as it sees, and as far again as it goes before it can react (farther when it boosts, or would, and when a dash
        /// of its own is on), up to twice that the more composed it is: a person who knows it is slow keeps its distance, and a careful one
        /// keeps more.
        /// </summary>
        /// <param name="lookahead">How far it looks; left out, as far as it sees and as far again as it goes before it can react.</param>
        private double Danger(BotView view, BotSkill skill, double angle, bool? boosting = null, double? lookahead = null)
        {
            var danger = 0.0;
            var speed = view.Speed * ((boosting ?? view.Boosting) ? view.BoostSpeed : 1) * Math.Max(1, view.DashFactor);
            var far = lookahead ?? skill.Lookahead + speed * skill.ReactionMilliseconds / 1000 * (1 + Math.Clamp(skill.Composure, 0, 1));
            for (var index = 0; index < view.Snakes.Count; index++) danger = Math.Max(danger, Closeness(view, view.Snakes[index], angle, far));
            for (var index = 0; index < view.Hazards.Count; index++) danger = Math.Max(danger, Closeness(view, view.Hazards[index], angle, far));
            return danger;
        }

        private double Closeness(BotView view, BotThreat threat, double angle, double lookahead)
        {
            var (along, across) = Along(view, threat.At, angle);
            var reach = view.Width * _t.WidthMargin + threat.Radius;
            var sight = lookahead + threat.Radius;
            var blocked = along > 0 && along <= sight && across <= reach;
            return blocked ? _t.DangerAtSight + (1 - _t.DangerAtSight) * (1 - along / sight) : 0;
        }
    }
}
