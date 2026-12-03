using Domain.Game.Entities;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Server.Entities.Hub.Events;

namespace Application.Game.Server.Services;

/// <summary>
/// Turns the state of a room into what is sent to its players. The game entities are not sent as they are: they carry
/// everything the server needs and several times what a screen needs, and a snapshot goes to every player 30 times a second.
/// </summary>
public static class SnapshotBuilder
{
    /// <param name="now">The moment the snapshot is for; lightning warnings count down to it. Defaults to the clock.</param>
    /// <param name="includeFoods">False for the snapshots of play: the foods go out on their own, when they change (<see cref="BuildFoods"/>).</param>
    /// <param name="gameMs">The game time of the room, which the snapshot says (<see cref="SnapshotEvent.T"/>); left out when not known.</param>
    public static SnapshotEvent Build(IGameState gameState, DateTimeOffset? now = null, bool includeFoods = true, long? gameMs = null)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var at = now ?? DateTimeOffset.UtcNow;
        return new SnapshotEvent
        {
            Room = new SnapshotRoom { Guid = gameState.Room.Guid, Width = gameState.Room.Width, Height = gameState.Room.Height },
            Snakes = gameState.Players.Values.Where(player => player.Path.Count > 0).Select(player => ToSnake(player, at)).ToList(),
            Foods = includeFoods ? gameState.Foods.Values.Select(ToFood).ToList() : null,
            Shots = gameState.Obstacles.Values.Select(ToShot).ToList(),
            Strikes = ToStrikes(gameState, now ?? DateTimeOffset.UtcNow),
            Boss = ToBoss(gameState.Boss),
            Vault = ToVault(gameState.Vault, at),
            Zone = ToZone(gameState.Zone, now ?? DateTimeOffset.UtcNow),
            Mines = ToMines(gameState, at),
            Bounty = ToBounty(gameState.Bounty, at),
            Shower = MillisecondsLeft(gameState.FruitShowerEndsAt, at),
            Rush = MillisecondsLeft(gameState.SugarRushEndsAt, at),
            Maze = ToMaze(gameState.Maze, at),
            En = gameState.Swarm is { } swarm ? ToEnemies(swarm, null) : null,
            T = gameMs,
            Ev = ToCustomEvents(gameState, at),
        };
    }

    /// <summary>
    /// The enemies of a swarm as the flat list <see cref="SnapshotEvent.En"/>: four whole numbers each, ids going up. With an area, only
    /// those in it: on the screen, the half whose id has the parity of the step; in the margin, the quarter whose id matches the step's
    /// last two bits. Without one, the half of the whole room. Null when none is sent.
    /// </summary>
    public static List<int>? ToEnemies(SwarmState swarm, ViewArea? area)
    {
        ArgumentNullException.ThrowIfNull(swarm);
        List<int>? list = null;
        var previous = 0;
        var half = (int)(swarm.Steps & 1);
        var quarter = (int)(swarm.Steps & 3);
        for (var index = 0; index < swarm.Count; index++)
        {
            if (swarm.Hp[index] <= 0) continue;
            var (id, x, y) = (swarm.Id[index], swarm.X[index], swarm.Y[index]);
            if (!IsSentNow(area, id, x, y, half, quarter)) continue;
            list ??= new List<int>(Math.Min(swarm.Count, 128) * 4);
            list.Add(id - previous);
            list.Add((int)Math.Round(x));
            list.Add((int)Math.Round(y));
            list.Add(Domain.Game.Rules.SwarmRules.Pack(swarm.Kind[index], swarm.Hp[index], swarm.MaxHp[index], swarm.DirX[index], swarm.DirY[index], hit: false));
            previous = id;
        }
        return list;
    }

    private static bool IsSentNow(ViewArea? area, int id, double x, double y, int half, int quarter)
    {
        if (area is not { } seen) return (id & 1) == half;
        if (!seen.Sees(x, y)) return false;
        return seen.OnScreen(x, y) ? (id & 1) == half : (id & 3) == quarter;
    }

    /// <summary>
    /// The snapshot of the room cut down to what one player sees: its own snake, the snakes with any part in its view, the wanted snake
    /// (its crown and the sound of its end are for everyone) and the shots in view. What belongs to the whole room stays as it is.
    /// </summary>
    public static SnapshotEvent ForViewer(SnapshotEvent whole, IGameState gameState, IPlayer viewer, ViewArea area)
    {
        ArgumentNullException.ThrowIfNull(whole);
        ArgumentNullException.ThrowIfNull(gameState);
        ArgumentNullException.ThrowIfNull(viewer);
        var wanted = gameState.Bounty?.Target;
        var snakes = new List<SnapshotSnake>();
        foreach (var snake in whole.Snakes)
        {
            if (snake.Guid == viewer.Guid || snake.Guid == wanted
                || (gameState.Players.TryGetValue(snake.Guid, out var player) && IsInView(player, area))) snakes.Add(snake);
        }
        var shots = new List<SnapshotShot>();
        foreach (var shot in whole.Shots)
            if (area.Sees(shot.X, shot.Y)) shots.Add(shot);
        var enemies = gameState.Swarm is { } swarm ? ToEnemies(swarm, area) : whole.En;
        return whole with { Snakes = snakes, Shots = shots, En = enemies };
    }

    /// <summary>
    /// The snapshot of a player with the tally of its own life (<see cref="SnapshotEvent.Me"/>). The snapshot given is never changed; it is
    /// handed back as it is while the tally is empty, so a snapshot without one is what it always was.
    /// </summary>
    public static SnapshotEvent WithTally(SnapshotEvent mine, LifeTally tally)
    {
        ArgumentNullException.ThrowIfNull(mine);
        if (tally.IsEmpty) return mine;
        return mine with { Me = new SnapshotTally { Kills = tally.Kills, Turrets = tally.Turrets, Vaults = tally.Vaults, Prizes = tally.Prizes, Bounties = tally.Bounties } };
    }

    /// <summary>The game time of a room that has run <paramref name="tick"/> ticks, in whole milliseconds.</summary>
    public static long GameMs(long tick, TimeSpan tickDuration) => (long)Math.Round(tick * tickDuration.TotalMilliseconds);

    private static bool IsInView(IPlayer player, ViewArea area)
    {
        if (player.Path is not PointPath path)
        {
            foreach (var segment in player.Path)
                if (area.Sees(segment.X, segment.Y)) return true;
            return false;
        }
        // The box around the body tells of most snakes that they are nowhere near, without a look at each segment.
        if (path.Bounds is not { } bounds || !bounds.IsWithin(area.CenterX, area.CenterY, area.HalfWidth, area.HalfHeight, area.RoomWidth, area.RoomHeight))
            return false;
        foreach (var point in path.Points)
            if (area.Sees(point.X, point.Y)) return true;
        return false;
    }

    /// <param name="area">When given, only the foods in it; a prize is always told of, wherever it is: the compass points at it.</param>
    public static FoodsEvent BuildFoods(IGameState gameState, ViewArea? area = null)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var foods = new List<SnapshotFood>();
        foreach (var food in FoodsToldOf(gameState, area)) foods.Add(ToFood(food));
        return new FoodsEvent { Foods = foods };
    }

    /// <summary>The foods of <see cref="BuildFoods"/> under their guids, to tell which appeared and which went since the last time.</summary>
    public static IReadOnlyDictionary<Guid, SnapshotFood> FoodsById(IGameState gameState, ViewArea? area = null)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var told = FoodsToldOf(gameState, area);
        var foods = new Dictionary<Guid, SnapshotFood>(told.Count);
        foreach (var food in told) foods[food.Guid] = ToFood(food);
        return foods;
    }

    /// <summary>Tells one set of foods from another, whatever the order they are listed in.</summary>
    public static int FoodsSignature(IGameState gameState, ViewArea? area = null)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var signature = 0;
        var count = 0;
        foreach (var food in FoodsToldOf(gameState, area))
        {
            count++;
            signature ^= HashCode.Combine(food.Guid, (int)Math.Round(food.Position.X), (int)Math.Round(food.Position.Y), food.Value);
        }
        return signature ^ count;
    }

    /// <summary>Where the foods a player is told of are gathered. One per thread, emptied for each look, and read before the next.</summary>
    [ThreadStatic] private static List<IFood>? _toldFoods;

    /// <summary>
    /// The foods a player with this view is told of: those in the view, and every prize. This is asked for every player with every
    /// snapshot, so it does not look at every food of the room: the foods are filed by where they lie (<see cref="FoodField"/>), and
    /// only the cells the view touches are read. The world wraps, so a view over an edge is looked up on both sides of it.
    /// The list is the caller's until it asks again on the same thread.
    /// </summary>
    internal static List<IFood> FoodsToldOf(IGameState gameState, ViewArea? area)
    {
        var told = _toldFoods ??= new List<IFood>(256);
        told.Clear();
        if (area is not { } seen || gameState.Foods is not FoodField field || CoversTheRoom(seen))
        {
            foreach (var (_, food) in gameState.Foods)
                if (IsToldOf(food, area)) told.Add(food);
            return told;
        }
        // On each axis: where the view is, then one room to either side when it reaches the edge there.
        for (var sideX = 0; sideX < 3; sideX++)
        {
            if (!ShiftOf(sideX, seen.CenterX, seen.HalfWidth, seen.RoomWidth, out var shiftX)) continue;
            for (var sideY = 0; sideY < 3; sideY++)
                if (ShiftOf(sideY, seen.CenterY, seen.HalfHeight, seen.RoomHeight, out var shiftY))
                    field.Near(seen.CenterX + shiftX, seen.CenterY + shiftY, seen.HalfWidth, seen.HalfHeight, told);
        }
        // The cells hold a little more than the view, and a prize is told of once, with the prizes.
        var kept = 0;
        for (var index = 0; index < told.Count; index++)
        {
            var food = told[index];
            if (food.Kind != FoodKind.Prize && seen.Sees(food.Position.X, food.Position.Y)) told[kept++] = food;
        }
        told.RemoveRange(kept, told.Count - kept);
        field.Prizes(told);
        return told;
    }

    /// <summary>
    /// A view about as wide or as high as the room sees all of it, and would find the same food from both sides: every food is then
    /// looked at instead. "About": the cells read on the two sides must not touch.
    /// </summary>
    internal static bool CoversTheRoom(ViewArea area)
        => area.RoomWidth <= 0 || area.RoomHeight <= 0
           || (area.HalfWidth + FoodField.Cell) * 2 >= area.RoomWidth || (area.HalfHeight + FoodField.Cell) * 2 >= area.RoomHeight;

    /// <summary>
    /// Where to look on one axis. Side 0 is where the view is; side 1 is one room further and side 2 one room back, each only when the
    /// view reaches the edge on that side. A cell early, so a food that lies a little outside the room is found from the other side
    /// too, as the view sees it.
    /// </summary>
    private static bool ShiftOf(int side, double center, double half, double room, out double shift)
    {
        shift = side switch { 1 => room, 2 => -room, _ => 0 };
        return side switch
        {
            1 => center - half < FoodField.Cell,
            2 => center + half > room - FoodField.Cell,
            _ => true
        };
    }

    private static bool IsToldOf(IFood food, ViewArea? area)
        => area is not { } seen || food.Kind == FoodKind.Prize || seen.Sees(food.Position.X, food.Position.Y);

    private static int? MillisecondsLeft(DateTimeOffset? endsAt, DateTimeOffset now)
        => endsAt is { } end ? (int)Math.Max(0, Math.Round((end - now).TotalMilliseconds)) : null;

    private static SnapshotBounty? ToBounty(WorldBounty? bounty, DateTimeOffset now)
        => bounty is null
            ? null
            : new SnapshotBounty { Guid = bounty.Target, T = (int)Math.Max(0, Math.Round((bounty.EndsAt - now).TotalMilliseconds)), M = bounty.RewardMass };

    private static SnapshotMaze? ToMaze(WorldMaze? maze, DateTimeOffset now)
        => maze is null
            ? null
            : new SnapshotMaze
            {
                X = (int)Math.Round(maze.X),
                Y = (int)Math.Round(maze.Y),
                C = maze.Columns,
                R = maze.Rows,
                K = maze.Corridor,
                V = maze.Twistiness,
                S = maze.Seed,
                U = (int)Math.Round(maze.Unit),
                T = (int)Math.Max(0, Math.Round((maze.EndsAt - now).TotalMilliseconds)),
            };

    private static List<SnapshotMine>? ToMines(IGameState gameState, DateTimeOffset now)
    {
        if (gameState.Mines is not { IsEmpty: false }) return null;
        return gameState.Mines.Values.Select(mine => new SnapshotMine
        {
            X = (int)Math.Round(mine.X),
            Y = (int)Math.Round(mine.Y),
            R = (int)Math.Round(mine.Radius),
            T = (int)Math.Max(0, Math.Round((mine.ArmedAt - now).TotalMilliseconds)),
        }).ToList();
    }

    private static SnapshotZone? ToZone(WorldZone? zone, DateTimeOffset now)
        => zone is null
            ? null
            : new SnapshotZone
            {
                X = (int)Math.Round(zone.X),
                Y = (int)Math.Round(zone.Y),
                R = (int)Math.Round(zone.Radius),
                F = (int)Math.Round(zone.FinalRadius),
                P = (int)zone.Phase,
                T = (int)Math.Max(0, Math.Round((zone.PhaseEndsAt - now).TotalMilliseconds)),
            };

    private static SnapshotBoss? ToBoss(WorldBoss? boss)
    {
        if (boss is null) return null;
        var degrees = (int)Math.Round(boss.Angle * 180 / Math.PI) % 360;
        return new SnapshotBoss
        {
            Guid = boss.Id,
            X = (int)Math.Round(boss.X),
            Y = (int)Math.Round(boss.Y),
            S = (int)Math.Round(boss.Size),
            Hp = (int)Math.Clamp(Math.Round(boss.Hp / Math.Max(boss.MaxHp, 1) * 100), 1, 100),
            A = degrees < 0 ? degrees + 360 : degrees,
            N = boss.Arms,
        };
    }

    private static SnapshotVault? ToVault(WorldVault? vault, DateTimeOffset now)
        => vault is null
            ? null
            : new SnapshotVault
            {
                Guid = vault.Id,
                X = (int)Math.Round(vault.X),
                Y = (int)Math.Round(vault.Y),
                S = (int)Math.Round(vault.Size),
                Hp = (int)Math.Clamp(Math.Round(vault.Hp * 100.0 / Math.Max(vault.MaxHp, 1)), 1, 100),
                T = MillisecondsUntil(vault.EndsAt, now),
            };

    private static List<SnapshotStrike>? ToStrikes(IGameState gameState, DateTimeOffset now)
    {
        if (gameState.Strikes is not { IsEmpty: false }) return null;
        return gameState.Strikes.Values.Select(strike => new SnapshotStrike
        {
            X = (int)Math.Round(strike.X),
            Y = (int)Math.Round(strike.Y),
            R = (int)Math.Round(strike.Radius),
            T = (int)Math.Max(0, Math.Round((strike.StrikesAt - now).TotalMilliseconds)),
            K = (int)strike.Kind,
            E = strike.Event,
        }).ToList();
    }

    /// <summary>The custom events of the room: the phase and the time left in it, and the circle. Null while none runs.</summary>
    private static List<SnapshotCustomEvent>? ToCustomEvents(IGameState gameState, DateTimeOffset now)
    {
        if (gameState.CustomEvents is not { IsEmpty: false } events) return null;
        return events.Values.OrderBy(running => running.Id).Select(running => new SnapshotCustomEvent
        {
            I = running.Id,
            P = now < running.OnAt ? 0 : 1,
            T = MillisecondsUntil(now < running.OnAt ? running.OnAt : running.EndsAt, now),
            A = running.HasArea
                ? new SnapshotEventArea { X = (int)Math.Round(running.X), Y = (int)Math.Round(running.Y), R = (int)Math.Round(running.Radius) }
                : null,
        }).ToList();
    }

    private static int MillisecondsUntil(DateTimeOffset moment, DateTimeOffset now)
        => (int)Math.Max(0, Math.Round((moment - now).TotalMilliseconds));

    private static List<SnapshotAbility>? ToAbilities(IPlayer player, DateTimeOffset now)
    {
        if (player.Abilities is not { Count: > 0 } abilities) return null;
        return abilities.Select(pair => new SnapshotAbility
        {
            Id = pair.Key,
            Ready = MillisecondsUntil(pair.Value.ReadyAt, now),
            Active = MillisecondsUntil(pair.Value.ActiveUntil, now),
        }).ToList();
    }

    private static List<SnapshotPowerUp>? ToPowerUps(IPlayer player, DateTimeOffset now)
    {
        if (player.PowerUps is not { Count: > 0 } powerUps) return null;
        List<SnapshotPowerUp>? told = null;
        foreach (var powerUp in powerUps)
        {
            var left = MillisecondsUntil(powerUp.EndsAt, now);
            if (left > 0) (told ??= new List<SnapshotPowerUp>(powerUps.Count)).Add(new SnapshotPowerUp { Effect = powerUp.Effect, Left = left });
        }
        return told;
    }

    private static SnapshotSnake ToSnake(IPlayer player, DateTimeOffset now) => new()
    {
        Guid = player.Guid,
        // Never the id of a bot snake as it is: it says what the snake is (BotIdentity.PublicId).
        Id = Domain.Game.Rules.BotIdentity.PublicId(player.Id),
        Name = player.Name,
        Dead = !player.IsAlive,
        Boost = player.IsBoosting,
        AutoFire = player.AutoFire,
        Score = player.Score,
        FoodsEaten = player.FoodsEaten,
        Color = player.BackgroundColor.FillColor,
        Direction = DirectionName(player.CurrentDirection),
        Perks = player.Perks.Count == 0 ? null : player.Perks.ToList(),
        PerkTiers = player.PerkTiers.Any(tier => tier > 1) ? player.PerkTiers.ToList() : null,
        Skin = string.IsNullOrEmpty(player.Skin) ? null : player.Skin,
        Glow = string.IsNullOrEmpty(player.Glow) ? null : player.Glow,
        Wears = string.IsNullOrEmpty(player.Wears) ? null : player.Wears,
        Lives = player.LivesLeft,
        Protected = player.ProtectedUntil is { } until ? MillisecondsUntil(until, now) : 0,
        Width = WidthPercent(player.WidthScale),
        Abilities = ToAbilities(player, now),
        PowerUps = ToPowerUps(player, now),
        Path = PathInSteps(player.Path),
        DeathReport = ToDeathReport(player),
    };

    private static SnapshotDeathReport? ToDeathReport(IPlayer player)
    {
        if (player.DeathReport is not Domain.Game.Entities.CollisionDeathReport report) return null;
        return new SnapshotDeathReport
        {
            Direction = DirectionName(report.VictimDirection),
            MyMass = report.VictimMass,
            MyWidth = report.VictimWidth,
            MyHead = new SnapshotPoint { X = Tenth(report.VictimHeadX), Y = Tenth(report.VictimHeadY) },
            TheirMass = report.OtherMass,
            TheirWidth = report.OtherWidth,
            TheirSegment = new SnapshotPoint { X = Tenth(report.OtherSegmentX), Y = Tenth(report.OtherSegmentY) },
            HeadHit = report.HeadHit,
        };
    }

    private static int? WidthPercent(double scale)
    {
        var percent = (int)Math.Round(scale * 100);
        return percent > 100 ? percent : null;
    }

    private static SnapshotFood ToFood(IFood food) => ToFood(food, food.Position.X, food.Position.Y);

    /// <summary>A food as it is sent, at the place given: the place it lay at when it was added or moved, which it may have left since.</summary>
    internal static SnapshotFood ToFood(IFood food, double x, double y) => new()
    {
        X = (int)Math.Round(x),
        Y = (int)Math.Round(y),
        Value = food.Value == 1 ? null : food.Value,
        Kind = food.Kind == FoodKind.Prize ? 1 : null,
        Color = food.Color.FillColor,
    };

    private static SnapshotShot ToShot(IObstacle shot) => new()
    {
        Guid = shot.Guid,
        X = Tenth(shot.CurrentPosition.X),
        Y = Tenth(shot.CurrentPosition.Y),
        Size = shot.Size,
        Owner = shot.CreatedyBy.Guid,
    };

    /// <summary>The tail in tenths, then the step to each next segment, so every number after the first two is small.</summary>
    private static List<int> PathInSteps(IList<IPointAxis> path)
    {
        var steps = new List<int>(path.Count * 2);
        int previousX = 0, previousY = 0;
        if (path is PointPath points)
        {
            foreach (var point in points.Points)
            {
                int x = InTenths(point.X), y = InTenths(point.Y);
                steps.Add(x - previousX);
                steps.Add(y - previousY);
                previousX = x;
                previousY = y;
            }
            return steps;
        }
        foreach (var point in path)
        {
            int x = InTenths(point.X), y = InTenths(point.Y);
            steps.Add(x - previousX);
            steps.Add(y - previousY);
            previousX = x;
            previousY = y;
        }
        return steps;
    }

    private static int InTenths(double value) => (int)Math.Round(value * 10, MidpointRounding.AwayFromZero);

    private static double Tenth(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);

    /// <summary>The names the client knows: left, up, right, down, angular.</summary>
    private static string DirectionName(Direction direction)
        => (uint)direction < (uint)DirectionNames.Length ? DirectionNames[(int)direction] : NameOf(direction);

    private static string NameOf(Direction direction) => char.ToLowerInvariant(direction.ToString()[0]) + direction.ToString()[1..];

    /// <summary>The names, made once: a snapshot names the direction of every snake, 30 times a second.</summary>
    private static readonly string[] DirectionNames = NamesByValue();

    private static string[] NamesByValue()
    {
        var values = Enum.GetValues<Direction>();
        var names = new string[values.Length == 0 ? 0 : values.Max(value => (int)value) + 1];
        for (var index = 0; index < names.Length; index++) names[index] = NameOf((Direction)index);
        return names;
    }
}
