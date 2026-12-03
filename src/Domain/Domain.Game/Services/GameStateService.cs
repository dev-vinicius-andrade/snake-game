using System.Collections.Concurrent;
using Domain.Game.Entities;
using Domain.Game.Extensions;
using Domain.Game.Helpers;
using Domain.Game.Rules;
using Domain.Game.Scripting;
using Domain.Game.Settings;
using Domain.Game.Stats;
using Library.Commons.Game.Domain.Constants;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Exceptions;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.Options;
using Color = Domain.Game.Entities.Color;

namespace Domain.Game.Services;

public partial class GameStateService : IGameStateService
{
    /// <summary>The colour of the food a boss drops.</summary>
    private const string BossRewardColor = "#ffd23f";

    private readonly IPlayerService _playerService;
    private readonly IPlayerRoomService _playerRoomService;
    private readonly IRoomsService _roomsService;
    private readonly ConcurrentDictionary<Guid, IGameState> _gameState;
    private readonly IOptions<SnakeConfiguration> _snakeConfiguration;
    private readonly IOptions<ServerConfiguration> _serverConfiguration;
    private readonly ITrackableIdGeneratorService _trackableIdGeneratorService;
    private readonly IKnowDirectionsService _knowDirectionsService;
    private readonly IPointAxisServices _pointAxisServices;
    private readonly ITickRateService _tickRateService;
    private readonly IObstacleService _obstacleService;
    private readonly SnakeSizeRules _snakeSizeRules;
    private readonly SnakeCollisionRules _snakeCollisionRules;
    private readonly DeathDropRules _deathDropRules;
    private readonly SnakeBodyRules _snakeBodyRules;
    private readonly BodyShotRules _bodyShotRules;
    private readonly BoostRules _boostRules;
    private readonly ShotCostRules _shotCost;
    private readonly MassDamageRules _massDamage;
    private readonly LiveSettings<SnakeRulesOptions> _rulesOptions;
    private readonly ShotCooldownRules _shotCooldownRules;
    private readonly HeadingRules _headingRules;
    private readonly PerkRules _perkRules;
    private readonly SpawnRules _spawnRules;
    private readonly LiveSettings<FoodOptions> _food;
    private readonly LiveSettings<RoomMapOptions> _roomMap;
    /// <summary>The numbers of the skill tree in force (<see cref="SkillTree.Of"/>), changed live with the gameplay config.</summary>
    private readonly LiveSettings<SkillTreeSettings> _skillTree;
    private readonly TimeProvider _clock;
    private readonly Random _random = Random.Shared;

    /// <summary>What a player's perks did when last worked out, kept for a moment: scripts are not asked 60 times a second.</summary>
    private readonly ConcurrentDictionary<Guid, (DateTimeOffset At, PerkEffects Effects)> _scriptedEffects = new();
    /// <summary>How long what a player's perk scripts said is used again before they are asked anew. Engine timing that spares the scripts, not a rule.</summary>
    private static readonly TimeSpan ScriptedEffectsLifetime = TimeSpan.FromMilliseconds(250);

    /// <summary>What a script needs to know about a snake's life: when it began, whom it killed, and what the scripts remember.</summary>
    private sealed class SnakeLife(DateTimeOffset spawnedAt)
    {
        public DateTimeOffset SpawnedAt { get; } = spawnedAt;
        public int Kills { get; set; }
        public int Turrets { get; set; }
        public int Vaults { get; set; }
        public int Prizes { get; set; }
        public int Bounties { get; set; }
        public ScriptStates States { get; } = new();
    }

    private readonly ConcurrentDictionary<Guid, SnakeLife> _lives = new();

    private readonly IStatsReporter? _statsReporter;
    private readonly IScoreReporter? _scoreReporter;
    /// <summary>The highest mass each snake still playing has had in its life, people and bots, with or without an account.</summary>
    private readonly ConcurrentDictionary<Guid, long> _peakScores = new();
    /// <summary>What is left of the snakes that died, by the dead snake: who ate how much of it, to tell who ate one whole.</summary>
    private readonly ConcurrentDictionary<Guid, Remains> _remains = new();

    /// <summary>
    /// Remains kept track of at a time; past it the tracking is dropped, which only costs a count nobody may ever reach. A safety limit on memory;
    /// how many pellets make a whole snake is the setting <c>snakeRules.wholeSnakeLeastPellets</c>.
    /// </summary>
    private const int MaxRemainsTracked = 2000;

    private sealed class Remains(int pellets)
    {
        public int Pellets { get; } = pellets;
        public int Left { get; set; } = pellets;
        public Dictionary<Guid, int> EatenBy { get; } = new();
    }
    /// <summary>The stats of the lives of signed-in snakes still playing. Guests are never in here.</summary>
    private readonly ConcurrentDictionary<Guid, LifeStats> _lifeStats = new();
    /// <summary>The stats of lives that ended, waiting for the player to be removed to be reported.</summary>
    private readonly ConcurrentDictionary<Guid, LifeStatsReport> _finishedStats = new();

    public GameStateService(
        IOptions<ServerConfiguration> serverConfiguration,
        IOptions<SnakeConfiguration> snakeConfiguration,
        IPlayerService playerService,
        IPlayerRoomService playerRoomService,
        IRoomsService roomsService,
        ConcurrentDictionary<Guid, IGameState> gameState,
        ITrackableIdGeneratorService trackableIdGeneratorService,
        IKnowDirectionsService knowDirectionsService,
        IPointAxisServices pointAxisServices,
        ITickRateService tickRateService, IObstacleService obstacleService,
        SnakeSizeRules snakeSizeRules, SnakeCollisionRules snakeCollisionRules, DeathDropRules deathDropRules,
        SnakeBodyRules snakeBodyRules, BodyShotRules bodyShotRules,
        BoostRules boostRules, MassDamageRules massDamage, LiveSettings<SnakeRulesOptions> rulesOptions,
        ShotCooldownRules shotCooldownRules, HeadingRules headingRules, PerkRules perkRules,
        TimeProvider? clock = null,
        IStatsReporter? statsReporter = null,
        IScoreReporter? scoreReporter = null,
        LiveSettings<SurvivalOptions>? survival = null,
        ShotCostRules? shotCost = null,
        LiveSettings<FoodOptions>? food = null,
        LiveSettings<RoomMapOptions>? roomMap = null,
        LiveSettings<SpawnOptions>? spawn = null,
        LiveSettings<SkillTreeSettings>? skillTree = null,
        RuleMoments? ruleMoments = null,
        WorldEventRules? worldEvents = null)
    {
        _ruleMoments = ruleMoments;
        _worldEvents = worldEvents;
        _shotCost = shotCost ?? new ShotCostRules(rulesOptions);
        _food = food ?? new LiveSettings<FoodOptions>(new FoodOptions());
        _roomMap = roomMap ?? new LiveSettings<RoomMapOptions>(new RoomMapOptions());
        _spawnRules = new SpawnRules(spawn ?? new LiveSettings<SpawnOptions>(new SpawnOptions()));
        _swarmRules = new SwarmRules(survival ?? new LiveSettings<SurvivalOptions>(new SurvivalOptions()), Random.Shared.NextDouble);
        _skillTree = skillTree ?? new LiveSettings<SkillTreeSettings>(SkillTreeSettings.Defaults);
        _swarmDropColor = new Color(_swarmRules.Options.DropColor, _swarmRules.Options.DropColor);
        _perkRules = perkRules;
        _clock = clock ?? TimeProvider.System;
        _statsReporter = statsReporter;
        _scoreReporter = scoreReporter;
        _shotCooldownRules = shotCooldownRules;
        _headingRules = headingRules;
        _snakeBodyRules = snakeBodyRules;
        _bodyShotRules = bodyShotRules;
        _boostRules = boostRules;
        _massDamage = massDamage;
        _rulesOptions = rulesOptions;
        _snakeSizeRules = snakeSizeRules;
        _snakeCollisionRules = snakeCollisionRules;
        _deathDropRules = deathDropRules;
        _playerService = playerService;
        _playerRoomService = playerRoomService;
        _roomsService = roomsService;
        _gameState = gameState;

        _snakeConfiguration = snakeConfiguration;
        _trackableIdGeneratorService = trackableIdGeneratorService;
        _knowDirectionsService = knowDirectionsService;
        _serverConfiguration = serverConfiguration;
        _pointAxisServices = pointAxisServices;
        _tickRateService = tickRateService;
        _obstacleService = obstacleService;
    }

    public async Task<IPlayer?> CreatePlayerInRoom(string playerId, string nickname, Guid roomId,
        CancellationToken cancellationToken = default)
    {
        var directions = KnownDirections();
        if (directions.Count == 0)
            return null;
        var room = _roomsService.GetRoom(_trackableIdGeneratorService.Generate(roomId));
        if (room is null)
            return null;
        var gameState = CreateGameState(room);
        var world = SpawnWorldOf(gameState);
        var spot = _spawnRules.PickSpot(world, _random.NextDouble);
        var way = directions[_spawnRules.PickHeading(world, spot, directions.Select(direction => ToPoint(direction.Value)).ToArray(), _random.NextDouble)];
        var initialDirection = _playerService.CreateDirection(way.Key, way.Value);
        var playerColor = GetAvailableColor(room);
        var initialPosition = new PointAxis { X = spot.X, Y = spot.Y };
        var initialPaths = WrapInto(room, GenerateInitialPath(initialPosition, initialDirection.Axis));
        var player = _playerService.Create(playerId, nickname, playerColor, initialDirection, initialPosition, initialPaths);
        player.CurrentDirection = way.Key;
        player.Heading = player.TargetHeading = _headingRules.AngleOf(initialDirection.Axis.X, initialDirection.Axis.Y);
        ProtectNewborn(player);
        if (room.GameplayOf().IsSurvival) BeginSurvivalLife(gameState, player);
        _playerService.Save(player);
        if (!gameState.Players.ContainsKey(player.Guid))
            gameState.Players.Add(player.Guid, player);
        NoteBorn(gameState, player);
        return !_playerRoomService.ConnectPlayer(player, room) ? null : player;
    }

    public IGameState CreateGameState(IRoom room)
    {
        if (_gameState.TryGetValue(room.Guid, out var gameState)) return gameState;
        gameState = new GameState(room);


        _gameState.TryAdd(room.Guid, gameState);
        return gameState;
    }

    public bool ChangeDirectionByPlayerId(string playerConnectionId, Direction? direction = null)
    {
        if (direction is null or Direction.Angular) return false;
        var player = _playerService.Get(playerConnectionId);
        if (player is null)
            return false;
        if (player.CurrentDirection == direction) return true;
        var newDirection = _knowDirectionsService.Get(direction.Value);
        if (newDirection is null) return false;
        player.CurrentDirection = direction.Value;
        // A key aims the snake like steering does: it turns there at the turn rate, so the opposite key is a curve and not a flip on the spot.
        player.TargetHeading = _headingRules.AngleOf(newDirection.Value.Value.X, newDirection.Value.Value.Y);

        return UpdatePlayer(player);

    }

    public bool SteerByPlayerId(string playerConnectionId, double angle)
    {
        if (!double.IsFinite(angle)) return false;
        var player = _playerService.Get(playerConnectionId);
        if (player is null) return false;
        player.TargetHeading = _headingRules.Normalize(angle);
        player.CurrentDirection = Direction.Angular;
        return UpdatePlayer(player);
    }

    public bool SetBoostByPlayerId(string playerConnectionId, bool active)
    {
        var player = _playerService.Get(playerConnectionId);
        if (player is null) return false;
        player.IsBoosting = active;
        return UpdatePlayer(player);
    }

    public bool SetAutoAbilitiesByPlayerId(string playerConnectionId, bool active)
    {
        var player = _playerService.Get(playerConnectionId);
        if (player is null) return false;
        player.AutoAbilities = active;
        return true;
    }

    public bool UseAbilityByPlayerId(string playerConnectionId)
    {
        var player = _playerService.Get(playerConnectionId);
        if (player is not { IsAlive: true } || FindGameState(player) is not { } gameState) return false;
        var used = UseReadyAbilities(gameState, player, _ => true);
        if (used) UpdatePlayer(player);
        return used;
    }

    private IGameState? FindGameState(IPlayer player) => _gameState.Values.FirstOrDefault(state => state.Players.ContainsKey(player.Guid));

