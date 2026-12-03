using System.Collections.Concurrent;
using Domain.Game.Rules;
using Domain.Game.Settings;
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
    /// <summary>The most decisions a bot can have made and not acted on yet: it thinks about as often as it reacts.</summary>
    private const int MostPending = 4;
    /// <summary>How long what a bot knows of its own cooldown perks is kept before it is worked out again.</summary>
    private static readonly TimeSpan AbilitiesKept = TimeSpan.FromSeconds(5);

    private readonly LiveSettings<BotOptions> _options;
    private readonly LiveSettings<BotBrainOptions> _brain;
    private readonly BotBrain _thinker;
    private readonly IGameStateService _gameStates;
    private readonly IPlayerRoomService _playerRooms;
    private readonly IOptions<SnakeConfiguration> _snake;
    private readonly LiveSettings<SnakeRulesOptions> _rules;
    private readonly LiveSettings<RoomMapOptions> _roomMap;
    private readonly PerkRules? _perks;
    private readonly ShotCostRules _shotCost;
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

    /// <summary>
    /// What a bot has in mind: its personality, its own random numbers, what it keeps from one thought to the next, when it thinks again,
    /// and the decisions it made and has not acted on yet (it acts a reaction time after it sees). Only the loop of its room touches it.
    /// </summary>
    private sealed class BotMind(BotSkill skill, BotDice dice, double heading, DateTimeOffset now)
    {
        private readonly BotDecision[] _pending = new BotDecision[MostPending];
        private readonly DateTimeOffset[] _due = new DateTimeOffset[MostPending];
        private int _first;
        private int _count;

        public BotSkill Skill { get; } = skill;
        public BotDice Dice = dice;
        public BotMemory Memory { get; set; } = BotMemory.Fresh(heading);
        public DateTimeOffset NextThinkAt { get; set; } = now;

        /// <summary>Its cooldown perks as last worked out, and when and for how many of them: they change seldom (a new perk, a tier).</summary>
        public IReadOnlyList<AbilitySpec> Abilities { get; set; } = [];
        public int AbilitiesCount { get; set; }
        public DateTimeOffset AbilitiesAt { get; set; }

        /// <summary>The shots one pull of its trigger fires (a volley, times the volleys of a burst) as last worked out, for how many foods eaten, and when.</summary>
        public int ShotsPerPull { get; set; } = 1;
        public int ShotsPerPullFoods { get; set; } = -1;
        public DateTimeOffset ShotsPerPullAt { get; set; }

        /// <summary>Keeps a decision to act on at a moment; with too many waiting, the oldest is dropped.</summary>
        public void Plan(BotDecision decision, DateTimeOffset at)
        {
            if (_count == MostPending) (_first, _count) = ((_first + 1) % MostPending, _count - 1);
            var slot = (_first + _count) % MostPending;
            (_pending[slot], _due[slot]) = (decision, at);
            _count++;
        }

        /// <summary>The oldest decision whose moment has come, taken out; false when none has.</summary>
        public bool TryTakeDue(DateTimeOffset now, out BotDecision decision)
        {
            decision = default;
            if (_count == 0 || _due[_first] > now) return false;
            decision = _pending[_first];
            (_first, _count) = ((_first + 1) % MostPending, _count - 1);
            return true;
        }
    }

    /// <param name="random">Numbers in [0, 1) for names, the seed of each bot and the mass of the ones that fill a room; the shared random generator when left out.</param>
    /// <param name="reserved">Names no bot plays under (the ones accounts have); none when left out.</param>
    /// <param name="accounts">The account each bot name plays on; none when left out, and then bots play as guests do.</param>
    /// <param name="rules">The rules of the snakes in force, for the range of a shot and the boost speed; the defaults when left out.</param>
    /// <param name="perks">The perks, for the cooldown perks a bot has; none when left out, and then bots never use them.</param>
    /// <param name="roomMap">The map rules in force, for how far a shot flies in a room; the defaults when left out.</param>
    /// <param name="options">The bot settings in force (<c>bots.*</c>), read at every call, so a change counts from the next tick.</param>
    /// <param name="botBrain">The constants of the brain in force (<c>botBrain.*</c>): how far a bot sees and how its personality is drawn; the defaults when left out.</param>
    public BotRunner(LiveSettings<BotOptions> options, BotBrain brain, IGameStateService gameStates, IPlayerRoomService playerRooms,
        IOptions<SnakeConfiguration> snake, TimeProvider time, Func<double>? random = null, ReservedNames? reserved = null, BotAccounts? accounts = null,
        LiveSettings<SnakeRulesOptions>? rules = null, PerkRules? perks = null, LiveSettings<RoomMapOptions>? roomMap = null,
        LiveSettings<BotBrainOptions>? botBrain = null)
    {
        _roomMap = roomMap ?? new LiveSettings<RoomMapOptions>(new RoomMapOptions());
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(gameStates);
        ArgumentNullException.ThrowIfNull(playerRooms);
        ArgumentNullException.ThrowIfNull(snake);
        ArgumentNullException.ThrowIfNull(time);
        _options = options;
        _brain = botBrain ?? new LiveSettings<BotBrainOptions>(BotBrainOptions.Defaults);
        _thinker = brain;
        _gameStates = gameStates;
        _playerRooms = playerRooms;
        _snake = snake;
        _rules = rules ?? new LiveSettings<SnakeRulesOptions>(new SnakeRulesOptions());
        _perks = perks;
        _shotCost = new ShotCostRules(_rules);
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
            : _options.Current.BotsWanted(people, _playerRooms.CapacityOf(room), _playerRooms.ServerCapacity);

    /// <summary>Forgets a room that was closed.</summary>
    public void Forget(Guid roomId) => _rooms.TryRemove(roomId, out _);

    private static void ForgetMindsOfTheGone(RoomBots room, IReadOnlyList<IPlayer> bots)
    {
        var here = bots.Select(bot => bot.Guid).ToHashSet();
        foreach (var gone in room.Minds.Keys.Where(id => !here.Contains(id)).ToArray()) room.Minds.Remove(gone);
    }

    /// <summary>
    /// A public room, a private one when the settings say so, and a private one whose host asked for bots. None with bots off, and never
    /// a survival room (docs/SURVIVAL_MODE.md): no snake that is not a person plays there.
    /// </summary>
    private bool MayHaveBots(IRoom room)
        => _options.Current.Enabled && !room.GameplayOf().IsSurvival && (!room.IsPrivate || _options.Current.InPrivateRooms || OpenBots.Asked(room) > 0);

    private bool HasLingered(RoomBots room, DateTimeOffset now)
        => room.EmptySince is { } since && now - since >= TimeSpan.FromSeconds(_options.Current.LingerSeconds);

    /// <summary>Notes whether people are in the room. A room seen for the first time waits one interval for its first bot.</summary>
    private RoomBots Seen(IRoom room, int people, DateTimeOffset now)
    {
        var known = _rooms.GetOrAdd(room.Guid, _ => new RoomBots(now.AddSeconds(_options.Current.SpawnIntervalSeconds)));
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
        if (_options.Current.FillAtOnce && !room.Filled)
        {
            await FillAsync(gameState, room, wanted - bots, now, cancellationToken);
            return;
        }
        if (now < room.NextSpawnAt || bots >= wanted) return;
        room.NextSpawnAt = now.AddSeconds(_options.Current.SpawnIntervalSeconds);
        await SpawnAsync(gameState, room, now, cancellationToken);
    }

    /// <summary>
    /// The first person in a room finds it running: every bot it should have comes in at once, each with the mass of a snake that
    /// played a while. Once per stay: after it, bots come one at a time.
    /// </summary>
    private async Task FillAsync(IGameState gameState, RoomBots room, int missing, DateTimeOffset now, CancellationToken cancellationToken)
    {
        room.Filled = true;
        room.NextSpawnAt = now.AddSeconds(_options.Current.SpawnIntervalSeconds);
        for (var coming = 0; coming < missing; coming++)
        {
            var bot = await SpawnAsync(gameState, room, now, cancellationToken);
            if (bot is not null) bot.Score = (long)(_random() * (Math.Max(0, _options.Current.MaxStartScore) + 1));
        }
    }

    /// <summary>
    /// Brings one bot of <paramref name="difficulty"/> into the room at once, whatever the room asks for, under a name nobody there plays
    /// under. It plays like any other bot until it dies, and is not replaced. For trials of bots against each other (<c>BotPlayTests</c>).
    /// </summary>
    public async Task<IPlayer?> AddAsync(IGameState gameState, BotDifficulty difficulty, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var now = _time.GetUtcNow();
        var people = gameState.Players.Values.Count(player => !BotIdentity.IsBot(player.Id));
        return await SpawnAsync(gameState, Seen(gameState.Room, people, now), now, cancellationToken, difficulty);
    }

    private async Task<IPlayer?> SpawnAsync(
        IGameState gameState, RoomBots room, DateTimeOffset now, CancellationToken cancellationToken, BotDifficulty? difficulty = null)
    {
        var open = OpenBots.Asked(gameState.Room) > 0;
        var name = open ? FreeOpenName(gameState) : FreeName(gameState);
        var bot = await _gameStates.CreatePlayerInRoom(BotIdentity.NewId(), name, gameState.Room.Guid, cancellationToken);
        if (bot is null) return null;
        room.Minds[bot.Guid] = NewMind(gameState.Room, bot, now, difficulty);
        // A bot that plays openly as one is in this room only: no account, so nothing it does is counted anywhere, and nothing bought.
        if (open) return bot;
        if (_accounts.IdOf(bot.Name) is Guid account) _gameStates.AttachAccount(bot, account);
        if (_accounts.LookOf(bot.Name) is { } look) (bot.Skin, bot.Glow, bot.Wears) = (look.Skin, look.Glow, look.Wears);
        // The skills of its account, as a person's: they count where a person's would, as much as the room lets them.
        if (_accounts.IdOf(bot.Name) is not null && _accounts.SkillsOf(bot.Name) is { } skills) bot.Skills = skills;
        return bot;
    }

    /// <summary>
    /// A mind for a new bot, with a seed of its own: its personality is drawn from it, of the difficulty asked for, else of the one the host
    /// picked for its open bots, else as varied as any (normal). The rest of its random numbers come from the same seed.
    /// </summary>
    private BotMind NewMind(IRoom room, IPlayer bot, DateTimeOffset now, BotDifficulty? difficulty = null)
    {
        var dice = new BotDice(BotDice.SeedFrom(_random()));
        var level = difficulty ?? (OpenBots.Asked(room) > 0 ? room.GameplayOf().BotDifficulty : BotDifficulty.Normal);
        var skill = BotDifficulties.Draw(level, ref dice, _brain.Current);
        return new BotMind(skill, dice, bot.Heading, now);
    }

    /// <summary>
    /// A name no snake of the room plays under and no account has; with all of them taken, one of them with a number. Never one of an open
    /// bot: these bots pass for people.
    /// </summary>
    private string FreeName(IGameState gameState)
    {
        var taken = gameState.Players.Values.Select(player => player.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = (_accounts.Names.Count > 0 ? _accounts.Names : _options.Current.NamesInForce()).Where(name => !OpenBots.HasName(name)).ToArray();
        if (names.Length == 0) names = BotNames.Default.ToArray();
        var free = names.Where(name => !taken.Contains(name) && !_reserved.Contains(name)).ToArray();
        return free.Length > 0 ? Pick(free) : $"{Pick(names)} {taken.Count + 1}";
    }

    /// <summary>The name of an open bot (<c>BOT_</c> and a name of the pool) no snake of the room plays under; with all taken, one with a number.</summary>
    private string FreeOpenName(IGameState gameState)
    {
        var taken = gameState.Players.Values.Select(player => player.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = _options.Current.NamesInForce().Where(name => !OpenBots.HasName(name)).Select(OpenBots.NameFor).ToArray();
        if (names.Length == 0) names = BotNames.Default.Select(OpenBots.NameFor).ToArray();
        var free = names.Where(name => !taken.Contains(name)).ToArray();
        return free.Length > 0 ? Pick(free) : $"{Pick(names)} {taken.Count + 1}";
    }

    private string Pick(IReadOnlyList<string> names) => names[Math.Min(names.Count - 1, (int)(_random() * names.Count))];

    /// <summary>
    /// Acts on the decisions whose moment has come (a bot acts a reaction time after it sees), then, when it is time, has the bot look and
    /// think again: what it decides now is acted on later.
    /// </summary>
    private async Task ThinkWhenDueAsync(IGameState gameState, RoomBots room, IPlayer bot, DateTimeOffset now)
    {
        if (!room.Minds.TryGetValue(bot.Guid, out var mind)) room.Minds[bot.Guid] = mind = NewMind(gameState.Room, bot, now);
        while (mind.TryTakeDue(now, out var due)) await ActAsync(gameState, bot, due);
        if (now < mind.NextThinkAt) return;
        var thought = _thinker.Think(ViewOf(gameState, bot, mind, now), mind.Skill, mind.Memory, ref mind.Dice);
        mind.Memory = thought.Memory;
        mind.NextThinkAt = now + thought.ThinkAgainAfter;
        mind.Plan(thought.Decision, now + thought.ReactAfter);
    }

    private async Task ActAsync(IGameState gameState, IPlayer bot, BotDecision decision)
    {
        _gameStates.SteerByPlayerId(bot.Id, decision.Angle);
        if (bot.IsBoosting != decision.Boost) _gameStates.SetBoostByPlayerId(bot.Id, decision.Boost);
        if (decision.UseAbility) _gameStates.UseAbilityByPlayerId(bot.Id);
        if (decision.Shoot && bot.ShotCooldownTicks <= 0)
            await _gameStates.Shoot(gameState, gameState.Room, bot);
    }

    private BotView ViewOf(IGameState gameState, IPlayer bot, BotMind mind, DateTimeOffset now)
    {
        var skill = mind.Skill;
        var head = ToPoint(bot.CurrentPosition);
        var room = gameState.Room;
        var rules = _rules.Current;
        var speed = _snake.Value.Speed * (double)_snake.Value.HeadSize;
        return new BotView(
            head, bot.Heading, bot.Score, WidthOf(bot), room.Width, room.Height,
            FoodsNear(gameState, head, skill.SenseRadius),
            SnakesNear(gameState, bot, head),
            HazardsNear(gameState, bot, head, out var shots),
            ZoneOf(gameState, now))
        {
            Now = now,
            Rivals = RivalsNear(gameState, bot, head, skill.SenseRadius, now),
            ShotRange = Math.Min(rules.ShotRange, RoomSizeRules.ShotRangeLimit(room.Width, room.Height, _roomMap.Current)),
            BoostSpeed = rules.BoostSpeedMultiplier,
            Speed = speed,
            ShotSpeed = 2 * speed,
            Boosting = bot.IsBoosting,
            Prize = NearestPrize(gameState, head),
            Vault = gameState.Vault is { } vault ? new BotTarget(new Point(vault.X, vault.Y), vault.Size) : null,
            Turret = gameState.Boss is { } turret ? new BotTarget(new Point(turret.X, turret.Y), turret.Size) : null,
            ShotCost = _shotCost.TotalFor(bot.Score, ShotsPerPullOf(gameState, bot, mind, now)),
            Kit = KitOf(gameState, bot, mind, now, out var dash),
            DashFactor = 1 + dash,
            Shots = shots,
            SugarRush = gameState.SugarRushEndsAt > now,
            Strikes = StrikesNear(gameState, head, now),
            BornSeconds = bot.SpawnProtectedUntil is { } born && born > now ? (born - now).TotalSeconds : 0
        };
    }

    /// <summary>
    /// How many shots one pull of its trigger fires, from the perks it has as its own HUD shows them: a volley, and the volleys of a
    /// burst after it. Worked out again only when the foods it has eaten change, or every few seconds.
    /// </summary>
    private int ShotsPerPullOf(IGameState gameState, IPlayer bot, BotMind mind, DateTimeOffset now)
    {
        if (_perks is null) return 1;
        if (mind.ShotsPerPullFoods != bot.FoodsEaten || now - mind.ShotsPerPullAt > AbilitiesKept)
        {
            var effects = _perks.EffectsFor(bot.FoodsEaten, gameState.Room, bot.GrantedPerks.ToArray(),
                bot.TierSurges.Count == 0 ? null : new Dictionary<string, int>(bot.TierSurges));
            mind.ShotsPerPull = (1 + effects.ExtraShots) * (1 + effects.BurstExtraShots);
            (mind.ShotsPerPullFoods, mind.ShotsPerPullAt) = (bot.FoodsEaten, now);
        }
        return mind.ShotsPerPull;
    }

    [ThreadStatic] private static List<BotStrike>? _strikesNear;

    /// <summary>The strikes marked near it (every player sees them), with the seconds until each falls.</summary>
    private List<BotStrike> StrikesNear(IGameState gameState, Point head, DateTimeOffset now)
    {
        var near = _strikesNear ??= new List<BotStrike>(8);
        near.Clear();
        foreach (var (_, strike) in gameState.Strikes)
        {
            var at = new Point(strike.X, strike.Y);
            if (IsNear(gameState.Room, head, new BotThreat(at, strike.Radius)))
                near.Add(new BotStrike(at, strike.Radius, Math.Max(0, (strike.StrikesAt - now).TotalSeconds)));
        }
        return near;
    }

    /// <summary>
    /// Its cooldown perks that are ready now, as its own HUD shows them. Which perks it has is worked out again only when their number
    /// changes, or every few seconds (a tier makes the vacuum reach farther); in between it reads when each is ready.
    /// </summary>
    /// <param name="dash">How much faster a dash of its own that is on makes it go (0.8 is 1.8 times as fast); 0 while none is.</param>
    private BotKit KitOf(IGameState gameState, IPlayer bot, BotMind mind, DateTimeOffset now, out double dash)
    {
        dash = 0;
        if (_perks is null || bot.Abilities.Count == 0) return default;
        if (mind.AbilitiesCount != bot.Abilities.Count || now - mind.AbilitiesAt > AbilitiesKept)
        {
            mind.Abilities = _perks.AbilitiesFor(bot.FoodsEaten, gameState.Room, bot.GrantedPerks.ToArray(),
                bot.TierSurges.Count == 0 ? null : new Dictionary<string, int>(bot.TierSurges));
            (mind.AbilitiesCount, mind.AbilitiesAt) = (bot.Abilities.Count, now);
        }
        var (shield, dashes, heal, vacuum, reach) = (false, false, false, false, 0.0);
        for (var index = 0; index < mind.Abilities.Count; index++)
        {
            var ability = mind.Abilities[index];
            var known = bot.Abilities.TryGetValue(ability.PerkId, out var timer);
            if (known && ability.Effect == PerkEffect.Dash && timer.ActiveUntil > now) dash = Math.Max(dash, ability.Amount);
            if (known && timer.ReadyAt > now) continue;
            switch (ability.Effect)
            {
                case PerkEffect.ShieldBurst: shield = true; break;
                case PerkEffect.Dash: dashes = true; break;
                case PerkEffect.HealPulse: heal = true; break;
                case PerkEffect.VacuumBurst: (vacuum, reach) = (true, Math.Max(reach, ability.Amount)); break;
            }
        }
        return new BotKit(shield, dashes, heal, vacuum, reach);
    }

    /// <summary>The zone as every player is shown it: where, how far it reaches now and once closed, whether it is only announced, and for how long.</summary>
    private static BotZone? ZoneOf(IGameState gameState, DateTimeOffset now)
        => gameState.Zone is { } zone
            ? new BotZone(new Point(zone.X, zone.Y), zone.Radius, zone.FinalRadius, zone.Phase == WorldZonePhase.Warning,
                Math.Max(0, (zone.PhaseEndsAt - now).TotalSeconds))
            : null;

    [ThreadStatic] private static List<IFood>? _prizes;

    /// <summary>The prize nearest to the head, wherever it is: the compass of every player points at it.</summary>
    private static Point? NearestPrize(IGameState gameState, Point head)
    {
        if (gameState.Foods is not Entities.FoodField field) return null;
        var prizes = _prizes ??= new List<IFood>(4);
        prizes.Clear();
        field.Prizes(prizes);
        Point? nearest = null;
        var nearestDistance = double.MaxValue;
        var room = gameState.Room;
        foreach (var prize in prizes)
        {
            var (x, y) = (Gap(prize.Position.X - head.X, room.Width), Gap(prize.Position.Y - head.Y, room.Height));
            var distance = x * x + y * y;
            if (distance >= nearestDistance) continue;
            nearest = ToPoint(prize.Position);
            nearestDistance = distance;
        }
        return nearest;
    }

    private double WidthOf(IPlayer player) => _snake.Value.HeadSize * Math.Max(1, player.WidthScale);

    [ThreadStatic] private static List<IFood>? _foodsNear;
    [ThreadStatic] private static List<BotFood>? _foodsSeen;
    [ThreadStatic] private static List<BotThreat>? _threatsNear;
    [ThreadStatic] private static List<BotThreat>? _hazardsNear;
    [ThreadStatic] private static List<BotRival>? _rivalsNear;
    [ThreadStatic] private static List<BotShot>? _shotsNear;

    /// <summary>
    /// The foods a bot can sense, and some a little farther (the brain measures): read from the cells around its head, on both sides
    /// of an edge of the world when it is near one, instead of every food of the room for every thought of every bot. The list is
    /// shared by the thoughts of the bots of a thread, one after the other: the brain reads it before the next bot looks.
    /// </summary>
    private static List<BotFood> FoodsNear(IGameState gameState, Point head, double radius)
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
        var seen = _foodsSeen ??= new List<BotFood>(128);
        seen.Clear();
        for (var index = 0; index < foods.Count; index++) seen.Add(new BotFood(ToPoint(foods[index].Position), foods[index].Value));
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

    private List<BotThreat> SnakesNear(IGameState gameState, IPlayer bot, Point head)
    {
        var room = gameState.Room;
        var near = _threatsNear ??= new List<BotThreat>(128);
        near.Clear();
        foreach (var (_, other) in gameState.Players)
        {
            if (!other.IsAlive || other.Guid == bot.Guid) continue;
            var width = WidthOf(other);
            var reach = _brain.Current.SightRadius + width;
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
            AddWayOf(room, head, other, near);
        }
        return near;
    }

    /// <summary>
    /// The heads of the other snakes within what the bot senses, with what a person sees of each on the screen: where it goes, how big it
    /// is, whether it boosts, whether the ring of a protection blinks round it, whether the mark of a bounty is over it. Nothing of its perks
    /// or cooldowns.
    /// </summary>
    private List<BotRival> RivalsNear(IGameState gameState, IPlayer bot, Point head, double radius, DateTimeOffset now)
    {
        var room = gameState.Room;
        var near = _rivalsNear ??= new List<BotRival>(16);
        near.Clear();
        foreach (var (_, other) in gameState.Players)
        {
            if (!other.IsAlive || other.Guid == bot.Guid) continue;
            var at = ToPoint(other.CurrentPosition);
            if (Gap(at.X - head.X, room.Width) > radius || Gap(at.Y - head.Y, room.Height) > radius) continue;
            near.Add(new BotRival(other.Guid, at, other.Heading, other.Score, WidthOf(other), other.IsBoosting, other.ProtectedUntil > now,
                gameState.Bounty?.Target == other.Guid));
        }
        return near;
    }

    /// <summary>The last point of a path, tail first, is the head.</summary>
    private static BotSnakePart PartAt(int index, int count) => index == count - 1 ? BotSnakePart.Head : BotSnakePart.Body;

    /// <summary>Where the head of a snake will be: a bot keeps out of its way, not only off its body.</summary>
    private void AddWayOf(IRoom room, Point head, IPlayer snake, List<BotThreat> into)
    {
        var (at, width) = (ToPoint(snake.CurrentPosition), WidthOf(snake));
        var (cos, sin) = (Math.Cos(snake.Heading), Math.Sin(snake.Heading));
        var brain = _brain.Current;
        for (var step = 1; step <= brain.HeadWaySteps; step++)
        {
            var heads = step * brain.HeadWayStepHeads;
            var threat = new BotThreat(new Point(at.X + cos * heads * width, at.Y + sin * heads * width), width, BotSnakePart.Way);
            if (IsNear(room, head, threat)) into.Add(threat);
        }
    }

    /// <summary>A shot and where it is going: a bot gets out of its line, it does not wait for it.</summary>
    private void AddWayOf(IRoom room, Point head, IObstacle shot, List<BotThreat> into)
    {
        var (at, size) = (ToPoint(shot.CurrentPosition), (double)_snake.Value.HeadSize);
        var (dx, dy) = (shot.Direction.Axis.X, shot.Direction.Axis.Y);
        var brain = _brain.Current;
        for (var step = 0; step < brain.ShotWaySteps; step++)
        {
            var heads = step * brain.ShotWayStepHeads;
            var threat = new BotThreat(new Point(at.X + dx * heads * size, at.Y + dy * heads * size), size);
            if (IsNear(room, head, threat)) into.Add(threat);
        }
    }

    /// <summary>What is in the way near it: the line of each shot of another, mines, strikes; and the shots themselves, with where they fly.</summary>
    private List<BotThreat> HazardsNear(IGameState gameState, IPlayer bot, Point head, out List<BotShot> shots)
    {
        var room = gameState.Room;
        var near = _hazardsNear ??= new List<BotThreat>(32);
        near.Clear();
        shots = _shotsNear ??= new List<BotShot>(16);
        shots.Clear();
        foreach (var (_, shot) in gameState.Obstacles)
        {
            if (shot.CreatedyBy.Guid == bot.Guid) continue;
            AddWayOf(room, head, shot, near);
            var at = ToPoint(shot.CurrentPosition);
            if (IsNear(room, head, new BotThreat(at, 0))) shots.Add(new BotShot(at, shot.Direction.Axis.X, shot.Direction.Axis.Y));
        }
        foreach (var (_, mine) in gameState.Mines) AddIfNear(room, head, new BotThreat(new Point(mine.X, mine.Y), mine.TriggerRadius), near);
        foreach (var (_, strike) in gameState.Strikes) AddIfNear(room, head, new BotThreat(new Point(strike.X, strike.Y), strike.Radius), near);
        return near;
    }

    private void AddIfNear(IRoom room, Point head, BotThreat threat, List<BotThreat> into)
    {
        if (IsNear(room, head, threat)) into.Add(threat);
    }

    /// <summary>Close enough to matter, the short way round the world.</summary>
    private bool IsNear(IRoom room, Point head, BotThreat threat)
    {
        var reach = _brain.Current.SightRadius + threat.Radius;
        return Gap(threat.At.X - head.X, room.Width) <= reach && Gap(threat.At.Y - head.Y, room.Height) <= reach;
    }

    private static double Gap(double delta, double size)
    {
        var apart = Math.Abs(delta);
        return size > 0 ? Math.Min(apart, Math.Abs(size - apart)) : apart;
    }

    private static Point ToPoint(IPointAxis axis) => new(axis.X, axis.Y);
}
