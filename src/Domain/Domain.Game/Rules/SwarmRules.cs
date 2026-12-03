using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

/// <summary>
/// How the swarm of a survival room lives (docs/SURVIVAL_MODE.md, sections 2, 3 and 6): how many enemies it aims at as the run goes on,
/// where they are born, how they chase the nearest head and keep apart, what they touch, what a bite costs, and what a shot hits. Pure
/// but for the random source it is given; it works on the arrays of a <see cref="SwarmState"/> and makes no garbage. No path finding: the
/// map of a survival room has no walls, so the straight line (the short way round the wrap) is the path.
/// </summary>
public sealed class SwarmRules
{
    private readonly Func<double> _random;
    private readonly LiveSettings<SurvivalOptions> _settings;

    /// <summary>Keeps these options for good; throws when they do not hold up.</summary>
    /// <param name="random">Numbers from 0 up to 1, for where enemies are born. Defaults to the shared generator.</param>
    public SwarmRules(SurvivalOptions options, Func<double>? random = null) : this(new LiveSettings<SurvivalOptions>(options), random)
    {
    }

    /// <summary>Reads the options in force in <paramref name="settings"/>, so a change reaches the next tick (and a new room for its size).</summary>
    /// <param name="random">Numbers from 0 up to 1, for where enemies are born. Defaults to the shared generator.</param>
    public SwarmRules(LiveSettings<SurvivalOptions> settings, Func<double>? random = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        _random = random ?? Random.Shared.NextDouble;
    }

    /// <summary>The options in force now.</summary>
    public SurvivalOptions Options => _settings.Current;

    /// <summary>A swarm for a room of this size, made once for the room: its cap and grid stay for the room's life.</summary>
    public SwarmState NewSwarm(double width, double height)
    {
        var options = Options;
        return new(options.Cap, width, height, options.GridCell);
    }

    /// <summary>
    /// The enemies alive the swarm aims at, <paramref name="minutes"/> into the run with this many people: <c>12 + 6t + 0.9t^2</c> for one,
    /// times <c>1 + 0.6 (n - 1)</c>, rounded, never past the cap.
    /// </summary>
    public int AliveTarget(double minutes, int people) => (int)Math.Min(Options.Cap, Wanted(minutes, people));

    /// <summary>The target of the curve before the cap.</summary>
    private double Wanted(double minutes, int people)
    {
        var options = Options;
        var t = Math.Max(0, minutes);
        var one = options.TargetStart + options.TargetPerMinute * t + options.TargetPerMinuteSquared * t * t;
        var party = 1 + options.PartyShare * (Math.Max(1, people) - 1);
        return Math.Min(int.MaxValue, Math.Round(one * party, MidpointRounding.AwayFromZero));
    }

    /// <summary>The most enemies born a second, <paramref name="minutes"/> into the run: <c>1.5 + 0.4t</c>.</summary>
    public double SpawnsPerSecond(double minutes)
    {
        var options = Options;
        return options.SpawnsPerSecondStart + options.SpawnsPerSecondPerMinute * Math.Max(0, minutes);
    }