    /// <summary>
    /// Uses the cooldown abilities that are ready and that <paramref name="wanted"/> says yes to. The abilities of one perk are used
    /// together and recharge together. True when any was used.
    /// </summary>
    private bool UseReadyAbilities(IGameState gameState, IPlayer player, Func<AbilitySpec, bool> wanted)
    {
        var now = _clock.GetUtcNow();
        var used = false;
        var specs = _perkRules.AbilitiesFor(player.FoodsEaten, gameState.Room, GrantedOf(player), SurgesOf(player));
        foreach (var perk in specs.GroupBy(spec => spec.PerkId))
        {
            if (player.Abilities.TryGetValue(perk.Key, out var timer) && timer.ReadyAt > now) continue;
            if (!perk.Any(wanted)) continue;
            var first = perk.First();
            player.Abilities[perk.Key] = new AbilityTimer(now.AddMilliseconds(first.CooldownMilliseconds), now.AddMilliseconds(first.DurationMilliseconds));
            foreach (var spec in perk.Where(spec => spec.Effect == PerkEffect.HealPulse)) HealByPulse(player, spec.Amount);
            if (perk.Any(spec => spec.Effect == PerkEffect.ShieldBurst))
                player.ProtectedUntil = new[] { player.ProtectedUntil ?? now, now.AddMilliseconds(first.DurationMilliseconds) }.Max();
            used = true;
        }
        return used;
    }

    /// <summary>A heal pulse gives mass at once: what a hit on the body by a snake of its own size takes, for every 40 points (<see cref="MassDamageRules.HealMass"/>).</summary>
    private void HealByPulse(IPlayer player, double points) => player.Score += _massDamage.HealMass(points, player.Score);

    /// <summary>For a snake that uses its abilities by itself: each ready one goes off when it would help.</summary>
    private void AutoUseAbilities(IGameState gameState, IPlayer player)
    {
        var now = _clock.GetUtcNow();
        if (!player.IsAlive || !player.Abilities.Values.Any(timer => timer.ReadyAt <= now)) return;
        UseReadyAbilities(gameState, player, spec => WouldHelp(gameState, player, spec));
    }

    private bool WouldHelp(IGameState gameState, IPlayer player, AbilitySpec spec)
    {
        var head = player.CurrentPosition;
        var tuning = _perkRules.Tuning;
        switch (spec.Effect)
        {
            case PerkEffect.ShieldBurst:
                return gameState.Obstacles.Values.Any(shot => !IsOwnShot(shot, player)
                    && Math.Sqrt(Math.Pow(shot.CurrentPosition.X - head.X, 2) + Math.Pow(shot.CurrentPosition.Y - head.Y, 2)) < tuning.ShieldTriggerDistance);
            case PerkEffect.Dash:
                return player.IsBoosting;
            case PerkEffect.HealPulse:
                // It gives mass, more the more the snake has, and waiting only puts its next use off: it helps whenever it is ready.
                return true;
            case PerkEffect.VacuumBurst:
                return gameState.Foods.Values.Count(food => food.Kind != FoodKind.Prize
                    && Math.Sqrt(Math.Pow(food.Position.X - head.X, 2) + Math.Pow(food.Position.Y - head.Y, 2)) <= spec.Amount) >= tuning.VacuumTriggerFoods;
            default:
                return false;
        }
    }

    public async Task MovePlayer(IGameState gameState, IPlayer player)
    {
        TurnTowardsTarget(player);
        WearOffPowerUps(gameState, player);
        if (player.AutoAbilities && player.Abilities.Count > 0) AutoUseAbilities(gameState, player);
        var perks = EffectsOf(gameState, player);
        var sugarRush = gameState.SugarRushEndsAt is { } rushEnds && _clock.GetUtcNow() < rushEnds;
        var boost = _boostRules.Step(player.IsBoosting, player.BoostTicks, player.Score, perks.BoostSpeedBonus, perks.BoostLengthFactor, sugarRush);
        player.BoostTicks = boost.BoostTicks;
        player.Score -= boost.MassSpent;
        NoteBoost(gameState, player, boost.MassSpent);
        if (boost.Active) StatsOf(player)?.Boosted(_tickRateService.TickRate);
        player.ShotCooldownTicks = _shotCooldownRules.Tick(player.ShotCooldownTicks);
        var tickRateMilliseconds = _tickRateService.TickRate.TotalMilliseconds;
        var speedFactor = _snakeConfiguration.Value.Speed * boost.SpeedMultiplier * (1 + perks.AbilitySpeedBonus);
        var movementPerTickX = player.Direction.Axis.X * speedFactor / (1000 / tickRateMilliseconds);
        var movementPerTickY = player.Direction.Axis.Y * speedFactor / (1000 / tickRateMilliseconds);
        var newCurrentPosition = _pointAxisServices.CreateWith(player.CurrentPosition);
        newCurrentPosition.X += movementPerTickX * _snakeConfiguration.Value.HeadSize;
        newCurrentPosition.Y += movementPerTickY * _snakeConfiguration.Value.HeadSize;
        if (newCurrentPosition.X < 0)
            newCurrentPosition.X = gameState.Room.Width - _snakeConfiguration.Value.HeadSize;
        if (newCurrentPosition.X >= gameState.Room.Width)
            newCurrentPosition.X = 0;
        if (newCurrentPosition.Y < 0)
            newCurrentPosition.Y = gameState.Room.Height - _snakeConfiguration.Value.HeadSize;
        if (newCurrentPosition.Y >= gameState.Room.Height)
            newCurrentPosition.Y = 0;

        if (gameState.Maze is { } maze)
            newCurrentPosition = HoldAtWalls(gameState, maze, player, newCurrentPosition, perks.Invulnerable);

        player.CurrentPosition = newCurrentPosition;
        MoveBody(gameState, player, newCurrentPosition);
        LeaveBoostTrail(gameState, player, boost.MassSpent);
        Regenerate(player, perks);
        ContinueBurst(gameState, player, perks);
        StatsOf(player)?.Observe(player.Score, player.Path.Count);
        ObservePeak(player);

        _playerService.Save(player);
    }
    /// <summary>
    /// Half of the mass a boost spends (<see cref="SnakeRulesOptions.BoostTrailShare"/>) is left on the floor at the snake's tail, as food in
    /// its own colour: the parts add up in <see cref="IPlayer.BoostTrailOwed"/> until they make a whole mass, which drops as one pellet. Like
    /// the other mass that falls as food it is dropped whatever the room's food limit, which only slows the food the room makes.
    /// </summary>
    private void LeaveBoostTrail(IGameState gameState, IPlayer player, long massSpent)
    {
        var trail = _boostRules.Trail(player.BoostTrailOwed, massSpent);
        player.BoostTrailOwed = trail.Owed;
        if (trail.Drop <= 0 || player.Path.Count == 0) return;
        var tail = player.Path[0];
        var room = gameState.Room;
        AddPellet(gameState, new PelletDrop(new Point(Wrapped(tail.X, room.Width), Wrapped(tail.Y, room.Height)), trail.Drop), player.BackgroundColor);
    }

    /// <summary>
    /// The world events in force, for their fixed parts (<c>worldEventTuning</c>): how often a wall of a maze costs mass
    /// (<see cref="WorldEventTuningOptions.MazeWallHitCooldownMilliseconds"/>), read at every touch. The defaults when left out.
    /// </summary>
    private readonly WorldEventRules? _worldEvents;

    /// <summary>
    /// Keeps a head out of the walls of a maze: when the step would put it in one, it slides along the wall if it can, else stays where
    /// it was, and the snake pays the maze's wall cost (mass that falls as food), but never more than it has: a wall cannot kill. A head
    /// that is in a wall already (a snake that was there when the maze rose, or spawned there) may walk out, for free.
    /// </summary>
    private IPointAxis HoldAtWalls(IGameState gameState, WorldMaze maze, IPlayer player, IPointAxis wanted, bool invulnerable)
    {
        var size = _snakeConfiguration.Value.HeadSize;
        var from = player.CurrentPosition;
        if (!maze.BlocksSquare(wanted.X, wanted.Y, size) || maze.BlocksSquare(from.X, from.Y, size)) return wanted;

        var allowed = _pointAxisServices.CreateWith(wanted);
        allowed.X = from.X;
        allowed.Y = from.Y;
        var alongX = !maze.BlocksSquare(wanted.X, from.Y, size) ? Math.Abs(wanted.X - from.X) : -1;
        var alongY = !maze.BlocksSquare(from.X, wanted.Y, size) ? Math.Abs(wanted.Y - from.Y) : -1;
        if (alongX >= 0 && alongX >= alongY) allowed.X = wanted.X;
        else if (alongY >= 0) allowed.Y = wanted.Y;

        if (!invulnerable) PayForWall(gameState, maze, player, allowed);
        return allowed;
    }

    private void PayForWall(IGameState gameState, WorldMaze maze, IPlayer player, IPointAxis at)
    {
        var now = _clock.GetUtcNow();
        var cooldown = TimeSpan.FromMilliseconds((_worldEvents?.Tuning ?? WorldEventTuningOptions.Defaults).MazeWallHitCooldownMilliseconds);
        if (maze.WallHits.TryGetValue(player.Guid, out var last) && now - last < cooldown) return;
        maze.WallHits[player.Guid] = now;
        var lost = Math.Min(Math.Max(player.Score, 0), maze.WallMassLoss);
        if (lost <= 0) return;
        player.Score -= lost;
        AddPellet(gameState, new PelletDrop(new Point(at.X, at.Y), lost), player.BackgroundColor);
        TellLoss(gameState, player, lost);
    }

