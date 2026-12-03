using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>A living snake as the spawn rule sees it: where its segments are and how wide it is.</summary>
public sealed record SpawnSnake(IReadOnlyList<Point> Segments, double Width);

/// <summary>A round area a new snake is kept out of: a strike about to fall, the blast of a mine, the turret or the vault.</summary>
/// <param name="Radius">How far from its middle it reaches.</param>
public readonly record struct SpawnHazard(Point Center, double Radius);

/// <summary>A rectangle a new snake is kept out of: a maze that stands.</summary>
public readonly record struct SpawnArea(double Left, double Top, double Width, double Height);

/// <summary>The safe zone while there is one: its middle, how far it reaches now and how far when it has closed.</summary>
public readonly record struct SpawnZone(Point Center, double Radius, double FinalRadius);

/// <summary>
/// The room a snake is born into, as the spawn rule needs it. All points are in the frame of the snakes' segments; the world wraps, so
/// every distance is the short way round.
/// </summary>
/// <param name="HeadSize">The width of a new snake and the spacing of its segments.</param>
/// <param name="Length">The segments of a new snake, the head included.</param>
public sealed record SpawnWorld(double Width, double Height, double HeadSize, int Length)
{
    public IReadOnlyList<SpawnSnake> Snakes { get; init; } = [];
    public IReadOnlyList<SpawnHazard> Hazards { get; init; } = [];
    public IReadOnlyList<SpawnArea> Areas { get; init; } = [];
    public SpawnZone? Zone { get; init; }
}

/// <summary>
/// Where a new snake is born and which way it first goes, so that it is not born into its death: clear of the other snakes, inside the
/// safe zone, out of what is about to strike or blow up, away from the turret, the vault and a maze. Pure: the random numbers are passed
/// in. Run once per snake that joins, never per tick. Its numbers are the <see cref="SpawnOptions"/> in force, read once per call.
/// </summary>
public sealed class SpawnRules
{
    private readonly LiveSettings<SpawnOptions> _settings;

    /// <summary>Reads the options in force in <paramref name="settings"/> on every call; the defaults when left out.</summary>
    public SpawnRules(LiveSettings<SpawnOptions>? settings = null)
    {
        _settings = settings ?? new LiveSettings<SpawnOptions>(new SpawnOptions());
    }

    /// <summary>The options in force now.</summary>
    private SpawnOptions Options => _settings.Current;

    /// <summary>
    /// The room kept between a new head and another snake (plus half the width of each): a quarter of the side of the square each snake
    /// would have if the room were shared out evenly, between <see cref="SpawnOptions.LeastSnakeClearanceHeads"/> and
    /// <see cref="SpawnOptions.IdealSnakeClearanceHeads"/> heads. A big room with few snakes keeps the ideal; a small crowded one keeps less.
    /// </summary>
    public double SnakeClearance(SpawnWorld world) => SnakeClearance(world, Options);

    private static double SnakeClearance(SpawnWorld world, SpawnOptions options)
    {
        ArgumentNullException.ThrowIfNull(world);
        var share = Math.Sqrt(world.Width * world.Height / (world.Snakes.Count + 1)) / 2;
        return Math.Clamp(share, options.LeastSnakeClearanceHeads * world.HeadSize, options.IdealSnakeClearanceHeads * world.HeadSize);
    }

    /// <summary>The best spot for a new head of the candidates drawn with <paramref name="random"/> (see <see cref="Choose"/>).</summary>
    public Point PickSpot(SpawnWorld world, Func<double> random)
    {
        var options = Options;
        return Choose(world, Candidates(world, random, options), random, options);
    }

    /// <summary>
    /// The spots to choose from: one at a random place in each cell of a grid over the room (at least <see cref="SpawnOptions.CandidateCount"/>
    /// cells, about square), and while a zone is on <see cref="SpawnOptions.ZoneCandidateCount"/> more inside the circle it will end at.
    /// </summary>
    public IReadOnlyList<Point> Candidates(SpawnWorld world, Func<double> random) => Candidates(world, random, Options);