    /// <summary>
    /// How many enemies to make now, after <paramref name="seconds"/> more of the run: the rate of now, owed in whole enemies, never more
    /// than the gap to the target. At most a second of spawns (and one) is owed, so a swarm thinned out comes back at the rate and not at
    /// once. A spawn the cap does not let be made is counted as skipped.
    /// </summary>
    public int SpawnsDue(SwarmState swarm, int people, double seconds)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        var minutes = swarm.RunSeconds / 60;
        var rate = SpawnsPerSecond(minutes);
        swarm.SpawnCredit = Math.Min(swarm.SpawnCredit + rate * Math.Max(0, seconds), rate + 1);
        var gap = Wanted(minutes, people) - swarm.Count;
        var due = (int)Math.Min(Math.Floor(swarm.SpawnCredit), Math.Max(0, gap));
        var room = Math.Max(0, Math.Min(Options.Cap, swarm.Capacity) - swarm.Count);
        if (due > room)
        {
            swarm.Skipped += due - room;
            due = room;
        }
        swarm.SpawnCredit -= due;
        return due;
    }

    /// <summary>Makes up to <paramref name="count"/> Mites on the ring round the targets. Returns how many were made.</summary>
    public int Spawn(SwarmState swarm, int count)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        var hitPoints = (short)Options.MiteHitPoints;
        var made = 0;
        for (var index = 0; index < count; index++)
        {
            if (!TrySpawnPoint(swarm, out var x, out var y)) break;
            var nearest = NearestTarget(swarm, x, y, out var dx, out var dy);
            var length = (float)Math.Sqrt(dx * dx + dy * dy);
            var (dirX, dirY) = nearest < 0 || length <= 0 ? (1f, 0f) : (dx / length, dy / length);
            if (swarm.Add(EnemyKind.Mite, x, y, hitPoints, dirX, dirY) < 0) break;
            made++;
        }
        return made;
    }

    /// <summary>
    /// A spot just outside what the screen of a random target shows (its view and the margin of the snapshots), the short way round the
    /// wrap, that is out of every target's view and at least <see cref="SurvivalOptions.MinSpawnDistance"/> from every head. When every
    /// spot tried is in somebody's view (a small room with friends spread out), the one farthest from the heads, if it is far enough.
    /// False with no target, or no spot far enough.
    /// </summary>
    public bool TrySpawnPoint(SwarmState swarm, out float x, out float y)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        x = y = 0;
        if (swarm.TargetCount == 0) return false;
        var options = Options;
        var halfWidth = options.ViewHalfWidth + options.ViewMargin + options.MiteRadius;
        var halfHeight = options.ViewHalfHeight + options.ViewMargin + options.MiteRadius;
        var best = -1.0;
        for (var attempt = 0; attempt < options.SpawnTries; attempt++)
        {
            var target = Math.Min(swarm.TargetCount - 1, (int)(_random() * swarm.TargetCount));
            var angle = _random() * Math.PI * 2;
            var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
            var reach = Math.Min(Math.Abs(cos) > 1e-9 ? halfWidth / Math.Abs(cos) : double.MaxValue, Math.Abs(sin) > 1e-9 ? halfHeight / Math.Abs(sin) : double.MaxValue);
            var candidateX = (float)Wrap(swarm.TargetX[target] + cos * reach, swarm.Width);
            var candidateY = (float)Wrap(swarm.TargetY[target] + sin * reach, swarm.Height);
            var nearest = NearestHeadDistance(swarm, candidateX, candidateY);
            if (nearest < options.MinSpawnDistance) continue;
            if (!InAnyView(swarm, candidateX, candidateY, halfWidth, halfHeight))
            {
                (x, y) = (candidateX, candidateY);
                return true;
            }
            if (nearest <= best) continue;
            best = nearest;
            (x, y) = (candidateX, candidateY);
        }
        return best >= 0;
    }

    /// <summary>
    /// Moves every enemy <paramref name="seconds"/> on: it turns toward the nearest head at <see cref="SurvivalOptions.TurnRate"/> and goes
    /// at its speed, pushed apart from the enemies it overlaps (found on the grid, filed again first), and comes round the edges of the
    /// world. With nobody to chase, nothing moves.
    /// </summary>
    public void Move(SwarmState swarm, double seconds)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        if (swarm.TargetCount == 0 || seconds <= 0) return;
        Index(swarm);
        var options = Options;
        var turn = (float)Math.Min(1, options.TurnRate * seconds);
        var step = (float)(options.MiteSpeed * seconds);
        var apart = (float)(options.MiteRadius * 2);
        var weight = (float)options.SeparationWeight;
        for (var index = 0; index < swarm.Count; index++)
        {
            if (swarm.Hp[index] <= 0) continue;
            Steer(swarm, index, turn);
            var (pushX, pushY) = Separation(swarm, index, apart);
            swarm.X[index] = (float)Wrap(swarm.X[index] + (swarm.DirX[index] + pushX * weight) * step, swarm.Width);
            swarm.Y[index] = (float)Wrap(swarm.Y[index] + (swarm.DirY[index] + pushY * weight) * step, swarm.Height);
        }
    }

    /// <summary>
    /// Moves every enemy farther than <see cref="SurvivalOptions.RecycleDistance"/> from every head back to the ring: a snake that runs
    /// away does not make the swarm vanish. Returns how many were moved.
    /// </summary>
    public int Recycle(SwarmState swarm)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        if (swarm.TargetCount == 0) return 0;
        var recycleDistance = Options.RecycleDistance;
        var moved = 0;
        for (var index = 0; index < swarm.Count; index++)
        {
            if (swarm.Hp[index] <= 0 || NearestHeadDistance(swarm, swarm.X[index], swarm.Y[index]) <= recycleDistance) continue;
            if (!TrySpawnPoint(swarm, out var x, out var y)) continue;
            (swarm.X[index], swarm.Y[index]) = (x, y);
            moved++;
        }
        return moved;
    }

    /// <summary>
    /// What each living enemy touches: a head first (a head that runs into it rams it), else a segment of a body (it bites). One contact
    /// per enemy, written to the contact arrays of the swarm. The body points are filed on their grid first.
    /// </summary>
    public void FindContacts(SwarmState swarm)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        swarm.ContactCount = 0;
        if (swarm.TargetCount == 0) return;
        swarm.BodyGrid.Build(swarm.BodyX, swarm.BodyY, swarm.BodyCount);
        var radius = (float)Options.MiteRadius;
        for (var index = 0; index < swarm.Count; index++)
        {
            if (swarm.Hp[index] <= 0) continue;
            if (TouchedHead(swarm, index, radius) is var head and >= 0) AddContact(swarm, index, head, -1);
            else if (TouchedBody(swarm, index, radius) is var body and >= 0) AddContact(swarm, index, swarm.BodyOwner[body], swarm.BodySegment[body]);
        }
    }

    /// <summary>Files the enemies on the grid as they are now, for the shots of the ticks before the next step.</summary>
    public void Index(SwarmState swarm)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        swarm.Grid.Build(swarm.X, swarm.Y, swarm.Count);
    }

    /// <summary>The end of a step: the dead are taken out, the living filed again, and the step counted.</summary>
    public void Settle(SwarmState swarm)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        swarm.Compact();
        Index(swarm);
        swarm.Steps++;
    }

    /// <summary>What a head running into an enemy takes from it: more when it boosts through.</summary>
    public int RamDamage(bool boosting)
    {
        var options = Options;
        return boosting ? options.BoostRamDamage : options.RamDamage;
    }

    /// <summary>
    /// The mass a bite of a Mite takes: its bite on the body or the head times what the snake's armor leaves of it (<paramref name="damageFactor"/>),
    /// rounded, and at least 1.
    /// </summary>
    public long BiteMass(HitPart part, double damageFactor)
    {
        if (damageFactor < 0 || double.IsNaN(damageFactor)) throw new ArgumentOutOfRangeException(nameof(damageFactor), damageFactor, "Must not be negative.");
        var options = Options;
        var bite = part == HitPart.Head ? options.MiteBiteHead : options.MiteBiteBody;
        return Math.Max(1, (long)Math.Round(bite * damageFactor, MidpointRounding.AwayFromZero));
    }

    /// <summary>A bite that takes the last of the mass, or finds none, kills (mass is life, docs/GAME_DESIGN.md, section 3).</summary>
    public static bool BiteKills(long bite, long mass) => mass <= 0 || bite >= mass;

    /// <summary>
    /// Whether the snake may be bitten now: at most once every <see cref="SurvivalOptions.BiteCooldownSeconds"/> of the run. When it may,
    /// the bite is noted.
    /// </summary>
    public bool TryBite(SwarmState swarm, Guid snake)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        if (swarm.BittenAt.TryGetValue(snake, out var last) && swarm.RunSeconds - last < Options.BiteCooldownSeconds - 1e-9) return false;
        swarm.BittenAt[snake] = swarm.RunSeconds;
        return true;
    }

    /// <summary>
    /// The living enemy a shot at (<paramref name="x"/>, <paramref name="y"/>) hits: the nearest whose circle it reaches, found on the
    /// grid, leaving out the ones in <paramref name="passed"/> (a piercing shot hits each once). -1 when it hits none.
    /// </summary>
    public int ShotHit(SwarmState swarm, double x, double y, double reach, ICollection<Guid>? passed = null)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        if (swarm.Grid.Count == 0) return -1;
        var limit = reach + Options.MiteRadius;
        var column = swarm.Grid.ColumnOf(x);
        var row = swarm.Grid.RowOf(y);
        var found = -1;
        var nearest = double.MaxValue;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
            foreach (var index in swarm.Grid.ItemsIn(column + dx, row + dy))
            {
                if (index >= swarm.Count || swarm.Hp[index] <= 0) continue;
                var distance = Distance(swarm, x, y, swarm.X[index], swarm.Y[index]);
                if (distance > limit || distance >= nearest) continue;
                if (passed is { Count: > 0 } && passed.Contains(SwarmState.GuidOf(swarm.Id[index]))) continue;
                (found, nearest) = (index, distance);
            }
        return found;
    }

    /// <summary>
    /// One whole number that tells the client what an enemy looks like: the kind (3 bits), the hit points left in 16 steps (4 bits), the
    /// heading in 16 steps (4 bits) and whether it was hit just now (1 bit). At most 4095.
    /// </summary>
    public static int Pack(EnemyKind kind, int hp, int maxHp, float dirX, float dirY, bool hit)
    {
        var health = maxHp <= 0 ? 15 : Math.Clamp((int)Math.Round(15.0 * hp / maxHp, MidpointRounding.AwayFromZero), 1, 15);
        return ((int)kind & 7) | (health << 3) | (HeadingStep(dirX, dirY) << 7) | (hit ? 1 << 11 : 0);
    }

    /// <summary>The heading in 16 steps: 0 to the right, turning clockwise on the screen (y grows down), so 4 is down.</summary>
    public static int HeadingStep(float dirX, float dirY)
    {
        var angle = Math.Atan2(dirY, dirX);
        var step = (int)Math.Round(angle / (Math.PI / 8), MidpointRounding.AwayFromZero);
        return ((step % 16) + 16) % 16;
    }

    /// <summary>The way from one coordinate to another the short way round a world of this size.</summary>
    public static double Apart(double delta, double size)
    {
        if (size <= 0) return delta;
        if (delta > size / 2) return delta - size;
        return delta < -size / 2 ? delta + size : delta;
    }

    private static double Wrap(double value, double size) => size > 0 ? ((value % size) + size) % size : value;

    private static double Distance(SwarmState swarm, double fromX, double fromY, double toX, double toY)
    {
        var dx = Apart(toX - fromX, swarm.Width);
        var dy = Apart(toY - fromY, swarm.Height);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>The target whose head is nearest, and the way to it the short way round; -1 with none.</summary>
    private static int NearestTarget(SwarmState swarm, float x, float y, out float wayX, out float wayY)
    {
        var found = -1;
        var nearest = float.MaxValue;
        wayX = wayY = 0;
        for (var target = 0; target < swarm.TargetCount; target++)
        {
            var dx = (float)Apart(swarm.TargetX[target] - x, swarm.Width);
            var dy = (float)Apart(swarm.TargetY[target] - y, swarm.Height);
            var squared = dx * dx + dy * dy;
            if (squared >= nearest) continue;
            (found, nearest, wayX, wayY) = (target, squared, dx, dy);
        }
        return found;
    }

    private static double NearestHeadDistance(SwarmState swarm, float x, float y)
        => NearestTarget(swarm, x, y, out var dx, out var dy) < 0 ? double.MaxValue : Math.Sqrt(dx * dx + dy * dy);

    private static bool InAnyView(SwarmState swarm, float x, float y, double halfWidth, double halfHeight)
    {
        for (var target = 0; target < swarm.TargetCount; target++)
        {
            if (Math.Abs(Apart(x - swarm.TargetX[target], swarm.Width)) < halfWidth - 1e-3
                && Math.Abs(Apart(y - swarm.TargetY[target], swarm.Height)) < halfHeight - 1e-3) return true;
        }
        return false;
    }

    /// <summary>Turns the heading of an enemy part of the way toward the nearest head; it stays of length 1.</summary>
    private static void Steer(SwarmState swarm, int index, float turn)
    {
        if (NearestTarget(swarm, swarm.X[index], swarm.Y[index], out var wayX, out var wayY) < 0) return;
        var length = (float)Math.Sqrt(wayX * wayX + wayY * wayY);
        if (length <= 1e-3f) return;
        var dirX = swarm.DirX[index] + (wayX / length - swarm.DirX[index]) * turn;
        var dirY = swarm.DirY[index] + (wayY / length - swarm.DirY[index]) * turn;
        var size = (float)Math.Sqrt(dirX * dirX + dirY * dirY);
        if (size <= 1e-6f) (dirX, dirY, size) = (wayX, wayY, length);
        swarm.DirX[index] = dirX / size;
        swarm.DirY[index] = dirY / size;
    }

    /// <summary>
    /// The push away from the enemies an enemy overlaps (closer than <paramref name="apart"/>): from each, the more the closer, up to 1.
    /// Two on the very same spot are told apart by their ids.
    /// </summary>
    private static (float X, float Y) Separation(SwarmState swarm, int index, float apart)
    {
        var (x, y) = (swarm.X[index], swarm.Y[index]);
        var column = swarm.Grid.ColumnOf(x);
        var row = swarm.Grid.RowOf(y);
        float pushX = 0, pushY = 0;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
            foreach (var other in swarm.Grid.ItemsIn(column + dx, row + dy))
            {
                if (other == index || other >= swarm.Count || swarm.Hp[other] <= 0) continue;
                var awayX = (float)Apart(x - swarm.X[other], swarm.Width);
                var awayY = (float)Apart(y - swarm.Y[other], swarm.Height);
                var squared = awayX * awayX + awayY * awayY;
                if (squared >= apart * apart) continue;
                var distance = (float)Math.Sqrt(squared);
                if (distance < 1e-3f)
                {
                    pushX += swarm.Id[index] > swarm.Id[other] ? 1 : -1;
                    continue;
                }
                var strength = (apart - distance) / apart;
                pushX += awayX / distance * strength;
                pushY += awayY / distance * strength;
            }
        return (pushX, pushY);
    }

    /// <summary>The target whose head the enemy touches, -1 for none.</summary>
    private static int TouchedHead(SwarmState swarm, int index, float radius)
    {
        for (var target = 0; target < swarm.TargetCount; target++)
        {
            var reach = radius + swarm.TargetRadius[target];
            var dx = Apart(swarm.TargetX[target] - swarm.X[index], swarm.Width);
            var dy = Apart(swarm.TargetY[target] - swarm.Y[index], swarm.Height);
            if (dx * dx + dy * dy < reach * reach) return target;
        }
        return -1;
    }

    /// <summary>The body point the enemy touches (an index of the body points), -1 for none: the nearest of them.</summary>
    private static int TouchedBody(SwarmState swarm, int index, float radius)
    {
        if (swarm.BodyCount == 0) return -1;
        var (x, y) = (swarm.X[index], swarm.Y[index]);
        var column = swarm.BodyGrid.ColumnOf(x);
        var row = swarm.BodyGrid.RowOf(y);
        var found = -1;
        var nearest = double.MaxValue;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
            foreach (var point in swarm.BodyGrid.ItemsIn(column + dx, row + dy))
            {
                var reach = radius + swarm.TargetRadius[swarm.BodyOwner[point]];
                var awayX = Apart(swarm.BodyX[point] - x, swarm.Width);
                var awayY = Apart(swarm.BodyY[point] - y, swarm.Height);
                var squared = awayX * awayX + awayY * awayY;
                if (squared >= reach * reach || squared >= nearest) continue;
                (found, nearest) = (point, squared);
            }
        return found;
    }

    private static void AddContact(SwarmState swarm, int enemy, int target, int segment)
    {
        var at = swarm.ContactCount++;
        swarm.ContactEnemy[at] = enemy;
        swarm.ContactTarget[at] = target;
        swarm.ContactSegment[at] = segment;
    }
}
