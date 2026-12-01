using System.Collections.Concurrent;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.Options;

namespace Domain.Game.Services;

/// <summary>
/// Runs the bot snakes of a room, so nobody plays alone: while a person is in the room it brings bots in, one at a time, up to what
/// <see cref="BotOptions"/> says, and has each steer, boost and shoot as <see cref="BotBrain"/> decides. A bot is a player like any
/// other to the rules: it eats, dies and drops its mass. Bots that die are removed by the game loop like people, and replaced here.
/// Each person that joins takes the place of a bot (the smallest one leaves), and a room full of people has none.
/// When the last person has been gone for a while, the bots leave too, so an empty room costs nothing. Call it from the game loop
/// of the room, every frame, like <see cref="TurretRunner"/>: it reads and changes the room, so it must run where the simulation does.
/// </summary>
public sealed class BotRunner
{
    /// <summary>What a bot sees of the others: farther than the longest lookahead and the range of a shot.</summary>
    private const double SightRadius = 460;
    private const double WanderTurn = 0.6;
    /// <summary>Where the head of another snake will be, in head sizes ahead of it: a bot keeps out of its way, not only off its body.</summary>
    private static readonly double[] HeadsAhead = [2, 4, 6];
    private static readonly double[] ShotHeadsAhead = [0, 3, 6, 9, 12, 15];

    private readonly BotOptions _options;
    private readonly BotBrain _brain;
    private readonly IGameStateService _gameStates;
    private readonly IPlayerRoomService _playerRooms;
    private readonly IOptions<SnakeConfiguration> _snake;
    private readonly TimeProvider _time;
    private readonly Func<double> _random;
    private readonly ReservedNames _reserved;
    private readonly BotAccounts _accounts;
    private readonly ConcurrentDictionary<Guid, RoomBots> _rooms = new();

    /// <summary>
    /// What is kept for a room: when the next bot may come in, since when no person is in it (null while one is), and what each of
    /// its bots has in mind. Only the loop of the room touches it.
    /// </summary>
    private sealed class RoomBots(DateTimeOffset nextSpawnAt)
    {
        public DateTimeOffset NextSpawnAt { get; set; } = nextSpawnAt;
        public DateTimeOffset? EmptySince { get; set; }
        /// <summary>Whether the room got its bots at once already; from then on they come one at a time.</summary>
        public bool Filled { get; set; }
        public Dictionary<Guid, BotMind> Minds { get; } = new();
    }

    private sealed record BotMind(BotSkill Skill, DateTimeOffset NextThinkAt, double Wander);

    /// <param name="random">Numbers in [0, 1) for names, skills and wandering; the shared random generator when left out.</param>
    /// <param name="reserved">Names no bot plays under (the ones accounts have); none when left out.</param>
    /// <param name="accounts">The account each bot name plays on; none when left out, and then bots play as guests do.</param>
    public BotRunner(BotOptions options, BotBrain brain, IGameStateService gameStates, IPlayerRoomService playerRooms,
        IOptions<SnakeConfiguration> snake, TimeProvider time, Func<double>? random = null, ReservedNames? reserved = null, BotAccounts? accounts = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(gameStates);
        ArgumentNullException.ThrowIfNull(playerRooms);
        ArgumentNullException.ThrowIfNull(snake);
        ArgumentNullException.ThrowIfNull(time);
        _options = options;
        _brain = brain;
        _gameStates = gameStates;
        _playerRooms = playerRooms;
        _snake = snake;
        _time = time;
        _random = random ?? Random.Shared.NextDouble;
        _reserved = reserved ?? new ReservedNames();
        _accounts = accounts ?? new BotAccounts();
    }

    public async Task UpdateAsync(IGameState gameState, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var now = _time.GetUtcNow();
        var bots = gameState.Players.Values.Where(player => BotIdentity.IsBot(player.Id)).ToArray();
        var people = gameState.Players.Count - bots.Length;
        var room = Seen(gameState.Room, people, now);
        if (!MayHaveBots(gameState.Room) || HasLingered(room, now))
        {
            await RemoveAsync(gameState, bots);
            return;
        }
        bots = await RemoveNamesakesAsync(gameState, bots);
        ForgetMindsOfTheGone(room, bots);
        var wanted = Wanted(gameState.Room, people);
        var staying = await RetireSurplusAsync(gameState, bots, people, wanted);
        await SpawnWhenDueAsync(gameState, room, staying.Count, people, wanted, now, cancellationToken);
        foreach (var bot in staying.Where(bot => bot.IsAlive))
            await ThinkWhenDueAsync(gameState, room, bot, now);
    }