    /// <summary>Whether a shot that goes from one spot to another touches a wall on the way. It looks every half block, so no wall is jumped over.</summary>
    private bool ShotHitsWall(WorldMaze maze, IPointAxis from, IPointAxis to)
    {
        var half = _snakeConfiguration.Value.HeadSize / 2.0;
        var (fromX, fromY) = (from.X + half, from.Y + half);
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy) / (maze.Unit / 2)));
        for (var step = 1; step <= steps; step++)
            if (maze.BlocksPoint(fromX + dx * step / steps, fromY + dy * step / steps)) return true;
        return false;
    }

    private void TurnTowardsTarget(IPlayer player)
    {
        var turned = _headingRules.Turn(player.Heading, player.TargetHeading, _headingRules.MaxTurn(_tickRateService.TickRate));
        if (turned == player.Heading) return;
        player.Heading = turned;
        var axis = ToAxis(player.CurrentPosition, _headingRules.AxisOf(turned));
        axis.Z = 0;
        axis.Angle = turned;
        player.Direction = _playerService.CreateDirection(Direction.Angular, axis);
    }

    public bool CanGenerateFood(IGameState gameState)
    {
        return gameState.Foods.Count < MaxFoodsOf(gameState.Room);
    }

    public int FoodsToGenerate(IGameState gameState)
        => FoodSupplyRules.FoodsToAdd(MaxFoodsOf(gameState.Room), gameState.Foods.Count, _food.Current);

    /// <summary>The foods a room keeps on its map: the configured number on the full map, fewer on a smaller one (<see cref="RoomSizeRules.FoodsFor"/>).</summary>
    private int MaxFoodsOf(IRoom room)
    {
        var settings = _serverConfiguration.Value.RoomsConfiguration;
        return RoomSizeRules.FoodsFor(settings.MaxFoods, room.Width, room.Height,
            settings.Width ?? RoomDefaultValues.Width, settings.Height ?? RoomDefaultValues.Height);
    }

    public async Task<(IPlayer player, string oldPlayerConnectionId)?> ReconnectPlayer(ITrackableId roomTrackableId, ITrackableId playerTrackableId, string playerConnectionId)
    {
        try
        {
            var gameState = GetGameState(roomTrackableId);
            // Without the key: only a snake whose page sent none (an older page) is taken over this way (docs/GAME_DESIGN.md, 5c).
            if (TakeOver(gameState, playerTrackableId.Guid, playerConnectionId, keyHash: null) is not { } taken) return null;
            return (taken.Player, taken.OldConnectionId);

        }
        catch (Exception e)
        {
            return null;
        }
    }

    public async Task<bool> DisconnectPlayer(ITrackableId roomTrackableId, ITrackableId playerTrackableId)
    {
        try
        {
            var gameState = GetGameState(roomTrackableId);
            if (!gameState.Players.TryGetValue(playerTrackableId.Guid, out var player)) return false;
            gameState.Players.Remove(playerTrackableId.Guid);
            ForgetLife(player);
            ForgetKeeping(player);
            FinishStats(player);
            if (gameState.Room.GameplayOf().IsSurvival) ForgetRecords(player);
            else
            {
                ReportStats(player);
                ReportScore(player);
            }
            _playerRoomService.DisconnectPlayer(player, gameState.Room);
            _playerService.Delete(player);
            return true;
        }
        catch (Exception)
        {

            return false;
        }
    }

    public async Task CheckFoodCollision(IGameState gameState, IPlayer player)
    {
        if (!player.IsAlive) return;

        PullFoodToward(gameState, player);
        var food = FoodUnderHead(gameState, player);
        if (food is null) return;
        gameState.Foods.Remove(food.Guid);
        player.Score += food.Value;
        player.FoodsEaten += food.FoodsCredit;
        StatsOf(player)?.Ate(food.Kind);
        if (food.Kind == FoodKind.Prize) CountForTally(player, life => life.Prizes++);
        if (food.PrizeId == MazeOptions.PrizeId) StatsOf(player)?.TookMazePrize();
        if (food.Corpse is Guid corpse) AteFromRemains(corpse, player);
        GrantPerk(player, food);
        ApplyReward(gameState, player, food.Reward);
        RefreshPerks(gameState, player);
        ApplyEatingRewards(gameState, player, food);
        NoteAte(gameState, player, food);
    }

    /// <summary>Works out again which perks a snake has, at which tiers, for the foods it has eaten and what it was given.</summary>
    private void RefreshPerks(IGameState gameState, IPlayer player)
    {
        var surges = SurgesOf(player);
        player.Perks = _perkRules.UnlockedIds(player.FoodsEaten, gameState.Room, GrantedOf(player)).ToList();
        player.PerkTiers = _perkRules.TiersFor(player.FoodsEaten, gameState.Room, GrantedOf(player), surges).ToList();
        _scriptedEffects.TryRemove(player.Guid, out _);
        var effects = BaseEffectsOf(gameState, player);
        player.AutoFire = WithPowerUps(player, effects).AutoFire;
        player.LivesLeft = Math.Max(0, effects.ExtraLives + player.BonusLives - player.LivesUsed);
        SyncAbilities(gameState, player);
    }

    /// <summary>Gives the snake a timer for each cooldown perk it has (ready, the first time) and drops the timers of perks it no longer has.</summary>
    private void SyncAbilities(IGameState gameState, IPlayer player)
    {
        var owned = _perkRules.AbilitiesFor(player.FoodsEaten, gameState.Room, GrantedOf(player), SurgesOf(player)).Select(spec => spec.PerkId).ToHashSet();
        foreach (var gone in player.Abilities.Keys.Where(id => !owned.Contains(id)).ToArray()) player.Abilities.Remove(gone);
        foreach (var id in owned.Where(id => !player.Abilities.ContainsKey(id))) player.Abilities[id] = default;
    }

    private static IReadOnlyDictionary<string, int>? SurgesOf(IPlayer player)
        => player.TierSurges.Count == 0 ? null : new Dictionary<string, int>(player.TierSurges);

    /// <summary>
    /// Gives what a reward gives, apart from the perk it names: mass, lives, a mend, a random perk the snake lacks, a tier surge and a
    /// power-up. Works out the perks again only when the caller does; the caller always does right after.
    /// </summary>
    private void ApplyReward(IGameState gameState, IPlayer player, PerkReward? reward)
    {
        if (reward is null || reward.IsEmpty || reward.Problem() is not null) return;
        if (reward.BonusMass > 0) player.Score += reward.BonusMass;
        if (reward.ExtraLives > 0) player.BonusLives = Math.Min(PerkReward.MaxLives, player.BonusLives + reward.ExtraLives);
        if (reward.Mend) player.Score += _massDamage.MendMass(player.Score);
        if (reward.GrantsRandomPerk) GrantRandomPerk(gameState, player);
        if (reward.HasTierSurge) SurgeTier(gameState, player, reward);
        if (reward.HasPowerUp) GivePowerUp(player, reward);
        foreach (var other in reward.Alongside) ApplyReward(gameState, player, other);
    }

    /// <summary>
    /// Gives the reward's power-up for its seconds. An invulnerable one also marks the snake protected until then, as a shield burst does,
    /// so everyone sees it; it never cuts a longer protection short.
    /// </summary>
    private void GivePowerUp(IPlayer player, PerkReward reward)
    {
        var now = _clock.GetUtcNow();
        player.PowerUps = PowerUpRules.Give(player.PowerUps, reward.PowerUpEffect!, reward.PowerUpAmount, reward.PowerUpSeconds, now).ToList();
        if (PerkReward.PowerUpKindOf(reward.PowerUpEffect)?.Effect == PowerUpKind.Invulnerable)
            player.ProtectedUntil = new[] { player.ProtectedUntil ?? now, now.AddSeconds(reward.PowerUpSeconds) }.Max();
    }

    /// <summary>Drops the power-ups that are over. Auto fire, which the client is told of, follows what is left.</summary>
    private void WearOffPowerUps(IGameState gameState, IPlayer player)
    {
        if (player.PowerUps.Count == 0) return;
        var left = PowerUpRules.ActiveAt(player.PowerUps, _clock.GetUtcNow());
        if (left.Count == player.PowerUps.Count) return;
        player.PowerUps = left.ToList();
        player.AutoFire = WithPowerUps(player, BaseEffectsOf(gameState, player)).AutoFire;
    }

    private void GrantRandomPerk(IGameState gameState, IPlayer player)
    {
        var candidates = _perkRules.UnownedPerkIds(player.FoodsEaten, gameState.Room, GrantedOf(player));
        if (candidates.Count == 0) return;
        player.GrantedPerks.Add(candidates[_random.Next(candidates.Count)]);
    }

    /// <summary>Lifts a perk the snake has by the reward's tiers: the named perk, or a random one that can still go up. Nothing when none can.</summary>
    private void SurgeTier(IGameState gameState, IPlayer player, PerkReward reward)
    {
        var candidates = _perkRules.SurgeCandidates(player.FoodsEaten, gameState.Room, GrantedOf(player), SurgesOf(player));
        if (candidates.Count == 0) return;
        var perkId = string.IsNullOrWhiteSpace(reward.TierSurgePerk) ? candidates[_random.Next(candidates.Count)] : reward.TierSurgePerk;
        if (!candidates.Contains(perkId)) return;
        var least = Math.Max(1, reward.TierSurgeMin);
        var most = Math.Max(least, reward.TierSurgeMax);
        var lifted = _random.Next(least, most + 1);
        var already = player.TierSurges.TryGetValue(perkId, out var kept) ? kept : 0;
        player.TierSurges[perkId] = Math.Min(already + lifted, _perkRules.TierCountOf(perkId) - 1);
    }

    /// <summary>Foods that something the snake did counts for, toward its perks. They can lift a perk to a higher tier.</summary>
    private void CreditFoods(IGameState gameState, IPlayer player, int foods)
    {
        if (foods <= 0) return;
        player.FoodsEaten += foods;
        RefreshPerks(gameState, player);
        UpdatePlayer(player);
    }

    /// <summary>The first food the head is on, or null. The reach is the same for every food, so it is worked out once.</summary>
    private IFood? FoodUnderHead(IGameState gameState, IPlayer player)
    {
        // The food is as large as a new head; the head is as wide as the snake has grown, around the same middle.
        var reach = (WidthOf(player) + _snakeConfiguration.Value.HeadSize) / 2;
        var (headX, headY) = (player.CurrentPosition.X, player.CurrentPosition.Y);
        if (gameState.Foods is not FoodField field)
        {
            foreach (var (_, food) in gameState.Foods)
                if (Math.Abs(headX - food.Position.X) <= reach && Math.Abs(headY - food.Position.Y) <= reach) return food;
            return null;
        }
        var near = NearBuffer();
        field.Near(headX, headY, reach, near);
        foreach (var food in near)
            if (Math.Abs(headX - food.Position.X) <= reach && Math.Abs(headY - food.Position.Y) <= reach) return food;
        return null;
    }

    /// <summary>Where the foods near a head are gathered. One per thread, emptied for each look: the looks do not wait for anything.</summary>
    [ThreadStatic] private static List<IFood>? _nearFoods;

    private static List<IFood> NearBuffer()
    {
        var buffer = _nearFoods ??= new List<IFood>(64);
        buffer.Clear();
        return buffer;
    }

    public async Task<IList<IScore>> GetScore(IGameState gameState, int skip = 0, int take = 10)
    {
        var scores = gameState.Players.Values.OrderByDescending(p => p.Score).Skip(skip).Take(take).Select(p =>
            new Score
            {
                CurrentScore = p.Score,
                Nickname = p.Name,
                Badge = p.Badge,
                BadgeId = p.BadgeId

            } as IScore).ToList();
        return scores;
    }

    public async Task Shoot(IGameState gameState, IRoom room, IPlayer player)
    {
        if (!player.IsAlive || !_shotCooldownRules.CanShoot(player.ShotCooldownTicks)) return;
        var perks = EffectsOf(gameState, player);
        if (!FireVolley(gameState, room, player, perks)) return;
        EndSpawnProtection(player);

        player.BurstRemaining = perks.BurstExtraShots;
        player.BurstTicks = BurstIntervalTicks;
        player.ShotCooldownTicks = ReloadTicks(perks) + perks.BurstExtraShots * BurstIntervalTicks;
        UpdatePlayer(player);

    }

    private int BurstIntervalTicks
        => Math.Max(1, (int)Math.Ceiling(_perkRules.BurstIntervalMilliseconds / _tickRateService.TickRate.TotalMilliseconds - 0.01));

    /// <summary>
    /// Fires a volley, and takes what it costs (<see cref="ShotCostRules"/>, from the mass before it fires). A snake fires only the shots
    /// it can pay for, laid out as a volley of that many; free shots (<see cref="PerkEffects.FreeShots"/>) fire the whole volley and cost
    /// nothing. False when it cannot pay for one shot: nothing fires and nothing is taken.
    /// </summary>
    private bool FireVolley(IGameState gameState, IRoom room, IPlayer player, PerkEffects perks)
    {
        var wanted = 1 + perks.ExtraShots;
        var shots = perks.FreeShots ? wanted : _shotCost.ShotsPaidBy(player.Score, wanted);
        if (shots == 0) return false;
        var cost = perks.FreeShots ? 0 : _shotCost.TotalFor(player.Score, shots);
        foreach (var (from, direction) in Volley(room, player, shots, perks.SpreadFactor))
            FireShot(gameState, room, player, from, direction, perks);
        player.Score = Math.Max(0, player.Score - cost);
        return true;
    }

    /// <summary>The rest of a burst: one volley each time the burst timer runs out, paid for like the first. It ends when the snake cannot pay for a shot.</summary>
    private void ContinueBurst(IGameState gameState, IPlayer player, PerkEffects perks)
    {
        if (player.BurstRemaining <= 0) return;
        if (!player.IsAlive)
        {
            player.BurstRemaining = 0;
            return;
        }
        player.BurstTicks--;
        if (player.BurstTicks > 0) return;
        if (!FireVolley(gameState, gameState.Room, player, perks))
        {
            player.BurstRemaining = 0;
            return;
        }
        player.BurstRemaining--;
        player.BurstTicks = BurstIntervalTicks;
    }

    /// <summary>Regeneration gives a little mass every tick (<see cref="MassDamageRules.RegenerationPerSecond"/>); the parts add up until they make a whole one.</summary>
    private void Regenerate(IPlayer player, PerkEffects perks)
    {
        if (perks.RegenPerSecond <= 0) return;
        player.RegeneratedMass += _massDamage.RegenerationPerSecond(perks.RegenPerSecond) * _tickRateService.TickRate.TotalSeconds;
        if (player.RegeneratedMass < 1) return;
        var whole = Math.Floor(player.RegeneratedMass);
        player.Score += (long)whole;
        player.RegeneratedMass -= whole;
    }

    /// <summary>Food close to a snake with a magnet drifts toward its head. The prize is left alone: it is to be fought for.</summary>
    private void PullFoodToward(IGameState gameState, IPlayer player)
    {
        var radius = EffectsOf(gameState, player).MagnetRadius;
        if (radius <= 0) return;
        var head = player.CurrentPosition;
        if (gameState.Foods is not FoodField field)
        {
            // The foods are walked as they are: asking a concurrent dictionary for its values copies them all, for every snake, every tick.
            foreach (var (_, food) in gameState.Foods)
                if (food.Kind != FoodKind.Prize) PullToward(food, head, radius);
            return;
        }
        var near = NearBuffer();
        field.Near(head.X, head.Y, radius, near);
        foreach (var food in near)
            if (food.Kind != FoodKind.Prize && PullToward(food, head, radius)) field.Moved(food);
    }

    /// <summary>True when the food was moved.</summary>
    private bool PullToward(IFood food, IPointAxis head, double radius)
    {
        var dx = head.X - food.Position.X;
        var dy = head.Y - food.Position.Y;
        var distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance > radius || distance < 1e-9) return false;
        var step = Math.Min(_perkRules.Tuning.MagnetPullPerTick, distance);
        food.Position = _pointAxisServices.Create(
            (int)Math.Round(food.Position.X + dx / distance * step),
            (int)Math.Round(food.Position.Y + dy / distance * step));
        return true;
    }

    /// <summary>
    /// How far a shot flies in the room when what fires it adds this much to the range: never farther than the room allows
    /// (<see cref="RoomSizeRules.ShotRangeLimit"/>), so in a small room a shot does not come round the world at its shooter.
    /// </summary>
    private double ShotRangeOf(IRoom room, double factor)
    {
        var rules = _rulesOptions.Current;
        return Math.Min(ShotRangeRules.Range(rules.ShotRange, factor, rules.MaxShotRangeFactor), RoomSizeRules.ShotRangeLimit(room.Width, room.Height, _roomMap.Current));
    }

    private int ReloadTicks(PerkEffects perks)
        => Math.Max(1, (int)Math.Ceiling(_shotCooldownRules.CooldownTicks(_tickRateService.TickRate) * perks.ReloadFactor));

    private void FireShot(IGameState gameState, IRoom room, IPlayer player, IPointAxis from, IMovementDirection direction, PerkEffects perks)
    {
        var id = _trackableIdGeneratorService.Generate(Guid.NewGuid());
        while (gameState.Obstacles.ContainsKey(id.Guid))
            id = _trackableIdGeneratorService.Generate(Guid.NewGuid());
        var obstacle = _obstacleService.Create(id, room, from, direction, _snakeConfiguration.Value.HeadSize, player,
            ShotRangeOf(room, perks.ShotRangeFactor));
        obstacle.SpeedFactor = perks.ShotSpeedFactor;
        obstacle.Piercing = perks.Piercing;
        gameState.Obstacles.Add(obstacle.Guid, obstacle);
        StatsOf(player)?.ShotFired();
    }

    /// <summary>
    /// Where each shot of a volley starts and the way it goes: one from the head straight along the snake; more leave side by side, a shot
    /// apart, each leaning a little to its own side (<see cref="PerkRules.ShotLanes"/>, <see cref="PerkRules.ShotOffsets"/>), so the
    /// volley stays together and goes where the snake aims. A shot that would start past an edge starts on the other side of the room.
    /// </summary>
    private IEnumerable<(IPointAxis From, IMovementDirection Direction)> Volley(IRoom room, IPlayer player, int shots, double spreadFactor = 1)
    {
        if (shots == 1) return [(player.CurrentPosition, player.Direction)];
        var aim = _headingRules.AngleOf(player.Direction.Axis.X, player.Direction.Axis.Y);
        var ahead = _headingRules.AxisOf(aim);
        var head = player.CurrentPosition;
        var lanes = _perkRules.ShotLanes(shots, _snakeConfiguration.Value.HeadSize).ToArray();
        return _perkRules.ShotOffsets(shots, spreadFactor)
            .Select((offset, index) => (
                ToAxis(head, new Point(Wrapped(head.X - ahead.Y * lanes[index], room.Width), Wrapped(head.Y + ahead.X * lanes[index], room.Height))),
                DirectionAt(player, aim + offset)))
            .ToArray();
    }

    /// <summary>A coordinate brought back into a room of this size, which goes round at its edges.</summary>
    private static double Wrapped(double value, double size) => size > 0 ? (value % size + size) % size : value;

    private IMovementDirection DirectionAt(IPlayer player, double angle) => DirectionAt(player.CurrentPosition, angle);

    private IMovementDirection DirectionAt(IPointAxis template, double angle)
    {
        var axis = ToAxis(template, _headingRules.AxisOf(_headingRules.Normalize(angle)));
        axis.Z = 0;
        axis.Angle = angle;
        return _playerService.CreateDirection(Direction.Angular, axis);
    }

    public async Task CheckObstacleCollision(IGameState gameState, IPlayer player)
    {
        if (!player.IsAlive) return;
        var impact = FindShotImpact(gameState, player);
        if (impact is null) return;
        if (impact.Shot.Piercing) RememberPierced(impact, player);
        else gameState.Obstacles.Remove(impact.Shot.Guid);
        if (EffectsOf(gameState, player).Invulnerable) return;
        HitByShot(gameState, player, impact);
    }

    /// <summary>
    /// Kills the snakes whose head ran into another snake. A snake just born is left out of it both ways while its protection lasts: it
    /// does not die on a body, and nobody dies on its body, which they could not have seen coming.
    /// </summary>
    public Task ResolveSnakeCollisions(IGameState gameState)
    {
        var now = _clock.GetUtcNow();
        var livingPlayers = gameState.Players.Values.Where(player => player.IsAlive && !IsNewborn(player, now)).ToArray();
        var bodies = livingPlayers.Select(player => ToSnakeBody(player) with { Width = WidthOf(player) }).ToArray();
        var details = _snakeCollisionRules.FindCollisionDetails(bodies, _snakeConfiguration.Value.HeadSize);
        var bodyById = bodies.ToDictionary(b => b.Id);
        foreach (var detail in details)
        {
            var player = livingPlayers.FirstOrDefault(p => p.Guid == detail.VictimId);
            if (player is not Entities.Player concretePlayer || EffectsOf(gameState, player).Invulnerable) continue;
            // Capture the death report before killing: the player's state (mass, width, position) is still intact.
            if (bodyById.TryGetValue(detail.VictimId, out var victimBody) && bodyById.TryGetValue(detail.OtherId, out var otherBody))
            {
                var victimHead = victimBody.Segments[^1];
                var otherSeg = detail.SegmentIndex < otherBody.Segments.Count ? otherBody.Segments[detail.SegmentIndex] : otherBody.Segments[^1];
                concretePlayer.TypedDeathReport = new CollisionDeathReport(
                    player.CurrentDirection,
                    player.Score,
                    player.WidthScale,
                    victimHead.X,
                    victimHead.Y,
                    gameState.Players.TryGetValue(detail.OtherId, out var otherPlayer) ? otherPlayer.Score : 0,
                    gameState.Players.TryGetValue(detail.OtherId, out var op) ? op.WidthScale : 1,
                    otherSeg.X,
                    otherSeg.Y,
                    detail.HeadHit);
            }
            if (KillPlayer(gameState, player)) RegisterKill(gameState, detail.OtherId, player);
        }
        return Task.CompletedTask;
    }

    private sealed record ShotImpact(IObstacle Shot, ShotHit Hit);

    /// <summary>A piercing shot hurts the body of a snake once and its head once: the body does not shield the head from it.</summary>
    private static void RememberPierced(ShotImpact impact, IPlayer player)
    {
        impact.Shot.HitPlayers.Add(player.Guid);
        if (impact.Hit.IsHead) impact.Shot.HitHeads.Add(player.Guid);
    }

    /// <summary>
    /// Where a shot was a tick ago: a step back the way it flies, or where it is when it has not moved yet. A shot hits the part of a
    /// snake nearest to there, so a snake can shield its head with its body.
    /// </summary>
    private Point CameFrom(IObstacle shot)
    {
        var at = ToPoint(shot.CurrentPosition);
        if (shot.InitialPosition is null || (shot.InitialPosition.X == at.X && shot.InitialPosition.Y == at.Y)) return at;
        var step = ShotStep(shot);
        return new Point(at.X - shot.Direction.Axis.X * step, at.Y - shot.Direction.Axis.Y * step);
    }

    /// <summary>World units a shot flies in a tick.</summary>
    private double ShotStep(IObstacle shot)
        => _snakeConfiguration.Value.Speed * 2 * shot.SpeedFactor / (1000 / _tickRateService.TickRate.TotalMilliseconds) * _snakeConfiguration.Value.HeadSize;

    /// <summary>How wide the head and body of a snake are, in world units. A snake that was never moved is as wide as a new one.</summary>
    private double WidthOf(IPlayer player) => _snakeConfiguration.Value.HeadSize * Math.Max(1, player.WidthScale);

    private int InitialLength => _snakeConfiguration.Value.InitialSnakeSize + 1;

    /// <summary>
    /// How big a snake counts for in the damage rules: its segments, and for a snake at its full length what its mass would make of it
    /// (<see cref="SnakeSizeRules.SizeOf"/>). A snake that cannot get longer gets wider and tougher instead.
    /// </summary>
    private int SizeOf(IRoom room, IPlayer player) => _snakeSizeRules.SizeOf(InitialLength, player.Path.Count, player.Score, LongestIn(room));

    /// <summary>The mass a snake loses with one segment of its body.</summary>
    private double SegmentMassOf(IRoom room, IPlayer player) => _snakeSizeRules.SegmentMass(InitialLength, player.Path.Count, player.Score, LongestIn(room));

    /// <summary>The most segments a snake has in the room: half its width (<see cref="RoomSizeRules.SnakeLengthLimit"/>), never past the options' longest.</summary>
    private int LongestIn(IRoom room) => RoomSizeRules.SnakeLengthLimit(room.Width, _snakeConfiguration.Value.HeadSize, _roomMap.Current);

    /// <summary>The first shot that hits the snake. The path is only copied once there is a shot to test: most ticks there is none.</summary>
    private ShotImpact? FindShotImpact(IGameState gameState, IPlayer player)
    {
        Point[]? segments = null;
        PathBounds? bounds = null;
        var headSize = _snakeConfiguration.Value.HeadSize;
        var width = WidthOf(player);
        // A shot farther than this from a segment, on either axis, does not touch it (see HitBox).
        var reach = (width + headSize) / 2.0;
        foreach (var (_, shot) in gameState.Obstacles)
        {
            if (IsOwnShot(shot, player)) continue;
            // A piercing shot that went through the body of the snake can still reach its head, once.
            var pierced = shot.HitPlayers.Contains(player.Guid);
            if (pierced && (!shot.Piercing || shot.HitHeads.Contains(player.Guid))) continue;
            if (segments is null)
            {
                segments = ToPoints(player.Path);
                bounds = (player.Path as PointPath)?.Bounds;
            }
            // Most shots are nowhere near most snakes: the box around the body tells without a look at each segment.
            var at = ToPoint(shot.CurrentPosition);
            if (bounds is not null && !bounds.IsWithin(at.X, at.Y, reach)) continue;
            if (_bodyShotRules.FindHit(segments, at, headSize, width, shot.Piercing ? null : CameFrom(shot)) is not { } hit) continue;
            if (pierced && !hit.IsHead) continue;
            return new ShotImpact(shot, hit);
        }
        return null;
    }

    /// <summary>
    /// A shot takes a share of the mass of the snake it hits, about three times as much on the head as on the body, scaled by the size of
    /// the shooter against the snake's (<see cref="MassDamageRules"/>; the turret shoots as a new snake), less what the snake's armor
    /// spares it. The mass falls as food where the shot hit. A shot that takes the last of its mass, or finds none, kills it.
    /// </summary>
    private void HitByShot(IGameState gameState, IPlayer player, ShotImpact impact)
    {
        var room = gameState.Room;
        var shooter = GetPlayer(gameState, impact.Shot.CreatedyBy);
        var part = impact.Hit.IsHead ? HitPart.Head : HitPart.Body;
        var shooterSize = shooter is null ? InitialLength : SizeOf(room, shooter);
        var targetSize = SizeOf(room, player);
        var factor = EffectsOf(gameState, player).DamageFactor;
        // What a segment holds is asked of the snake as it was hit, before the mass it lost made it shorter or thinner.
        var segmentMass = SegmentMassOf(room, player);
        if (_massDamage.Kills(part, shooterSize, targetSize, player.Score, factor))
        {
            KillByShot(gameState, player, impact, shooter, segmentMass);
            return;
        }
        var massBefore = player.Score;
        var lost = _massDamage.MassLost(part, shooterSize, targetSize, player.Score, factor);
        var at = player.Path[impact.Hit.SegmentIndex];
        LoseMass(gameState, player, lost, impact.Hit.SegmentIndex);
        CountHit(shooter, lost, segmentMass);
        NoteShot(gameState, shooter, player, impact.Hit.IsHead, Math.Min(lost, massBefore), massBefore);
        gameState.Hits.Enqueue(new DamageDealt(impact.Shot.CreatedyBy.Guid, player.Guid, at.X, at.Y, lost, DamageKind.Hit));
    }

    /// <summary>
    /// Takes mass off a snake and leaves it as food on the stretch of its body around the segment <paramref name="around"/>, where it was
    /// hit, as many segments as the mass fills. The snake gets shorter, or thinner, from its tail as it moves on.
    /// </summary>
    private void LoseMass(IGameState gameState, IPlayer player, long mass, int around)
    {
        var lost = Math.Min(mass, player.Score);
        if (lost <= 0) return;
        var body = ToPoints(player.Path);
        var segments = (int)Math.Clamp(Math.Ceiling(lost / SegmentMassOf(gameState.Room, player)), 1, Math.Max(body.Length, 1));
        var start = Math.Clamp(around - segments / 2, 0, Math.Max(body.Length - segments, 0));
        IReadOnlyList<Point> where = body.Length == 0
            ? [ToPoint(player.CurrentPosition)]
            : new ArraySegment<Point>(body, start, Math.Min(segments, body.Length));
        player.Score -= lost;
        foreach (var drop in _deathDropRules.Plan(lost, where)) AddPellet(gameState, drop, player.BackgroundColor);
        UpdatePlayer(player);
    }

    /// <summary>
    /// A shot that takes the last of a snake's mass kills it, unless a life saves it. The shooter's hit counts with what the snake lost: all
    /// of its mass when it died, what a saved one dropped.
    /// </summary>
    private void KillByShot(IGameState gameState, IPlayer player, ShotImpact impact, IPlayer? shooter, double segmentMass)
    {
        var head = player.CurrentPosition;
        var before = player.Score;
        var died = KillPlayer(gameState, player);
        CountHit(shooter, died ? before : before - player.Score, segmentMass);
        NoteShot(gameState, shooter, player, impact.Hit.IsHead, died ? before : before - player.Score, before);
        if (!died) return;
        gameState.Hits.Enqueue(new DamageDealt(impact.Shot.CreatedyBy.Guid, player.Guid, head.X, head.Y, before, DamageKind.Kill));
        RegisterKill(gameState, impact.Shot.CreatedyBy.Guid, player);
    }

    /// <summary>
    /// A shot of a signed-in snake that hit another snake: it counts as a hit, with the mass it took, and the segments that mass was worth
    /// (<see cref="SnakeSizeRules.SegmentMass"/>), which is how much shorter it made the snake, or as much thinner.
    /// </summary>
    private void CountHit(IPlayer? shooter, long massTaken, double segmentMass)
    {
        if (shooter is null) return;
        StatsOf(shooter)?.ShotHit(massTaken, segmentMass > 0 ? massTaken / segmentMass : 0);
    }

    public void FireTurret(IGameState gameState, IReadOnlyList<double> angles)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        ArgumentNullException.ThrowIfNull(angles);
        if (gameState.Boss is not { } boss) return;
        var middle = _snakeConfiguration.Value.HeadSize / 2.0;
        var origin = ToAxis(_pointAxisServices.Create(0, 0), new Point(boss.X - middle, boss.Y - middle));
        foreach (var angle in angles)
        {
            var id = _trackableIdGeneratorService.Generate(Guid.NewGuid());
            var obstacle = _obstacleService.Create(id, gameState.Room, origin, DirectionAt(origin, angle), _snakeConfiguration.Value.HeadSize,
                _trackableIdGeneratorService.Generate(boss.Id), ShotRangeOf(gameState.Room, 1));
            obstacle.SpeedFactor = boss.ShotSpeed;
            gameState.Obstacles.Add(obstacle.Guid, obstacle);
        }
    }

    public Task ResolveBossHits(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (gameState.Boss is not { } boss) return Task.CompletedTask;
        var headSize = _snakeConfiguration.Value.HeadSize;
        foreach (var shot in gameState.Obstacles.Values.ToArray())
        {
            if (shot.CreatedyBy.Guid == boss.Id || shot.HitPlayers.Contains(boss.Id)) continue;
            var middle = new Point(shot.CurrentPosition.X + headSize / 2.0, shot.CurrentPosition.Y + headSize / 2.0);
            if (!WorldEventRules.TurretIsHit(boss.X, boss.Y, boss.Size, middle, headSize)) continue;
            if (shot.Piercing) shot.HitPlayers.Add(boss.Id);
            else gameState.Obstacles.Remove(shot.Guid);
            if (HitBoss(gameState, boss, shot)) break;
        }
        return Task.CompletedTask;
    }

    /// <summary>One hit on the boss. True when it was the last: the boss is gone and its reward given.</summary>
    private bool HitBoss(IGameState gameState, WorldBoss boss, IObstacle shot)
    {
        boss.Hp -= 1;
        boss.LastHitBy = shot.CreatedyBy.Guid;
        var down = boss.Hp <= 0;
        gameState.Hits.Enqueue(new DamageDealt(shot.CreatedyBy.Guid, boss.Id, boss.X, boss.Y, 1, down ? DamageKind.Kill : DamageKind.Hit));
        if (!down) return false;
        gameState.Boss = null;
        CountBossKill(gameState, shot.CreatedyBy.Guid);
        DropBossReward(gameState, boss);
        return true;
    }

    private void CountBossKill(IGameState gameState, Guid shooterId)
    {
        if (!gameState.Players.TryGetValue(shooterId, out var shooter)) return;
        StatsOf(shooter)?.BroughtDownBoss();
        CountForTally(shooter, life => life.Turrets++);
    }

    private void DropBossReward(IGameState gameState, WorldBoss boss)
    {
        var ring = Enumerable.Range(0, 16)
            .Select(index => new Point(boss.X + Math.Cos(index * Math.PI / 8) * boss.Size, boss.Y + Math.Sin(index * Math.PI / 8) * boss.Size))
            .ToArray();
        foreach (var drop in _deathDropRules.Plan(boss.RewardMass, ring)) AddPellet(gameState, drop, new Color(BossRewardColor, BossRewardColor));
        if (boss.LastHitBy is not { } killerId || !gameState.Players.TryGetValue(killerId, out var killer) || !killer.IsAlive) return;
        GrantBossPerk(gameState, killer, boss);
    }

    private void GrantBossPerk(IGameState gameState, IPlayer killer, WorldBoss boss)
    {
        if (!string.IsNullOrWhiteSpace(boss.GrantsPerk) && !killer.GrantedPerks.Contains(boss.GrantsPerk)) killer.GrantedPerks.Add(boss.GrantsPerk);
        killer.FoodsEaten += Math.Max(0, boss.FoodsCredit);
        ApplyReward(gameState, killer, boss.Reward);
        RefreshPerks(gameState, killer);
        UpdatePlayer(killer);
        NotePicked(gameState, killer, boss.GrantsPerk);
    }

    public Task ResolveVaultHits(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (gameState.Vault is not { } vault) return Task.CompletedTask;
        var headSize = _snakeConfiguration.Value.HeadSize;
        foreach (var shot in gameState.Obstacles.Values.ToArray())
        {
            // Only the shots of snakes: the turret's pass it by, as they never hurt the turret either.
            if (shot.HitPlayers.Contains(vault.Id) || !gameState.Players.ContainsKey(shot.CreatedyBy.Guid)) continue;
            var middle = new Point(shot.CurrentPosition.X + headSize / 2.0, shot.CurrentPosition.Y + headSize / 2.0);
            if (!WorldEventRules.VaultIsHit(vault.X, vault.Y, vault.Size, middle, headSize)) continue;
            if (shot.Piercing) shot.HitPlayers.Add(vault.Id);
            else gameState.Obstacles.Remove(shot.Guid);
            if (HitVault(gameState, vault, shot.CreatedyBy.Guid)) break;
        }
        return Task.CompletedTask;
    }

    /// <summary>One hit on the vault, counted for its snake. True when it was the last: the vault is open and gone.</summary>
    private bool HitVault(IGameState gameState, WorldVault vault, Guid shooterId)
    {
        vault.Hp -= 1;
        vault.Damage[shooterId] = vault.Damage.GetValueOrDefault(shooterId) + 1;
        var open = vault.Hp <= 0;
        gameState.Hits.Enqueue(new DamageDealt(shooterId, vault.Id, vault.X, vault.Y, 1, open ? DamageKind.Kill : DamageKind.Hit));
        if (!open) return false;
        gameState.Vault = null;
        ShareVaultPot(gameState, vault);
        GiveVaultPrize(gameState, vault, shooterId);
        return true;
    }

    /// <summary>
    /// Every snake that damaged the vault gets its share of the pot (<see cref="VaultPot"/>) at once. The share of a snake that is no longer in
    /// the room, or dead, falls as food round where the vault stood, so the pot is never lost.
    /// </summary>
    private void ShareVaultPot(IGameState gameState, WorldVault vault)
    {
        var left = 0L;
        foreach (var share in VaultPot.Split(vault.PotMass, vault.Damage.Select(entry => new VaultDamage(entry.Key, entry.Value)).ToArray()))
        {
            if (share.Mass <= 0) continue;
            if (gameState.Players.TryGetValue(share.Snake, out var snake) && snake.IsAlive)
            {
                snake.Score += share.Mass;
                UpdatePlayer(snake);
            }
            else left += share.Mass;
        }
        if (left <= 0) return;
        var ring = Enumerable.Range(0, 16)
            .Select(index => new Point(vault.X + Math.Cos(index * Math.PI / 8) * vault.Size, vault.Y + Math.Sin(index * Math.PI / 8) * vault.Size))
            .ToArray();
        foreach (var drop in _deathDropRules.Plan(left, ring)) AddPellet(gameState, drop, new Color(BossRewardColor, BossRewardColor));
    }

    /// <summary>The snake that landed the last shot opened it: it counts the feat, and if it is alive it gets the perk, the credit and the rewards.</summary>
    private void GiveVaultPrize(IGameState gameState, WorldVault vault, Guid openerId)
    {
        if (!gameState.Players.TryGetValue(openerId, out var opener)) return;
        StatsOf(opener)?.OpenedVault();
        CountForTally(opener, life => life.Vaults++);
        if (!opener.IsAlive) return;
        if (!string.IsNullOrWhiteSpace(vault.GrantsPerk) && !opener.GrantedPerks.Contains(vault.GrantsPerk)) opener.GrantedPerks.Add(vault.GrantsPerk);
        opener.FoodsEaten += Math.Max(0, vault.FoodsCredit);
        ApplyReward(gameState, opener, vault.Reward);
        RefreshPerks(gameState, opener);
        UpdatePlayer(opener);
        NotePicked(gameState, opener, vault.GrantsPerk);
    }

    public IReadOnlyList<IPlayer> ApplyZoneDamage(IGameState gameState, double x, double y, double radius, long mass)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var died = new List<IPlayer>();
        var half = _snakeConfiguration.Value.HeadSize / 2.0;
        var room = gameState.Room;
        foreach (var player in gameState.Players.Values.Where(player => player.IsAlive).ToArray())
        {
            var head = new Point(player.CurrentPosition.X + half, player.CurrentPosition.Y + half);
            if (!WorldEventRules.IsOutsideZone(head, new Point(x, y), radius, room.Width, room.Height)) continue;
            if (EffectsOf(gameState, player).Invulnerable) continue;
            if (player.Score <= 0)
            {
                if (KillPlayer(gameState, player)) died.Add(player);
                NoteHurt(gameState, player, false, 0, RuleHurtCause.Zone);
                continue;
            }
            var lost = Math.Min(player.Score, Resisted(mass, EffectsOf(gameState, player).ResistanceTo(PerkRules.Zone)));
            if (lost <= 0) continue;
            player.Score -= lost;
            AddPellet(gameState, new PelletDrop(new Point(player.CurrentPosition.X, player.CurrentPosition.Y), lost), player.BackgroundColor);
            TellLoss(gameState, player, lost);
            UpdatePlayer(player);
            NoteHurt(gameState, player, false, lost, RuleHurtCause.Zone);
        }
        return died;
    }

    public IReadOnlyList<IPlayer> StrikeArea(IGameState gameState, double x, double y, double radius, WorldStrikeKind kind = WorldStrikeKind.Lightning)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        var died = new List<IPlayer>();
        var headSize = _snakeConfiguration.Value.HeadSize;
        var resisted = kind == WorldStrikeKind.Meteor ? PerkRules.Meteors : PerkRules.Lightning;
        foreach (var player in gameState.Players.Values.Where(player => player.IsAlive).ToArray())
        {
            if (EffectsOf(gameState, player).Invulnerable) continue;
            var hit = WorldEventRules.Resolve(ToPoints(player.Path), new Point(x, y), radius, headSize);
            if (hit.HeadHit)
            {
                if (StrikeHead(gameState, player, kind, resisted)) died.Add(player);
            }
            else if (hit.Reached.Count > 0)
                StrikeBody(gameState, player, hit.Reached, EffectsOf(gameState, player).ResistanceTo(resisted), kind);
        }
        return died;
    }

    /// <summary>
    /// A strike on the head is a hit on the head by a new snake (<see cref="MassDamageRules"/>), less what the snake resists: it takes a share
    /// of the mass, which falls as food by the head, and kills when it takes the last of it or finds none. True when the snake died.
    /// </summary>
    private bool StrikeHead(IGameState gameState, IPlayer player, WorldStrikeKind kind, string resisted)
    {
        var factor = 1 - EffectsOf(gameState, player).ResistanceTo(resisted);
        var size = SizeOf(gameState.Room, player);
        var mass = player.Score;
        if (_massDamage.Kills(HitPart.Head, InitialLength, size, mass, factor))
        {
            CountStrike(player, kind, mass);
            var died = KillPlayer(gameState, player);
            NoteHurt(gameState, player, true, died ? mass : mass - player.Score, RuleHurtCause.Strike);
            if (!died) return false;
            TellLoss(gameState, player, mass);
            return true;
        }
        var lost = _massDamage.MassLost(HitPart.Head, InitialLength, size, mass, factor);
        LoseMass(gameState, player, lost, player.Path.Count - 1);
        TellLoss(gameState, player, lost);
        CountStrike(player, kind, lost);
        NoteHurt(gameState, player, true, Math.Min(lost, mass), RuleHurtCause.Strike);
        return false;
    }

    /// <summary>
    /// A strike or a mine on the body costs the mass of the segments it reached (<see cref="SnakeSizeRules.SegmentMass"/>), less what the
    /// snake resists, and never more than it has; that mass falls as food where they were. It never kills. A mine counts as no strike.
    /// </summary>
    private void StrikeBody(IGameState gameState, IPlayer player, IReadOnlyList<int> reached, double resistance, WorldStrikeKind? kind = null)
    {
        if (player.Score <= 0) return;
        var mass = (long)Math.Ceiling(reached.Count * SegmentMassOf(gameState.Room, player));
        var lost = Math.Min(player.Score, Resisted(mass, resistance));
        if (lost <= 0) return;
        var body = ToPoints(player.Path);
        var where = new Point[reached.Count];
        for (var index = 0; index < where.Length; index++) where[index] = body[reached[index]];
        player.Score -= lost;
        foreach (var drop in _deathDropRules.Plan(lost, where)) AddPellet(gameState, drop, player.BackgroundColor);
        UpdatePlayer(player);
        TellLoss(gameState, player, lost);
        if (kind is { } strike) CountStrike(player, strike, lost);
        NoteHurt(gameState, player, false, lost, kind is null ? RuleHurtCause.Mine : RuleHurtCause.Strike);
    }

    public void ResolveMines(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (gameState.Mines.IsEmpty) return;
        var now = _clock.GetUtcNow();
        var half = _snakeConfiguration.Value.HeadSize / 2.0;
        var heads = gameState.Players.Values
            .Where(player => player.IsAlive && !EffectsOf(gameState, player).Invulnerable)
            .Select(player => new Point(player.CurrentPosition.X + half, player.CurrentPosition.Y + half))
            .ToArray();
        foreach (var mine in gameState.Mines.Values.Where(mine => mine.ArmedAt <= now).ToArray())
        {
            var touched = heads.Any(head => Math.Sqrt(Math.Pow(head.X - mine.X, 2) + Math.Pow(head.Y - mine.Y, 2)) <= mine.TriggerRadius);
            if (touched && gameState.Mines.TryRemove(mine.Id, out _)) Blast(gameState, mine);
        }
    }

    /// <summary>A mine going off costs the snakes in its blast the mass of their segments in it, like a strike on the body: it never kills.</summary>
    private void Blast(IGameState gameState, WorldMine mine)
    {
        var headSize = _snakeConfiguration.Value.HeadSize;
        foreach (var player in gameState.Players.Values.Where(player => player.IsAlive).ToArray())
        {
            if (EffectsOf(gameState, player).Invulnerable) continue;
            var hit = WorldEventRules.Resolve(ToPoints(player.Path), new Point(mine.X, mine.Y), mine.Radius, headSize);
            if (hit.Reached.Count == 0) continue;
            StrikeBody(gameState, player, hit.Reached, EffectsOf(gameState, player).ResistanceTo(PerkRules.Mines));
        }
    }

    /// <summary>The mass an event would take, less the share a resistance spares. Never nothing while there is something to take.</summary>
    private static long Resisted(long mass, double resistance)
        => resistance <= 0 ? mass : Math.Max(1, (long)Math.Round(mass * (1 - resistance), MidpointRounding.AwayFromZero));

    /// <summary>Killing the snake that is wanted pays the killer in mass and in foods, once, and takes the mark off.</summary>
    private void PayBounty(IGameState gameState, IPlayer killer, IPlayer victim)
    {
        if (gameState.Bounty is not { } bounty || bounty.Target != victim.Guid) return;
        gameState.Bounty = null;
        StatsOf(killer)?.ClaimedBounty();
        CountForTally(killer, life => life.Bounties++);
        killer.Score += bounty.RewardMass;
        ApplyReward(gameState, killer, bounty.Reward);
        killer.FoodsEaten += Math.Max(0, bounty.FoodsCredit);
        RefreshPerks(gameState, killer);
        UpdatePlayer(killer);
        NotePicked(gameState, killer, null);
    }

    /// <summary>A strike counts in the stats of a snake only when it cost it mass.</summary>
    private void CountStrike(IPlayer player, WorldStrikeKind kind, long massLost)
    {
        if (massLost <= 0) return;
        StatsOf(player)?.Struck(kind);
    }

    /// <summary>Tells a snake how much mass it lost to something that is not a shot, at its head. Nothing when it lost none.</summary>
    private static void TellLoss(IGameState gameState, IPlayer player, long mass)
    {
        if (mass <= 0) return;
        gameState.Hits.Enqueue(new DamageDealt(Guid.Empty, player.Guid, player.CurrentPosition.X, player.CurrentPosition.Y, mass, DamageKind.Lost));
    }

    private void MoveBody(IGameState gameState, IPlayer player, IPointAxis head)
    {
        var targetLength = _snakeSizeRules.TargetLength(InitialLength, player.Score, LongestIn(gameState.Room));
        player.WidthScale = _snakeSizeRules.WidthScale(player.Score);
        var world = new WorldBounds(gameState.Room.Width, gameState.Room.Height);
        var body = _snakeBodyRules.Move(ToBodyState(player), ToPoint(head), targetLength, _snakeConfiguration.Value.HeadSize, world);
        ApplyBody(player, body);
    }

    private void ApplyBody(IPlayer player, BodyState body)
    {
        // The points as the rules worked them out, not a position object for each: see PointPath.
        player.Path = new PointPath(body.Segments as Point[] ?? body.Segments.ToArray());
        player.Trail = new PointPath(body.Trail as Point[] ?? body.Trail.ToArray());
    }

    private IPointAxis ToAxis(IPointAxis template, Point point)
    {
        var axis = _pointAxisServices.CreateWith(template);
        axis.X = point.X;
        axis.Y = point.Y;
        return axis;
    }

    private static BodyState ToBodyState(IPlayer player)
        => new(ToPoints(player.Path), ToPoints(player.Trail));

    private static Point ToPoint(IPointAxis axis) => new(axis.X, axis.Y);

    /// <summary>
    /// What a player's perks do, here and now. A snake whose perks have no script in this room gets it straight from the rules; with
    /// scripts the answer is kept for a quarter of a second.
    /// </summary>
    private PerkEffects EffectsOf(IGameState gameState, IPlayer player)
        => WithTemporaryEffects(gameState, player, BaseEffectsOf(gameState, player));

    /// <summary>
    /// What the perks of a snake do, kept with what it was worked out from: the rules ask several times a tick, and the answer only
    /// changes when the snake eats, is given a perk or a tier, or the room or the perks themselves are changed. The skills of its account are
    /// in it, as much as the room counts them (docs/PROGRESSION.md).
    /// </summary>
    private sealed record KeptEffects(int FoodsEaten, int Granted, int Surges, object? Gameplay, object Settings, object Skills, object Tree, bool HasScripts, PerkEffects Effects);

    private readonly ConcurrentDictionary<Guid, KeptEffects> _keptEffects = new();

    private KeptEffects KeptEffectsOf(IGameState gameState, IPlayer player)
    {
        var surges = 0;
        foreach (var (_, surge) in player.TierSurges) surges += surge;
        var gameplay = gameState.Room.Gameplay;
        var settings = _perkRules.SettingsToken;
        var tree = _skillTree.Current;
        if (_keptEffects.TryGetValue(player.Guid, out var kept) && kept.FoodsEaten == player.FoodsEaten && kept.Granted == player.GrantedPerks.Count
            && kept.Surges == surges && ReferenceEquals(kept.Gameplay, gameplay) && ReferenceEquals(kept.Settings, settings)
            && ReferenceEquals(kept.Skills, player.Skills) && ReferenceEquals(kept.Tree, tree))
            return kept;
        var hasScripts = _perkRules.HasScripts(player.FoodsEaten, gameState.Room, GrantedOf(player));
        // With scripts the effects depend on the moment, so only the fact is kept here.
        var effects = hasScripts ? PerkEffects.None : WithSkills(gameState, player, _perkRules.EffectsFor(player.FoodsEaten, gameState.Room, GrantedOf(player), SurgesOf(player)), tree);
        kept = new KeptEffects(player.FoodsEaten, player.GrantedPerks.Count, surges, gameplay, settings, player.Skills, tree, hasScripts, effects);
        _keptEffects[player.Guid] = kept;
        return kept;
    }

    private PerkEffects BaseEffectsOf(IGameState gameState, IPlayer player)
    {
        var plain = KeptEffectsOf(gameState, player);
        if (!plain.HasScripts) return plain.Effects;
        var now = _clock.GetUtcNow();
        if (_scriptedEffects.TryGetValue(player.Guid, out var kept) && now - kept.At < ScriptedEffectsLifetime) return kept.Effects;
        var effects = WithSkills(gameState, player, _perkRules.EffectsFor(player.FoodsEaten, gameState.Room, ContextOf(gameState, player), GrantedOf(player), SurgesOf(player)), _skillTree.Current);
        _scriptedEffects[player.Guid] = (now, effects);
        return effects;
    }

    /// <summary>
    /// The effects with what the skills of the snake's account add, scaled by how much the room counts them (<see cref="SkillTree.CapOf"/>):
    /// nothing in a room that does not, which is every room unless its host chose otherwise (docs/PROGRESSION.md).
    /// </summary>
    private PerkEffects WithSkills(IGameState gameState, IPlayer player, PerkEffects effects, SkillTreeSettings tree)
        => player.Skills.Count == 0 ? effects : SkillTree.Of(tree).Apply(effects, player.Skills, SkillTree.CapOf(gameState.Room), _perkRules.Tuning);

    /// <summary>What lasts for a moment on top of the perks: the protection after an extra life, the power-ups, and the cooldown abilities that are on.</summary>
    private PerkEffects WithTemporaryEffects(IGameState gameState, IPlayer player, PerkEffects effects)
    {
        var now = _clock.GetUtcNow();
        if (player.ProtectedUntil > now) effects = effects with { Invulnerable = true };
        effects = WithPowerUps(player, effects);
        var anyActive = false;
        foreach (var (_, timer) in player.Abilities)
            if (timer.ActiveUntil > now) { anyActive = true; break; }
        if (!anyActive) return effects;
        foreach (var spec in _perkRules.AbilitiesFor(player.FoodsEaten, gameState.Room, GrantedOf(player), SurgesOf(player)))
        {
            if (!player.Abilities.TryGetValue(spec.PerkId, out var timer) || timer.ActiveUntil <= now) continue;
            effects = spec.Effect switch
            {
                PerkEffect.ShieldBurst => effects with { Invulnerable = true },
                PerkEffect.Dash => effects with { AbilitySpeedBonus = effects.AbilitySpeedBonus + spec.Amount },
                PerkEffect.VacuumBurst => effects with { MagnetRadius = effects.MagnetRadius + spec.Amount },
                _ => effects
            };
        }
        return effects;
    }

    /// <summary>The effects with what the snake's power-ups that are on add to them.</summary>
    private PerkEffects WithPowerUps(IPlayer player, PerkEffects effects)
        => player.PowerUps.Count == 0 ? effects : PowerUpRules.Apply(effects, player.PowerUps, _clock.GetUtcNow(), _perkRules.Tuning);

    private static IReadOnlyCollection<string> GrantedOf(IPlayer player) => player.GrantedPerks.ToArray();

    /// <summary>A prize can give a perk, whatever the foods the snake has eaten. It is kept until the snake dies.</summary>
    private static void GrantPerk(IPlayer player, IFood food)
    {
        if (string.IsNullOrWhiteSpace(food.GrantsPerk) || player.GrantedPerks.Contains(food.GrantsPerk)) return;
        player.GrantedPerks.Add(food.GrantsPerk);
    }

    private ScriptContext ContextOf(IGameState gameState, IPlayer player)
    {
        var health = HealthOf(player);
        var now = _clock.GetUtcNow();
        var life = LifeOf(player);
        var snake = new ScriptSnake(
            player.Name, player.Path.Count, player.Score, player.FoodsEaten, health, health,
            player.IsBoosting, player.Perks.ToArray(),
            now.ToUnixTimeMilliseconds(), (long)Math.Max(0, (now - life.SpawnedAt).TotalMilliseconds), life.Kills);
        var room = gameState.Room;
        var view = new ScriptRoom(
            gameState.Players.Count, room.Name ?? string.Empty, room.Code ?? string.Empty, room.Width, room.Height, now.ToUnixTimeMilliseconds());
        return new ScriptContext(snake, view, life.States);
    }

    /// <summary>
    /// What a script reads as the health of a snake, its mass being its life: the mass it has against the most it had in this life, from 0
    /// to 1, and 1 for a snake that never had any.
    /// </summary>
    private double HealthOf(IPlayer player)
    {
        var best = Math.Max(player.Score, _peakScores.GetValueOrDefault(player.Guid));
        return best <= 0 ? 1.0 : Math.Clamp((double)player.Score / best, 0, 1);
    }

    public LifeTally TallyOf(IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!player.IsAlive || !_lives.TryGetValue(player.Guid, out var life)) return LifeTally.None;
        return new LifeTally(life.Kills, life.Turrets, life.Vaults, life.Prizes, life.Bounties);
    }

    /// <summary>Adds to the tally of a snake that is alive; a dead one has no life to count in, and must not start one.</summary>
    private void CountForTally(IPlayer player, Action<SnakeLife> count)
    {
        if (player.IsAlive) count(LifeOf(player));
    }

    private SnakeLife LifeOf(IPlayer player) => _lives.GetOrAdd(player.Guid, _ => new SnakeLife(_clock.GetUtcNow()));

    private void ForgetLife(IPlayer player)
    {
        ForgetRuleLife(player);
        _lives.TryRemove(player.Guid, out _);
        _scriptedEffects.TryRemove(player.Guid, out _);
        _keptEffects.TryRemove(player.Guid, out _);
    }

    /// <summary>A kill counts for the killer's life, and the scripts of its perks may give something for it. Kills of the snake itself do not count.</summary>
    private void RegisterKill(IGameState gameState, Guid killerId, IPlayer victim)
    {
        if (killerId == victim.Guid || !gameState.Players.TryGetValue(killerId, out var killer) || !killer.IsAlive) return;
        NoteKill(gameState, killer, victim);
        LifeOf(killer).Kills++;
        // A bot the host asked for is there to play against, not to earn from: killing it is no kill of the account.
        if (!OpenBots.IsOpenBot(victim)) StatsOf(killer)?.Killed(_clock.GetUtcNow());
        CreditFoods(gameState, killer, _perkRules.KillFoodsCredit);
        PayBounty(gameState, killer, victim);
        killer.Score += (long)Math.Round(victim.Score * EffectsOf(gameState, killer).PlunderShare, MidpointRounding.AwayFromZero);
        _scriptedEffects.TryRemove(killer.Guid, out _);
        if (!_perkRules.HasScripts(killer.FoodsEaten, gameState.Room, GrantedOf(killer))) return;
        var rewards = _perkRules.RewardsForKilling(
            killer.FoodsEaten, gameState.Room, ContextOf(gameState, killer), new ScriptVictim(victim.Name, victim.Path.Count, victim.Score), GrantedOf(killer));
        ApplyRewards(killer, rewards);
        _scriptedEffects.TryRemove(killer.Guid, out _);
    }

    /// <summary>What the scripts of the snake's perks give for eating this: extra mass, and a heal, which is mass too.</summary>
    private void ApplyEatingRewards(IGameState gameState, IPlayer player, IFood food)
    {
        if (!_perkRules.HasScripts(player.FoodsEaten, gameState.Room, GrantedOf(player))) return;
        var rewards = _perkRules.RewardsForEating(
            player.FoodsEaten, gameState.Room, ContextOf(gameState, player), new ScriptFood(food.Value, food.Kind == FoodKind.Prize), GrantedOf(player));
        ApplyRewards(player, rewards);
        _scriptedEffects.TryRemove(player.Guid, out _);
    }

    /// <summary>The mass a script gives, and its heal, which gives mass as a heal pulse of as many points does (<see cref="MassDamageRules.HealMass"/>).</summary>
    private void ApplyRewards(IPlayer player, ScriptRewards rewards)
    {
        var healed = rewards.Heal > 0 ? _massDamage.HealMass(rewards.Heal, player.Score) : 0;
        player.Score += rewards.Mass + healed;
    }

    private bool IsOwnShot(IObstacle obstacle, IPlayer player)
        => _trackableIdGeneratorService.IsType<IPlayer>(obstacle.CreatedyBy) && obstacle.CreatedyBy.Guid == player.Guid;

    private static SnakeBody ToSnakeBody(IPlayer player)
    {
        var points = ToPoints(player.Path);
        Point? direction = null;
        if (points.Length >= 2)
        {
            var head = points[^1];
            var neck = points[^2];
            var dx = head.X - neck.X;
            var dy = head.Y - neck.Y;
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (length > 0) direction = new Point(dx / length, dy / length);
        }
        return new SnakeBody(player.Guid, points) { HeadDirection = direction };
    }

    /// <summary>The points of a path, to read: the path's own array when it has one, which is not to be changed.</summary>
    private static Point[] ToPoints(IEnumerable<IPointAxis> path)
        => path is PointPath points ? points.Points : path.Select(ToPoint).ToArray();

    /// <summary>Kills the snake, unless a life saves it. True when it died.</summary>
    private bool KillPlayer(IGameState gameState, IPlayer player)
    {
        if (!player.IsAlive) return false;
        if (TrySaveWithLife(gameState, player)) return false;
        player.IsAlive = false;
        player.BoostTrailOwed = 0;
        player.PowerUps = new List<ActivePowerUp>();
        ForgetLife(player);
        StatsOf(player)?.Died();
        FinishStats(player);
        DropPellets(gameState, player);
        UpdatePlayer(player);
        return true;
    }

    /// <summary>
    /// Spends an extra life, if the snake has one: it keeps a share of the mass it had before what would have killed it (the rest falls as
    /// food where it was), and cannot be hurt for a few seconds. The client is told with a <see cref="DamageKind.Saved"/> notice.
    /// </summary>
    private bool TrySaveWithLife(IGameState gameState, IPlayer player)
    {
        var lives = BaseEffectsOf(gameState, player).ExtraLives + player.BonusLives - player.LivesUsed;
        if (lives <= 0) return false;
        player.LivesUsed++;
        player.LivesLeft = lives - 1;
        var kept = (long)Math.Floor(player.Score * _perkRules.ExtraLifeKeepShare);
        foreach (var drop in _deathDropRules.Plan(player.Score - kept, ToPoints(player.Path))) AddPellet(gameState, drop, player.BackgroundColor);
        player.Score = kept;
        player.ProtectedUntil = _clock.GetUtcNow().AddSeconds(_perkRules.ExtraLifeProtectSeconds);
        var head = player.CurrentPosition;
        gameState.Hits.Enqueue(new DamageDealt(Guid.Empty, player.Guid, head.X, head.Y, player.LivesLeft, DamageKind.Saved));
        UpdatePlayer(player);
        return true;
    }

    public void AttachAccount(IPlayer player, Guid accountId)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.AccountId = accountId;
        _lifeStats.TryAdd(player.Guid, LifeStats.Begin(_clock.GetUtcNow(), player.Score, player.Path.Count));
        NoteAccount(player, accountId);
    }

    public LifeStatsReport? FinishedStatsOf(IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return _finishedStats.TryGetValue(player.Guid, out var report) ? report : null;
    }

    /// <summary>The stats of the life the snake is playing; null for a guest, and once the life is over.</summary>
    private LifeStats? StatsOf(IPlayer player)
        => player.AccountId is not null && _lifeStats.TryGetValue(player.Guid, out var stats) ? stats : null;

    /// <summary>Ends the life of a signed-in snake, if it is still counted: its last mass and length count, and its report is made.</summary>
    private void FinishStats(IPlayer player)
    {
        if (player.AccountId is null || !_lifeStats.TryRemove(player.Guid, out var stats)) return;
        stats.Observe(player.Score, player.Path.Count);
        _finishedStats[player.Guid] = stats.Finish(_clock.GetUtcNow(), Guid.NewGuid());
    }

    private void ObservePeak(IPlayer player)
    {
        if (!_peakScores.TryGetValue(player.Guid, out var peak) || player.Score > peak) _peakScores[player.Guid] = player.Score;
    }

    /// <summary>
    /// Tells the best score of the life of a snake that is removed, for the score boards of the lobby: people and the bots that pass for
    /// them, never a bot that plays openly as one (<see cref="OpenBots"/>), which is in its room only.
    /// </summary>
    private void ReportScore(IPlayer player)
    {
        _peakScores.TryRemove(player.Guid, out var peak);
        if (OpenBots.IsOpenBot(player)) return;
        _scoreReporter?.Report(player.Name, player.AccountId, Math.Max(peak, player.Score));
    }

    /// <summary>Sends the report of a life that ended, once: it is forgotten as it goes.</summary>
    private void ReportStats(IPlayer player)
    {
        if (player.AccountId is not Guid accountId || !_finishedStats.TryRemove(player.Guid, out var report)) return;
        _statsReporter?.Report(accountId, report);
    }

    private void DropPellets(IGameState gameState, IPlayer player)
    {
        var drops = _deathDropRules.Plan(player.Score, ToPoints(player.Path)).ToList();
        if (drops.Count >= _rulesOptions.Current.WholeSnakeLeastPellets)
        {
            if (_remains.Count >= MaxRemainsTracked) _remains.Clear();
            _remains[player.Guid] = new Remains(drops.Count);
        }
        foreach (var drop in drops)
            AddPellet(gameState, drop, player.BackgroundColor, player.Guid);
    }

    /// <summary>Notes a pellet of a dead snake eaten; the snake that ate the last one having eaten them all ate it whole.</summary>
    private void AteFromRemains(Guid corpse, IPlayer eater)
    {
        if (!_remains.TryGetValue(corpse, out var remains)) return;
        remains.EatenBy[eater.Guid] = remains.EatenBy.GetValueOrDefault(eater.Guid) + 1;
        if (--remains.Left > 0) return;
        _remains.TryRemove(corpse, out _);
        if (remains.EatenBy[eater.Guid] == remains.Pellets) StatsOf(eater)?.AteWholeSnake();
    }

    public void CountZoneSurvived(IGameState gameState)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        foreach (var player in gameState.Players.Values.Where(player => player.IsAlive))
            StatsOf(player)?.SurvivedZone();
    }

    private void AddPellet(IGameState gameState, PelletDrop drop, IColor color, Guid? corpse = null)
    {
        var pellet = new Food(Guid.NewGuid())
        {
            Position = _pointAxisServices.Create((int)drop.Position.X, (int)drop.Position.Y),
            Color = color,
            Value = drop.Value,
            Corpse = corpse
        };
        gameState.Foods.Add(pellet.Guid, pellet);
    }

    public IPlayer? GetPlayer(IGameState gameState, ITrackableId trackableId)
    {
        return gameState.Players.TryGetValue(trackableId.Guid, out var player) ? player : null;
    }

    public Task MoveObstacles(IGameState gameState)
    {
        var toRemove = new List<Guid>();

        foreach (var obstacleRecord in gameState.Obstacles)
        {
            var id = obstacleRecord.Key;
            var obstacle = obstacleRecord.Value;

            var tickRateMilliseconds = _tickRateService.TickRate.TotalMilliseconds;
            var speedFactor = _snakeConfiguration.Value.Speed * 2 * obstacle.SpeedFactor;
            var movementPerTickX = obstacle.Direction.Axis.X * speedFactor / (1000 / tickRateMilliseconds);
            var movementPerTickY = obstacle.Direction.Axis.Y * speedFactor / (1000 / tickRateMilliseconds);

            var newCurrentPosition = _pointAxisServices.CreateWith(obstacle.CurrentPosition);
            newCurrentPosition.X += movementPerTickX * _snakeConfiguration.Value.HeadSize;
            newCurrentPosition.Y += movementPerTickY * _snakeConfiguration.Value.HeadSize;


            if (gameState.Maze is { } maze && ShotHitsWall(maze, obstacle.CurrentPosition, newCurrentPosition))
            {
                toRemove.Add(id);
                continue;
            }

            obstacle.Travelled += Math.Sqrt(
                Math.Pow(newCurrentPosition.X - obstacle.CurrentPosition.X, 2) + Math.Pow(newCurrentPosition.Y - obstacle.CurrentPosition.Y, 2));
            if (!double.IsInfinity(obstacle.Range)) GoRoundTheEdge(newCurrentPosition, gameState.Room);
            obstacle.CurrentPosition = newCurrentPosition;
            if (_obstacleService.IsOnEndPosition(obstacle))
                toRemove.Add(id); 
        }

        foreach (var id in toRemove) gameState.Obstacles.Remove(id);

        return Task.CompletedTask;

    }

    /// <summary>The world wraps for a shot as it does for a snake: one that leaves on a side comes back on the other.</summary>
    private static void GoRoundTheEdge(IPointAxis position, IRoom room)
    {
        var wrapped = ShotRangeRules.Wrapped(new Point(position.X, position.Y), room.Width, room.Height);
        (position.X, position.Y) = (wrapped.X, wrapped.Y);
    }

    private bool PlayerCurrentPositionCollideWithObstacle(IObstacle obstacle, IPlayer player)
    {
        var playerCurrentPosition = player.CurrentPosition;
        var obstaclePosition = obstacle.CurrentPosition;
        return playerCurrentPosition.X <= obstaclePosition.X + _snakeConfiguration.Value.HeadSize &&
               playerCurrentPosition.X + _snakeConfiguration.Value.HeadSize >= obstaclePosition.X &&
               playerCurrentPosition.Y <= obstaclePosition.Y + _snakeConfiguration.Value.HeadSize &&
               playerCurrentPosition.Y + _snakeConfiguration.Value.HeadSize >= obstaclePosition.Y;

    }

    private bool UpdatePlayer(IPlayer player)
    {

        foreach (var (roomId, gameState) in _gameState)
        {
            if (!gameState.Players.ContainsKey(player.Guid)) continue;
            _playerService.Save(player);
            _playerRoomService.UpdatePlayer(player, gameState.Room);
            _gameState[roomId].Players[player.Guid] = player;
            return true;
        }
        return false;
    }

    /// <summary>The directions a new snake can first go, as the known directions list them.</summary>
    private IReadOnlyList<KeyValuePair<Direction, IPointAxis>> KnownDirections()
    {
        var known = new List<KeyValuePair<Direction, IPointAxis>>();
        for (var index = 0; index < _knowDirectionsService.Count; index++)
            if (_knowDirectionsService.Knows(index) && _knowDirectionsService.Get(index) is { } direction)
                known.Add(direction);
        return known;
    }

    /// <summary>
    /// The room as the spawn rule sees it: the living snakes, the strikes about to fall, the mines, the turret and the vault, the maze and
    /// the safe zone. The middles the events measure from are moved by half a head into the frame of the segments.
    /// </summary>
    private SpawnWorld SpawnWorldOf(IGameState gameState)
    {
        var half = _snakeConfiguration.Value.HeadSize / 2.0;
        Point Shifted(double x, double y) => new(x - half, y - half);
        var hazards = new List<SpawnHazard>();
        foreach (var (_, strike) in gameState.Strikes) hazards.Add(new SpawnHazard(Shifted(strike.X, strike.Y), strike.Radius));
        foreach (var (_, mine) in gameState.Mines) hazards.Add(new SpawnHazard(Shifted(mine.X, mine.Y), Math.Max(mine.Radius, mine.TriggerRadius)));
        if (gameState.Boss is { } boss) hazards.Add(new SpawnHazard(Shifted(boss.X, boss.Y), boss.Size / Math.Sqrt(2)));
        if (gameState.Vault is { } vault) hazards.Add(new SpawnHazard(Shifted(vault.X, vault.Y), vault.Size / Math.Sqrt(2)));
        var areas = gameState.Maze is { } maze
            ? new[] { new SpawnArea(maze.X, maze.Y, maze.Walls.BlockColumns * maze.Unit, maze.Walls.BlockRows * maze.Unit) }
            : [];
        var zone = gameState.Zone is { } worldZone
            ? new SpawnZone(Shifted(worldZone.X, worldZone.Y), worldZone.Radius, worldZone.FinalRadius)
            : (SpawnZone?)null;
        var snakes = gameState.Players.Values.Where(player => player.IsAlive && player.Path.Count > 0)
            .Select(player => new SpawnSnake(ToPoints(player.Path), WidthOf(player)))
            .ToArray();
        return new SpawnWorld(gameState.Room.Width, gameState.Room.Height, _snakeConfiguration.Value.HeadSize, InitialLength)
        {
            Snakes = snakes, Hazards = hazards, Areas = areas, Zone = zone
        };
    }

    /// <summary>Brings the points of a body that lie past an edge of the room round to the other side, as the world wraps.</summary>
    private static IList<IPointAxis> WrapInto(IRoom room, IList<IPointAxis> points)
    {
        foreach (var point in points)
        {
            point.X = (point.X % room.Width + room.Width) % room.Width;
            point.Y = (point.Y % room.Height + room.Height) % room.Height;
        }
        return points;
    }

    /// <summary>A new snake cannot be hurt for <see cref="SnakeRulesOptions.SpawnProtectionSeconds"/>, and passes through the others meanwhile.</summary>
    private void ProtectNewborn(IPlayer player)
    {
        var seconds = _rulesOptions.Current.SpawnProtectionSeconds;
        if (seconds <= 0) return;
        var until = _clock.GetUtcNow().AddSeconds(seconds);
        player.ProtectedUntil = player.SpawnProtectedUntil = until;
    }

    /// <summary>
    /// Ends the protection a snake was born with, when it shoots: it is no cover for an attack. A protection something else gave it for
    /// longer (a shield, a power-up) is kept.
    /// </summary>
    private static void EndSpawnProtection(IPlayer player)
    {
        if (player.SpawnProtectedUntil is not { } born) return;
        if (player.ProtectedUntil == born) player.ProtectedUntil = null;
        player.SpawnProtectedUntil = null;
    }

    /// <summary>Whether the snake was born a moment ago and is still protected for it.</summary>
    private static bool IsNewborn(IPlayer player, DateTimeOffset now) => player.SpawnProtectedUntil > now;

    /// <summary>The body of a new snake, tail first: the rest of it laid out behind the head, against the way it goes, and the head last.</summary>
    public IList<IPointAxis> GenerateInitialPath(IPointAxis initialPosition, IPointAxis initialDirection)
    {
        var initialPath = new List<IPointAxis>().AddValue(initialPosition);
        for (var size = 1; size <= _snakeConfiguration.Value.InitialSnakeSize; size++)
            initialPath
                .Insert(0, new PointAxis()
                {

                    X = initialPosition.X - (initialDirection.X * size * _snakeConfiguration.Value.HeadSize),
                    Y = initialPosition.Y - (initialDirection.Y * size * _snakeConfiguration.Value.HeadSize)
                });
        return initialPath;
    }

    public KeyValuePair<Direction, IPointAxis>? RandomDirection()
    {
        var randomNumber = RandomHelper.RandomNumber(0, _knowDirectionsService.Count);
        return _knowDirectionsService.Knows(randomNumber)
            ? _knowDirectionsService.Get(randomNumber)
            : RandomDirection();
    }

    public IPointAxis GenerateInitialPosition(in int snakeConfigurationHeadSize,
        in int xMaxValue, in int yMaxValue)
        =>
            RandomHelper.RandomPosition(
                xMinValue: 0,
                xMaxValue: xMaxValue,
                yMinValue: 0,
                yMaxValue: yMaxValue);
    public IColor GetAvailableColor(IRoom room)
    {
        var color = RandomHelper.RandomColor();
        return IsColorBeeingUsed(room, color)
            ? GetAvailableColor(room)
            : new Color(color, color);

    }

    public IPointAxis GetAvailablePosition(IRoom room)
    {
        var position = RandomHelper.RandomPosition(
                       xMinValue: 0,
                                  xMaxValue: room.Width,
                                  yMinValue: 0,
                                  yMaxValue: room.Height);
        return HasPositionBeeingUsed(room, position)
            ? GetAvailablePosition(room)
            : position;

    }
    public IFood GenerateFood(IRoom room)
    {
        var game = GetGameState(room);
        var color = GetRandomAvailableColor(room);
        var position = RandomHelper.RandomPosition(
            xMinValue: 0,
            xMaxValue: room.Width,
            yMinValue: 0,
            yMaxValue: room.Height);
        if (game.Foods.ContainsKey(Guid.NewGuid())) return GenerateFood(room);
        var food = new Food(Guid.NewGuid())
        {
            Position = position,
            Color = new Color(color, color),
            Value = _food.Current.FoodValue,
        };

        game.Foods.Add(food.Guid, food);
        return food;
    }
    public string GetRandomAvailableColor(IRoom room)
    {
        var color = RandomHelper.RandomColor();
        return IsColorBeeingUsed(room, color)
            ? GetRandomAvailableColor(room)
            : color;
    }
    public bool IsColorBeeingUsed(IRoom room, string color)
    => AnyCharWithColor(room, color) || AnyFoodWithColor(room, color);
    public bool AnyCharWithColor(IRoom room, string color) => GetGameState(room).Players.Values.Any(p => p.BackgroundColor.FillColor == color);
    public bool AnyFoodWithColor(IRoom room, string color) => GetGameState(room).Foods.Any(p => p.Value.Color.FillColor == color);
    public virtual bool HasPositionBeeingUsed(IRoom room, IPointAxis position, int delta = 0)
        => AnyCharInPosition(room, position, delta) || AnyFoodInPosition(room, position, delta);

    public bool AnyCharInPosition(IRoom room, IPointAxis position, int delta = 0)
        => GetGameState(room).Players.Values.Select(p => p.CurrentPosition).ToList().GetNearBy(position, delta).Any();


    public bool AnyFoodInPosition(IRoom room, IPointAxis position, int delta = 0)
        => GetGameState(room).Foods.Select(c => c.Value.Position).ToList().GetNearBy(position, delta).Any();

    public void RemoveGameState(ITrackableId roomId) => _gameState.TryRemove(roomId.Guid, out _);

    public IGameState GetGameState(ITrackableId roomId)
    {
        if (_gameState.TryGetValue(roomId.Guid, out var gameState)) return gameState;
        var room = _roomsService.GetRoom(roomId);
        if (room is null && _roomsService.CanCreate())
            room = _roomsService.CreateRoom();
        else if (room is null)
            throw new UnableToCreateRoomException();

        gameState = new GameState(room);
        _gameState.TryAdd(roomId.Guid, gameState);

        return gameState;
    }

    public IReadOnlyList<IPlayer> StrikeArea(IGameState gameState, double x, double y, double radius, WorldStrikeKind kind, bool headsToo)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (headsToo) return StrikeArea(gameState, x, y, radius, kind);
        var headSize = _snakeConfiguration.Value.HeadSize;
        var resisted = kind == WorldStrikeKind.Meteor ? PerkRules.Meteors : PerkRules.Lightning;
        foreach (var player in gameState.Players.Values.Where(player => player.IsAlive).ToArray())
        {
            if (EffectsOf(gameState, player).Invulnerable) continue;
            var hit = WorldEventRules.Resolve(ToPoints(player.Path), new Point(x, y), radius, headSize);
            if (hit.Reached.Count > 0) StrikeBody(gameState, player, hit.Reached, EffectsOf(gameState, player).ResistanceTo(resisted), kind);
        }
        return [];
    }

    public IFood? RainFood(IGameState gameState, double x, double y, long value, double roomShare)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        if (gameState.Foods.Count >= MaxFoodsOf(gameState.Room) * roomShare) return null;
        var color = GetRandomAvailableColor(gameState.Room);
        var food = new Food(Guid.NewGuid())
        {
            Position = _pointAxisServices.Create((int)Math.Round(x), (int)Math.Round(y)),
            Color = new Color(color, color),
            Value = Math.Max(1, value),
        };
        gameState.Foods.Add(food.Guid, food);
        return food;
    }

    public void RefreshPowerUp(IGameState gameState, IPlayer player, string effect, double amount, DateTimeOffset until)
    {
        ArgumentNullException.ThrowIfNull(gameState);
        ArgumentNullException.ThrowIfNull(player);
        var now = _clock.GetUtcNow();
        player.PowerUps = PowerUpRules.Refresh(player.PowerUps, effect, amount, until, now).ToList();
        if (PerkReward.PowerUpKindOf(effect)?.Effect == PowerUpKind.Invulnerable)
            player.ProtectedUntil = new[] { player.ProtectedUntil ?? now, until }.Max();
        player.AutoFire = WithPowerUps(player, BaseEffectsOf(gameState, player)).AutoFire;
    }
}