    private static IReadOnlyList<Point> Candidates(SpawnWorld world, Func<double> random, SpawnOptions options)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(random);
        var columns = Math.Max(1, (int)Math.Round(Math.Sqrt(options.CandidateCount * world.Width / world.Height)));
        var rows = (int)Math.Ceiling(options.CandidateCount / (double)columns);
        var (cellWidth, cellHeight) = (world.Width / columns, world.Height / rows);
        var candidates = new List<Point>(columns * rows + options.ZoneCandidateCount);
        for (var row = 0; row < rows; row++)
            for (var column = 0; column < columns; column++)
                candidates.Add(Wrap(new Point((column + random()) * cellWidth, (row + random()) * cellHeight), world));
        if (world.Zone is not { } zone) return candidates;
        var reach = Math.Max(0, zone.FinalRadius - ZoneMargin(world, zone.FinalRadius, options));
        for (var index = 0; index < options.ZoneCandidateCount; index++)
        {
            var distance = reach * Math.Sqrt(random());
            var angle = 2 * Math.PI * random();
            candidates.Add(Wrap(new Point(zone.Center.X + distance * Math.Cos(angle), zone.Center.Y + distance * Math.Sin(angle)), world));
        }
        return candidates;
    }

    /// <summary>
    /// The best of <paramref name="candidates"/>. A spot is clear when it is well inside the safe zone (if one is on) and is not within
    /// the clearance of any snake (<see cref="SnakeClearance"/> plus half the width of both), within the reach of a hazard or near an
    /// area plus the room for the new body. Of the clear spots it takes one inside the circle the zone will end at if there is one, then
    /// the one farthest from the nearest snake. When none is clear it takes the least bad: inside the zone if it can, then the one with
    /// the most room to spare from its nearest danger. Ties are broken by the draw: one number of <paramref name="random"/> per candidate.
    /// </summary>
    public Point Choose(SpawnWorld world, IReadOnlyList<Point> candidates, Func<double> random) => Choose(world, candidates, random, Options);

    private static Point Choose(SpawnWorld world, IReadOnlyList<Point> candidates, Func<double> random, SpawnOptions options)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(random);
        if (candidates.Count == 0) throw new ArgumentException("There must be a spot to choose from.", nameof(candidates));
        var clearance = SnakeClearance(world, options);
        Look? best = null;
        foreach (var candidate in candidates)
        {
            var look = LookAt(world, candidate, clearance, random(), options);
            if (best is null || Better(look, best.Value)) best = look;
        }
        return best!.Value.Spot;
    }

    /// <summary>
    /// Which of <paramref name="directions"/> (unit vectors) a snake born at <paramref name="head"/> goes first: never one that lays its
    /// body, behind the head, on another snake (unless every one would); then the one with the most free way ahead, up to
    /// <see cref="SpawnOptions.LookAheadHeads"/> heads, where a snake, a hazard, an area or the edge of the zone ends the way; then the one most
    /// towards the middle of the zone; then the draw. Returns the index of the direction.
    /// </summary>
    public int PickHeading(SpawnWorld world, Point head, IReadOnlyList<Point> directions, Func<double> random)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(directions);
        ArgumentNullException.ThrowIfNull(random);
        if (directions.Count == 0) throw new ArgumentException("There must be a direction to choose from.", nameof(directions));
        var lookAhead = Options.LookAheadHeads * world.HeadSize;
        var near = SegmentsNear(world, head, lookAhead + world.HeadSize * world.Length);
        var toZone = world.Zone is { } zone ? Toward(head, zone.Center, world) : new Point(0, 0);
        var bestIndex = 0;
        (bool BodyClear, double Free, double Inward, double Draw)? best = null;
        for (var index = 0; index < directions.Count; index++)
        {
            var direction = directions[index];
            var way = (BodyClear(world, near, direction), FreeWay(world, near, head, direction, lookAhead),
                direction.X * toZone.X + direction.Y * toZone.Y, random());
            if (best is not { } current || BetterWay(way, current))
            {
                best = way;
                bestIndex = index;
            }
        }
        return bestIndex;
    }

    private readonly record struct Look(Point Spot, bool InZone, bool InFinal, double Slack, double NearestSnake, double Draw)
    {
        public bool Clear => InZone && Slack >= 0;
    }

    private static bool Better(Look look, Look than)
    {
        if (look.Clear != than.Clear) return look.Clear;
        if (look.Clear)
        {
            if (look.InFinal != than.InFinal) return look.InFinal;
            if (look.NearestSnake != than.NearestSnake) return look.NearestSnake > than.NearestSnake;
            return look.Draw > than.Draw;
        }
        if (look.InZone != than.InZone) return look.InZone;
        if (look.Slack != than.Slack) return look.Slack > than.Slack;
        return look.Draw > than.Draw;
    }

    private static bool BetterWay((bool BodyClear, double Free, double Inward, double Draw) way, (bool BodyClear, double Free, double Inward, double Draw) than)
    {
        if (way.BodyClear != than.BodyClear) return way.BodyClear;
        if (way.Free != than.Free) return way.Free > than.Free;
        if (Math.Abs(way.Inward - than.Inward) > 1e-9) return way.Inward > than.Inward;
        return way.Draw > than.Draw;
    }

    private static Look LookAt(SpawnWorld world, Point spot, double clearance, double draw, SpawnOptions options)
    {
        var slack = double.PositiveInfinity;
        var nearestSnake = double.PositiveInfinity;
        foreach (var snake in world.Snakes)
        {
            var owed = clearance + (snake.Width + world.HeadSize) / 2;
            foreach (var segment in snake.Segments)
            {
                var distance = Distance(spot, segment, world);
                var edge = distance - snake.Width / 2;
                if (edge < nearestSnake) nearestSnake = edge;
                if (distance - owed < slack) slack = distance - owed;
            }
        }
        var margin = HazardMargin(world, options);
        foreach (var hazard in world.Hazards)
            slack = Math.Min(slack, Distance(spot, hazard.Center, world) - hazard.Radius - margin);
        foreach (var area in world.Areas)
            slack = Math.Min(slack, DistanceTo(area, spot) - margin);

        var (inZone, inFinal) = (true, false);
        if (world.Zone is { } zone)
        {
            var fromMiddle = Distance(spot, zone.Center, world);
            inZone = fromMiddle <= zone.Radius - ZoneMargin(world, zone.Radius, options);
            inFinal = fromMiddle <= zone.FinalRadius - ZoneMargin(world, zone.FinalRadius, options);
        }
        return new Look(spot, inZone, inFinal, slack, nearestSnake, draw);
    }

    /// <summary>Whether the body of a snake born at <paramref name="head"/> going this way, laid out behind the head, touches no other snake.</summary>
    private static bool BodyClear(SpawnWorld world, IReadOnlyList<(Point Offset, double Width)> near, Point direction)
    {
        for (var behind = 1; behind < world.Length; behind++)
        {
            var offset = new Point(-direction.X * behind * world.HeadSize, -direction.Y * behind * world.HeadSize);
            if (Touches(near, offset, world.HeadSize)) return false;
        }
        return true;
    }

    /// <summary>How far the head can go this way, a head at a time, before it would touch a snake, a hazard or an area, or leave the zone.</summary>
    private static double FreeWay(SpawnWorld world, IReadOnlyList<(Point Offset, double Width)> near, Point head, Point direction, double lookAhead)
    {
        var free = 0.0;
        for (var ahead = world.HeadSize; ahead <= lookAhead + 1e-9; ahead += world.HeadSize)
        {
            var offset = new Point(direction.X * ahead, direction.Y * ahead);
            var at = Wrap(new Point(head.X + offset.X, head.Y + offset.Y), world);
            if (Touches(near, offset, world.HeadSize) || Blocked(world, at)) return free;
            free = ahead;
        }
        return free;
    }

    private static bool Blocked(SpawnWorld world, Point at)
    {
        foreach (var hazard in world.Hazards)
            if (Distance(at, hazard.Center, world) <= hazard.Radius) return true;
        foreach (var area in world.Areas)
            if (DistanceTo(area, at) <= 0) return true;
        return world.Zone is { } zone && Distance(at, zone.Center, world) > zone.Radius;
    }

    /// <summary>Whether a new segment at <paramref name="offset"/> from the head overlaps a segment of another snake (the collision squares).</summary>
    private static bool Touches(IReadOnlyList<(Point Offset, double Width)> near, Point offset, double headSize)
    {
        foreach (var (segment, width) in near)
        {
            var reach = (width + headSize) / 2;
            if (Math.Abs(segment.X - offset.X) <= reach && Math.Abs(segment.Y - offset.Y) <= reach) return true;
        }
        return false;
    }

    /// <summary>The segments within <paramref name="range"/> of the head, each as an offset from it the short way round, with its snake's width.</summary>
    private static IReadOnlyList<(Point Offset, double Width)> SegmentsNear(SpawnWorld world, Point head, double range)
    {
        var near = new List<(Point, double)>();
        foreach (var snake in world.Snakes)
            foreach (var segment in snake.Segments)
            {
                var offset = new Point(Shortest(segment.X - head.X, world.Width), Shortest(segment.Y - head.Y, world.Height));
                if (Math.Abs(offset.X) <= range + snake.Width && Math.Abs(offset.Y) <= range + snake.Width) near.Add((offset, snake.Width));
            }
        return near;
    }

    /// <summary>The unit vector from one point to another the short way round, or none when they are the same.</summary>
    private static Point Toward(Point from, Point to, SpawnWorld world)
    {
        var dx = Shortest(to.X - from.X, world.Width);
        var dy = Shortest(to.Y - from.Y, world.Height);
        var length = Math.Sqrt(dx * dx + dy * dy);
        return length < 1e-9 ? new Point(0, 0) : new Point(dx / length, dy / length);
    }

    private static double HazardMargin(SpawnWorld world, SpawnOptions options) => (world.Length + options.HazardMarginExtraHeads) * world.HeadSize;

    private static double ZoneMargin(SpawnWorld world, double radius, SpawnOptions options) => Math.Min(options.ZoneMarginHeads * world.HeadSize, radius / 2);

    /// <summary>How far a point is from a rectangle: 0 on its edge, less than 0 inside it (minus the way to its nearest edge).</summary>
    private static double DistanceTo(SpawnArea area, Point point)
    {
        var (right, bottom) = (area.Left + area.Width, area.Top + area.Height);
        var dx = Math.Max(Math.Max(area.Left - point.X, 0), point.X - right);
        var dy = Math.Max(Math.Max(area.Top - point.Y, 0), point.Y - bottom);
        if (dx > 0 || dy > 0) return Math.Sqrt(dx * dx + dy * dy);
        return -Math.Min(Math.Min(point.X - area.Left, right - point.X), Math.Min(point.Y - area.Top, bottom - point.Y));
    }

    private static double Distance(Point a, Point b, SpawnWorld world)
    {
        var dx = Shortest(a.X - b.X, world.Width);
        var dy = Shortest(a.Y - b.Y, world.Height);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double Shortest(double delta, double size)
        => delta > size / 2 ? delta - size : delta < -size / 2 ? delta + size : delta;

    private static Point Wrap(Point point, SpawnWorld world)
        => new(WrapAxis(point.X, world.Width), WrapAxis(point.Y, world.Height));

    private static double WrapAxis(double value, double size)
    {
        var wrapped = (value % size + size) % size;
        return wrapped >= size ? 0 : wrapped;
    }
}