    /// <summary>
    /// With more bots than the people in the room leave place for, the smallest ones leave: a person that joins takes the place of
    /// a bot at once. Not while nobody is there: the bots that linger are the ones a player comes back to. Returns the bots that stay.
    /// </summary>
    private async Task<IReadOnlyList<IPlayer>> RetireSurplusAsync(IGameState gameState, IReadOnlyList<IPlayer> bots, int people, int wanted)
    {
        if (people == 0 || bots.Count <= wanted) return bots;
        var bySize = bots.OrderByDescending(bot => bot.IsAlive).ThenByDescending(bot => bot.Score).ToArray();
        foreach (var leaving in bySize.Skip(wanted))
            await _gameStates.DisconnectPlayer(gameState.Room, leaving);
        return bySize.Take(wanted).ToArray();
    }

    /// <summary>
    /// A bot never plays under the name of a person in the room: when a person comes in under the name a bot has (case does not
    /// matter), the bot leaves, and the one that takes its place gets another name. Returns the bots that stay.
    /// </summary>
    private async Task<IPlayer[]> RemoveNamesakesAsync(IGameState gameState, IPlayer[] bots)
    {
        if (bots.Length == 0) return bots;
        var people = gameState.Players.Values.Where(player => !BotIdentity.IsBot(player.Id))
            .Select(player => player.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var namesakes = bots.Where(bot => people.Contains(bot.Name)).ToArray();
        foreach (var namesake in namesakes)
            await _gameStates.DisconnectPlayer(gameState.Room, namesake);
        return namesakes.Length == 0 ? bots : bots.Except(namesakes).ToArray();
    }

    /// <summary>
    /// The bots a person finds in the room with this many people in it: the ones it has, or the ones it gets the moment someone
    /// comes in. The lobby counts them with the people, so a room reads as it plays.
    /// </summary>
    public int BotsFor(IRoom room, int people)
    {
        ArgumentNullException.ThrowIfNull(room);
        return MayHaveBots(room) ? Wanted(room, people) : 0;
    }

    /// <summary>
    /// The bots the room should hold: the ones its host asked for in a private room (<see cref="OpenBots"/>), else the ones the settings
    /// fill it with.
    /// </summary>
    private int Wanted(IRoom room, int people)
        => OpenBots.Asked(room) is > 0 and var asked
            ? OpenBots.Wanted(asked, people, _playerRooms.CapacityOf(room))
            : _options.BotsWanted(people, _playerRooms.CapacityOf(room), _playerRooms.ServerCapacity);

    /// <summary>Forgets a room that was closed.</summary>
    public void Forget(Guid roomId) => _rooms.TryRemove(roomId, out _);

    private static void ForgetMindsOfTheGone(RoomBots room, IReadOnlyList<IPlayer> bots)
    {
        var here = bots.Select(bot => bot.Guid).ToHashSet();
        foreach (var gone in room.Minds.Keys.Where(id => !here.Contains(id)).ToArray()) room.Minds.Remove(gone);
    }

    /// <summary>A public room, a private one when the settings say so, and a private one whose host asked for bots. None with bots off.</summary>
    private bool MayHaveBots(IRoom room) => _options.Enabled && (!room.IsPrivate || _options.InPrivateRooms || OpenBots.Asked(room) > 0);

    private bool HasLingered(RoomBots room, DateTimeOffset now)
        => room.EmptySince is { } since && now - since >= TimeSpan.FromSeconds(_options.LingerSeconds);

    /// <summary>Notes whether people are in the room. A room seen for the first time waits one interval for its first bot.</summary>
    private RoomBots Seen(IRoom room, int people, DateTimeOffset now)
    {
        var known = _rooms.GetOrAdd(room.Guid, _ => new RoomBots(now.AddSeconds(_options.SpawnIntervalSeconds)));
        known.EmptySince = people > 0 ? null : known.EmptySince ?? now;
        return known;
    }

    private async Task RemoveAsync(IGameState gameState, IReadOnlyList<IPlayer> bots)
    {
        _rooms.TryRemove(gameState.Room.Guid, out _);
        foreach (var bot in bots)
            await _gameStates.DisconnectPlayer(gameState.Room, bot);
    }

    /// <summary>Bots come in only while a person is there to see them; the ones already in play on while the room lingers.</summary>
    private async Task SpawnWhenDueAsync(
        IGameState gameState, RoomBots room, int bots, int people, int wanted, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (people == 0) return;
        if (_options.FillAtOnce && !room.Filled)
        {
            await FillAsync(gameState, room, wanted - bots, now, cancellationToken);
            return;
        }
        if (now < room.NextSpawnAt || bots >= wanted) return;
        room.NextSpawnAt = now.AddSeconds(_options.SpawnIntervalSeconds);
        await SpawnAsync(gameState, room, now, cancellationToken);
    }

    /// <summary>
    /// The first person in a room finds it running: every bot it should have comes in at once, each with the mass of a snake that
    /// played a while. Once per stay: after it, bots come one at a time.
    /// </summary>
    private async Task FillAsync(IGameState gameState, RoomBots room, int missing, DateTimeOffset now, CancellationToken cancellationToken)
    {
        room.Filled = true;
        room.NextSpawnAt = now.AddSeconds(_options.SpawnIntervalSeconds);
        for (var coming = 0; coming < missing; coming++)
        {
            var bot = await SpawnAsync(gameState, room, now, cancellationToken);
            if (bot is not null) bot.Score = (long)(_random() * (Math.Max(0, _options.MaxStartScore) + 1));
        }
    }

    private async Task<IPlayer?> SpawnAsync(IGameState gameState, RoomBots room, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var open = OpenBots.Asked(gameState.Room) > 0;
        var name = open ? FreeOpenName(gameState) : FreeName(gameState);
        var bot = await _gameStates.CreatePlayerInRoom(BotIdentity.NewId(), name, gameState.Room.Guid, cancellationToken);
        if (bot is null) return null;
        room.Minds[bot.Guid] = NewMind(gameState.Room, bot, now);
        // A bot that plays openly as one is in this room only: no account, so nothing it does is counted anywhere, and nothing bought.
        if (open) return bot;
        if (_accounts.IdOf(bot.Name) is Guid account) _gameStates.AttachAccount(bot, account);
        if (_accounts.LookOf(bot.Name) is { } look) (bot.Skin, bot.Glow, bot.Wears) = (look.Skin, look.Glow, look.Wears);
        return bot;
    }

    /// <summary>A mind for a new bot: of the difficulty the host picked for its open bots, else as varied as any.</summary>
    private BotMind NewMind(IRoom room, IPlayer bot, DateTimeOffset now)
    {
        var skill = OpenBots.Asked(room) > 0
            ? BotDifficulties.SkillFor(room.GameplayOf().BotDifficulty, _random(), _random(), _random())
            : BotSkill.From(_random(), _random(), _random());
        return new BotMind(skill, now, bot.Heading);
    }

    /// <summary>
    /// A name no snake of the room plays under and no account has; with all of them taken, one of them with a number. Never one of an open
    /// bot: these bots pass for people.
    /// </summary>
    private string FreeName(IGameState gameState)
    {
        var taken = gameState.Players.Values.Select(player => player.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = (_accounts.Names.Count > 0 ? _accounts.Names : _options.NamesInForce()).Where(name => !OpenBots.HasName(name)).ToArray();
        if (names.Length == 0) names = BotNames.Default.ToArray();
        var free = names.Where(name => !taken.Contains(name) && !_reserved.Contains(name)).ToArray();
        return free.Length > 0 ? Pick(free) : $"{Pick(names)} {taken.Count + 1}";
    }

    /// <summary>The name of an open bot (<c>BOT_</c> and a name of the pool) no snake of the room plays under; with all taken, one with a number.</summary>
    private string FreeOpenName(IGameState gameState)
    {
        var taken = gameState.Players.Values.Select(player => player.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = _options.NamesInForce().Where(name => !OpenBots.HasName(name)).Select(OpenBots.NameFor).ToArray();
        if (names.Length == 0) names = BotNames.Default.Select(OpenBots.NameFor).ToArray();
        var free = names.Where(name => !taken.Contains(name)).ToArray();
        return free.Length > 0 ? Pick(free) : $"{Pick(names)} {taken.Count + 1}";
    }

    private string Pick(IReadOnlyList<string> names) => names[Math.Min(names.Count - 1, (int)(_random() * names.Count))];

    private async Task ThinkWhenDueAsync(IGameState gameState, RoomBots room, IPlayer bot, DateTimeOffset now)
    {
        var mind = room.Minds.GetValueOrDefault(bot.Guid) ?? NewMind(gameState.Room, bot, now);
        if (now < mind.NextThinkAt) return;
        var wander = mind.Wander + (_random() - 0.5) * WanderTurn;
        room.Minds[bot.Guid] = mind with { NextThinkAt = now.AddMilliseconds(mind.Skill.ReactionMilliseconds), Wander = wander };
        await ActAsync(gameState, bot, mind.Skill, _brain.Decide(ViewOf(gameState, bot, wander, mind.Skill), mind.Skill));
    }

    private async Task ActAsync(IGameState gameState, IPlayer bot, BotSkill skill, BotDecision decision)
    {
        _gameStates.SteerByPlayerId(bot.Id, decision.Angle);
        if (bot.IsBoosting != decision.Boost) _gameStates.SetBoostByPlayerId(bot.Id, decision.Boost);
        if (decision.ShotLinedUp && bot.ShotCooldownTicks <= 0 && _random() < ShotChanceOf(skill, decision))
            await _gameStates.Shoot(gameState, gameState.Room, bot);
    }

    /// <summary>How likely the bot is to shoot now: its aggression times the shot chance, and as many times more as the options say when a head is lined up.</summary>
    private double ShotChanceOf(BotSkill skill, BotDecision decision)
    {
        var chance = skill.Aggression * _options.ShotChance;
        return decision.HeadLinedUp ? Math.Min(1, chance * _options.HeadShotEagerness) : chance;
    }

    private BotView ViewOf(IGameState gameState, IPlayer bot, double wander, BotSkill skill)
    {
        var head = ToPoint(bot.CurrentPosition);
        var room = gameState.Room;
        return new BotView(
            head, bot.Heading, bot.Score, WidthOf(bot), room.Width, room.Height, wander,
            FoodsNear(gameState, head, skill.SenseRadius),
            SnakesNear(gameState, bot, head),
            HazardsNear(gameState, bot, head),
            gameState.Zone is { } zone ? new BotZone(new Point(zone.X, zone.Y), zone.Radius) : null);
    }

    private double WidthOf(IPlayer player) => _snake.Value.HeadSize * Math.Max(1, player.WidthScale);

    [ThreadStatic] private static List<IFood>? _foodsNear;
    [ThreadStatic] private static List<BotThreat>? _threatsNear;

    /// <summary>
    /// The foods a bot can sense, and some a little farther (the brain measures): read from the cells around its head, on both sides
    /// of an edge of the world when it is near one, instead of every food of the room for every thought of every bot.
    /// </summary>
    private static BotFood[] FoodsNear(IGameState gameState, Point head, double radius)
    {
        var room = gameState.Room;
        var foods = _foodsNear ??= new List<IFood>(128);
        foods.Clear();
        if (gameState.Foods is not Entities.FoodField field || room.Width <= 0 || room.Height <= 0
            || (radius + Entities.FoodField.Cell) * 2 >= room.Width || (radius + Entities.FoodField.Cell) * 2 >= room.Height)
        {
            foreach (var (_, food) in gameState.Foods) foods.Add(food);
        }
        else
        {
            for (var sideX = 0; sideX < 3; sideX++)
            {
                if (!Shift(sideX, head.X, radius, room.Width, out var shiftX)) continue;
                for (var sideY = 0; sideY < 3; sideY++)
                    if (Shift(sideY, head.Y, radius, room.Height, out var shiftY)) field.Near(head.X + shiftX, head.Y + shiftY, radius, foods);
            }
        }
        var seen = new BotFood[foods.Count];
        for (var index = 0; index < seen.Length; index++) seen[index] = new BotFood(ToPoint(foods[index].Position), foods[index].Value);
        return seen;
    }

    /// <summary>Where to look on one axis: where the head is (side 0), and one world further (1) or back (2) when it is that near the edge.</summary>
    private static bool Shift(int side, double center, double radius, double size, out double shift)
    {
        shift = side switch { 1 => size, 2 => -size, _ => 0 };
        return side switch
        {
            1 => center - radius < Entities.FoodField.Cell,
            2 => center + radius > size - Entities.FoodField.Cell,
            _ => true
        };
    }

    private BotThreat[] SnakesNear(IGameState gameState, IPlayer bot, Point head)
    {
        var room = gameState.Room;
        var near = _threatsNear ??= new List<BotThreat>(128);
        near.Clear();
        foreach (var (_, other) in gameState.Players)
        {
            if (!other.IsAlive || other.Guid == bot.Guid) continue;
            var width = WidthOf(other);
            var reach = SightRadius + width;
            if (other.Path is Entities.PointPath path)
            {
                // The box around the body tells of most snakes that no part of them is near, without a look at each segment.
                if (path.Bounds is { } bounds && bounds.IsWithin(head.X, head.Y, reach, reach, room.Width, room.Height))
                    for (var index = 0; index < path.Points.Length; index++)
                    {
                        var threat = new BotThreat(path.Points[index], width, PartAt(index, path.Points.Length));
                        if (IsNear(room, head, threat)) near.Add(threat);
                    }
            }
            else
            {
                for (var index = 0; index < other.Path.Count; index++)
                {
                    var threat = new BotThreat(ToPoint(other.Path[index]), width, PartAt(index, other.Path.Count));
                    if (IsNear(room, head, threat)) near.Add(threat);
                }
            }
            foreach (var threat in WayOf(other))
                if (IsNear(room, head, threat)) near.Add(threat);
        }
        return near.ToArray();
    }

    /// <summary>The last point of a path, tail first, is the head.</summary>
    private static BotSnakePart PartAt(int index, int count) => index == count - 1 ? BotSnakePart.Head : BotSnakePart.Body;

    private IEnumerable<BotThreat> WayOf(IPlayer snake)
    {
        var (head, width) = (ToPoint(snake.CurrentPosition), WidthOf(snake));
        var (cos, sin) = (Math.Cos(snake.Heading), Math.Sin(snake.Heading));
        return HeadsAhead.Select(heads => new BotThreat(new Point(head.X + cos * heads * width, head.Y + sin * heads * width), width, BotSnakePart.Way));
    }

    /// <summary>A shot and where it is going: a bot gets out of its line, it does not wait for it.</summary>
    private IEnumerable<BotThreat> WayOf(IObstacle shot)
    {
        var (at, size) = (ToPoint(shot.CurrentPosition), (double)_snake.Value.HeadSize);
        var (dx, dy) = (shot.Direction.Axis.X, shot.Direction.Axis.Y);
        return ShotHeadsAhead.Select(heads => new BotThreat(new Point(at.X + dx * heads * size, at.Y + dy * heads * size), size));
    }

    private BotThreat[] HazardsNear(IGameState gameState, IPlayer bot, Point head)
    {
        var shots = gameState.Obstacles.Values
            .Where(shot => shot.CreatedyBy.Guid != bot.Guid)
            .SelectMany(WayOf);
        var mines = gameState.Mines.Values.Select(mine => new BotThreat(new Point(mine.X, mine.Y), mine.TriggerRadius));
        var strikes = gameState.Strikes.Values.Select(strike => new BotThreat(new Point(strike.X, strike.Y), strike.Radius));
        var boss = gameState.Boss is { } turret ? new[] { new BotThreat(new Point(turret.X, turret.Y), turret.Size) } : [];
        return shots.Concat(mines).Concat(strikes).Concat(boss).Where(threat => IsNear(gameState.Room, head, threat)).ToArray();
    }

    /// <summary>Close enough to matter, the short way round the world.</summary>
    private static bool IsNear(IRoom room, Point head, BotThreat threat)
    {
        var reach = SightRadius + threat.Radius;
        return Gap(threat.At.X - head.X, room.Width) <= reach && Gap(threat.At.Y - head.Y, room.Height) <= reach;
    }

    private static double Gap(double delta, double size)
    {
        var apart = Math.Abs(delta);
        return size > 0 ? Math.Min(apart, Math.Abs(size - apart)) : apart;
    }

    private static Point ToPoint(IPointAxis axis) => new(axis.X, axis.Y);
}
