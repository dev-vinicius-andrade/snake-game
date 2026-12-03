using System.Text.Json;
using Domain.Game.Entities;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Domain.Game.Tests;

/// <summary>The rule runner (docs/RULE_MECHANICS.md) over moments told to it by hand and a world that writes down what it is asked.</summary>
public sealed class RuleRunnerTests
{
    /// <summary>A clock whose stopwatch moves <see cref="Step"/> milliseconds every time it is read, so a firing can be made slow.</summary>
    private sealed class FakeTime(DateTimeOffset now) : TimeProvider
    {
        private long _stamp;
        public DateTimeOffset Now { get; set; } = now;
        public long Step { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _stamp += Step;
    }

    /// <summary>A world that keeps what it is asked to do, and allocates nothing for coins and experience.</summary>
    private sealed class FakeWorld : IRuleWorld
    {
        public long Mass;
        public long Coins;
        public long Xp;
        public double Alive;
        public readonly List<(IPlayer Player, long Mass, bool CanKill)> Taken = [];
        public readonly List<(IPlayer Player, string Kind, double Amount, int Seconds)> PowerUps = [];
        public bool Throws;
        public bool KillsOnTake;
        public bool CameBackAnswer;
        public Action? DuringEffect;
        /// <summary>The snake that cannot be described, or whose head cannot be found: the world fails for it outside any firing.</summary>
        public IPlayer? CannotDescribe;
        public IPlayer? CannotFindHead;

        public RuleSnake Describe(IPlayer player)
            => ReferenceEquals(player, CannotDescribe)
                ? throw new InvalidOperationException("no description")
                : new(player.Score, player.Path?.Count ?? 0, Alive, player.IsBoosting ? 1 : 0);

        public Point HeadOf(IPlayer player)
            => ReferenceEquals(player, CannotFindHead) ? throw new InvalidOperationException("no head") : new(player.CurrentPosition.X, player.CurrentPosition.Y);
        public bool CameBack(IPlayer player) => CameBackAnswer;

        public long GiveMass(IGameState gameState, IPlayer player, long mass)
        {
            if (Throws) throw new InvalidOperationException("boom");
            DuringEffect?.Invoke();
            Mass += mass;
            return mass;
        }

        public bool TakeMass(IGameState gameState, IPlayer player, long mass, bool canKill)
        {
            Taken.Add((player, mass, canKill));
            return KillsOnTake;
        }

        public void GivePowerUp(IGameState gameState, IPlayer player, string kind, double amount, int seconds) => PowerUps.Add((player, kind, amount, seconds));
        public long CountRuleCoins(IPlayer player, long coins) => Coins += coins;
        public long CountRuleXp(IPlayer player, long xp) => Xp += xp;
    }

    private readonly FakeTime _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly IGameStateService _gameStates = Substitute.For<IGameStateService>();
    private readonly FakeWorld _world = new();
    /// <summary>A real room, not a substitute: a substitute writes down every call, which the allocation tests would count.</summary>
    private readonly Room _room = new(Guid.NewGuid()) { Width = 2000, Height = 1000, Gameplay = RoomGameplay.Default };
    private readonly GameState _state;
    private readonly List<RuleFailure> _failures = [];
    private readonly List<(double X, double Y, long Value)> _rained = [];
    private double _roll = 0.5;
    private readonly Player _ana;
    private readonly Player _bob;

    public RuleRunnerTests()
    {
        _state = new GameState(_room);
        _ana = AddPlayer("ana", 1000, 500, 100);
        _bob = AddPlayer("bob", 200, 200, 300);
        _gameStates.RainFood(default!, default, default, default, default).ReturnsForAnyArgs(call =>
        {
            if (_rained.Count >= 25) return null;
            _rained.Add((call.ArgAt<double>(1), call.ArgAt<double>(2), call.ArgAt<long>(3)));
            return Substitute.For<IFood>();
        });
        _gameStates.StrikeArea(default!, default, default, default, default, default).ReturnsForAnyArgs([]);
    }

    private Player AddPlayer(string name, double x, double y, long score)
    {
        var player = new Player(Guid.NewGuid(), name) { Id = "conn-" + name, CurrentPosition = new PointAxis { X = x, Y = y }, Score = score, Path = [] };
        _state.Players.Add(player.Guid, player);
        return player;
    }

    private (RuleRunner Runner, RuleMechanicCatalog Catalog, RuleMoments Moments) Runner(params RuleMechanicDefinition[] rules)
        => Runner(new EventMassLedger(), rules);

    private (RuleRunner Runner, RuleMechanicCatalog Catalog, RuleMoments Moments) Runner(EventMassLedger ledger, params RuleMechanicDefinition[] rules)
    {
        var catalog = new RuleMechanicCatalog(rules);
        var moments = new RuleMoments(catalog);
        return (new RuleRunner(catalog, moments, _gameStates, _world, ledger, _time, () => _roll, failed: _failures.Add), catalog, moments);
    }

    private static RuleMechanicDefinition Rule(string id, RuleTrigger trigger, string? when, params RuleMechanicEffect[] effects) => new()
    {
        Id = id, Status = RuleMechanicStatus.Live, Trigger = trigger, When = when, Effects = effects.ToList(),
        EverySeconds = trigger == RuleTrigger.Tick ? 2 : null,
    };

    private static RuleMechanicEffect Mass(string amount, RuleTarget target = RuleTarget.Self) => new() { Effect = RuleEffectKind.GiveMass, Amount = amount, Target = target };

    private static RuleMechanicEffect Coins(string amount) => new() { Effect = RuleEffectKind.GiveCoins, Amount = amount };

    private RuleSnake Self(IPlayer player) => _world.Describe(player);

    private void Tell(RuleMoments moments, RuleTrigger trigger, IPlayer snake, IPlayer? other = null, double a = 0, double b = 0, double c = 0)
        => moments.Record(_room.Guid, trigger, snake, other, Self(snake), a, b, c);

    private IReadOnlyList<IPlayer> Pass(RuleRunner runner, double seconds = 1 / 60.0)
    {
        _time.Now = _time.Now.AddSeconds(seconds);
        return runner.Update(_state);
    }

    [Fact]
    public void TheExampleOfTheDesign_AKillOfASnakeTwiceItsMass_GivesThreeSecondsOfSpeed_ASmallerKillNothing()
    {
        var (runner, _, moments) = Runner(RuleMechanicRulesTests.GiantSlayer() with { Status = RuleMechanicStatus.Live });

        Tell(moments, RuleTrigger.Kill, _ana, _bob, a: 150, b: 20);
        Pass(runner);
        Assert.Empty(_world.PowerUps);

        Tell(moments, RuleTrigger.Kill, _ana, _bob, a: 200, b: 20);
        Pass(runner);
        Assert.Equal(((IPlayer)_ana, "BoostSpeed", 2.0, 3), Assert.Single(_world.PowerUps));
    }

    [Fact]
    public void ATrialRule_RunsOnlyInARoomThatSwitchedItOn_ALiveOne_UnlessSwitchedOff()
    {
        var (runner, _, moments) = Runner(Rule("trial", RuleTrigger.Eat, null, Mass("1")) with { Status = RuleMechanicStatus.Trial });

        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        Assert.Equal(0, _world.Mass);

        _room.Gameplay = RoomGameplay.Default.WithToggle(RuleMechanicRules.ToggleKind, "trial", true);
        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        Assert.Equal(1, _world.Mass);

        var (live, _, liveMoments) = Runner(Rule("live", RuleTrigger.Eat, null, Mass("1")));
        _room.Gameplay = RoomGameplay.Default.WithToggle(RuleMechanicRules.ToggleKind, "live", false);
        Tell(liveMoments, RuleTrigger.Eat, _ana);
        Pass(live);
        Assert.Equal(1, _world.Mass);
    }

    [Fact]
    public void AnOffRule_IsNotEvenTold_OfItsMoments()
    {
        var (_, catalog, moments) = Runner(Rule("off", RuleTrigger.Eat, null, Mass("1")) with { Status = RuleMechanicStatus.Off });

        Assert.False(catalog.Wants(RuleTrigger.Eat));
        Assert.False(moments.Wants(RuleTrigger.Eat));
    }

    [Fact]
    public void ACooldown_IsPerSnakeAndPerRule()
    {
        var (runner, _, moments) = Runner(Rule("cool", RuleTrigger.Eat, null, Mass("1")) with { CooldownSeconds = 5 });

        Tell(moments, RuleTrigger.Eat, _ana);
        Tell(moments, RuleTrigger.Eat, _ana);
        Tell(moments, RuleTrigger.Eat, _bob);
        Pass(runner);
        Assert.Equal(2, _world.Mass);

        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner, 4);
        Assert.Equal(2, _world.Mass);

        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner, 1.1);
        Assert.Equal(3, _world.Mass);
    }

    [Fact]
    public void MostPerLife_CountsEachSnakeOnItsOwn()
    {
        var (runner, _, moments) = Runner(Rule("twice", RuleTrigger.Eat, null, Mass("1")) with { MostPerLife = 2 });

        for (var eat = 0; eat < 5; eat++) Tell(moments, RuleTrigger.Eat, _ana);
        Tell(moments, RuleTrigger.Eat, _bob);
        Pass(runner);

        Assert.Equal(3, _world.Mass);
    }

    [Fact]
    public void TheChance_IsRolledAfterTheCondition()
    {
        var (runner, _, moments) = Runner(Rule("lucky", RuleTrigger.Eat, null, Mass("1")) with { Chance = 0.4 });

        _roll = 0.5;
        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        Assert.Equal(0, _world.Mass);

        _roll = 0.3;
        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        Assert.Equal(1, _world.Mass);
    }

    public static TheoryData<RuleTrigger, double, double, double, string> InputsOfEachTrigger => new()
    {
        { RuleTrigger.Eat, 4, 0, 0, "foodValue == 4" },
        { RuleTrigger.Hit, 1, 25, 300, "(head == 1) * (massTaken == 25) * (otherMass == 300)" },
        { RuleTrigger.Hurt, 0, 12, 2, "(head == 0) * (massTaken == 12) * (cause == 2)" },
        { RuleTrigger.Kill, 300, 44, 0, "(otherMass == 300) * (otherLength == 44)" },
        { RuleTrigger.Boost, 3, 0, 0, "massSpent == 3" },
        { RuleTrigger.PickPerk, 2, 5, 0, "(tier == 2) * (perksHeld == 5)" },
    };

    [Theory]
    [MemberData(nameof(InputsOfEachTrigger))]
    public void EveryTrigger_ReadsItsInputs_AndTheCommonOnes(RuleTrigger trigger, double a, double b, double c, string when)
    {
        _world.Alive = 42;
        _ana.IsBoosting = true;
        var (runner, _, moments) = Runner(Rule("inputs", trigger, $"({when}) * (mass == 100) * (aliveSeconds == 42) * (boosting == 1)", Coins("1")));

        Tell(moments, trigger, _ana, RuleMechanicInputs.HasOther(trigger) ? _bob : null, a, b, c);
        Pass(runner);

        Assert.Equal(1, _world.Coins);
    }

    [Fact]
    public void ABirth_IsReadWhenTheRunnerGetsToIt_AndSaysWhetherTheLifeWasKept()
    {
        var (runner, _, moments) = Runner(Rule("back", RuleTrigger.Spawn, "(livesKept == 1) * (mass == 250)", Coins("2")));

        moments.RecordLate(_room.Guid, RuleTrigger.Spawn, _ana);
        _ana.Score = 250;
        _world.CameBackAnswer = true;
        Pass(runner);

        Assert.Equal(2, _world.Coins);
    }

    [Fact]
    public void ALevelUp_ReadsTheLevel()
    {
        var (runner, _, moments) = Runner(Rule("level", RuleTrigger.LevelUp, "level == 7", Coins("3")));

        moments.RecordLate(_room.Guid, RuleTrigger.LevelUp, _ana, 7);
        Pass(runner);

        Assert.Equal(3, _world.Coins);
    }

    [Fact]
    public void ALevelUp_IsKeptPerAccount_UntilItsNextSpawnTakesIt()
    {
        var (_, _, moments) = Runner();
        var account = Guid.NewGuid();

        moments.LeveledUp(account, 4);

        Assert.True(moments.TakeLevelUp(account, out var level));
        Assert.Equal(4, level);
        Assert.False(moments.TakeLevelUp(account, out _));
    }

    [Fact]
    public void ATickRule_ComesEveryEverySecondsOfALivingSnake_WithTheZone()
    {
        var (runner, _, _) = Runner(Rule("tick", RuleTrigger.Tick, "(inZone == 0) * (distanceToEdge == 300)", Coins("1")) with { EverySeconds = 2 });
        _state.Zone = new WorldZone(1000, 500, 200, 100, WorldZonePhase.Closing, _time.Now.AddMinutes(1));
        _bob.IsAlive = false;

        Pass(runner);
        Pass(runner, 1);
        Assert.Equal(0, _world.Coins);
        Pass(runner, 1.05);
        Assert.Equal(0, _world.Coins);

        _ana.CurrentPosition = new PointAxis { X = 1500, Y = 500 };
        Pass(runner, 2);
        Assert.Equal(1, _world.Coins);
        Pass(runner, 0.5);
        Assert.Equal(1, _world.Coins);
        Pass(runner, 1.5);
        Assert.Equal(2, _world.Coins);
    }

    [Fact]
    public void ATickRule_WithoutAZone_HasTheSnakeInIt_AndTheEdgeAsFarAsItGoes()
    {
        var (runner, _, _) = Runner(Rule("tick", RuleTrigger.Tick, "(inZone == 1) * (distanceToEdge == 100000)", Coins("1")));

        Pass(runner);
        Pass(runner, 2.1);

        Assert.Equal(2, _world.Coins);
    }

    [Fact]
    public void EnterEvent_FiresWhenAHeadEntersTheCircleOfACustomEvent_OnceUntilItLeaves()
    {
        var (runner, _, _) = Runner(Rule("enter", RuleTrigger.EnterEvent, "(strikes == 0) * (secondsLeft == 30)", Coins("1")));
        var look = new CustomEventLook("Rush", null, null, null, "mdi-star", "#ffd23f", "shower", null, null, true);
        _state.CustomEvents[1] = new WorldCustomEvent(1, look, _time.Now, _time.Now.AddSeconds(30), 1500, 500, 100);

        Pass(runner, 0);
        Assert.Equal(0, _world.Coins);

        _ana.CurrentPosition = new PointAxis { X = 1450, Y = 500 };
        Pass(runner, 0);
        Pass(runner, 0);
        Assert.Equal(1, _world.Coins);

        _ana.CurrentPosition = new PointAxis { X = 1000, Y = 500 };
        Pass(runner, 0);
        _ana.CurrentPosition = new PointAxis { X = 1550, Y = 520 };
        Pass(runner, 0);
        Assert.Equal(2, _world.Coins);
    }

    [Fact]
    public void EnterEvent_FiresForTheMaze_Too()
    {
        var (runner, _, _) = Runner(Rule("maze", RuleTrigger.EnterEvent, "strikes == 0", Coins("1")));
        _state.Maze = new WorldMaze(1200, 400, 3, 1, 3, 50, 1, 15, _time.Now.AddMinutes(4), new TextWalls("...", "..."), Guid.NewGuid(), 1);

        Pass(runner);
        _ana.CurrentPosition = new PointAxis { X = 1210, Y = 410 };
        Pass(runner);

        Assert.Equal(1, _world.Coins);
    }

    [Fact]
    public void GiveMass_IsAtMost200AFiring_AndTheRoomsCapOfMintedMass()
    {
        var (runner, _, moments) = Runner(new EventMassLedger(perRoomHour: 450), Rule("rich", RuleTrigger.Eat, null, Mass("200")));

        for (var eat = 0; eat < 3; eat++) Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);

        Assert.Equal(450, _world.Mass);
    }

    [Fact]
    public void TakeMass_GoesThroughTheWorld_WithItsAmountAndWhetherItKills_AndASnakeItKilledIsReturned()
    {
        _world.KillsOnTake = true;
        var (runner, _, moments) = Runner(Rule("thorns", RuleTrigger.Hurt, null, new RuleMechanicEffect { Effect = RuleEffectKind.TakeMass, Target = RuleTarget.Other, Amount = "massTaken * 2", CanKill = true }));

        Tell(moments, RuleTrigger.Hurt, _ana, _bob, b: 9);
        var died = Pass(runner);

        Assert.Equal(((IPlayer)_bob, 18L, true), Assert.Single(_world.Taken));
        Assert.Same(_bob, Assert.Single(died));
    }

    [Fact]
    public void AnEffectOnTheOtherSnake_WithoutOne_DoesNothing()
    {
        var (runner, _, moments) = Runner(Rule("other", RuleTrigger.Hurt, null, Mass("5", RuleTarget.Other)));

        Tell(moments, RuleTrigger.Hurt, _ana, null, c: 1);
        Pass(runner);

        Assert.Equal(0, _world.Mass);
    }

    [Fact]
    public void AnEffect_OnADeadSnake_GivesItNothing()
    {
        var (runner, _, moments) = Runner(Rule("dead", RuleTrigger.Hurt, null, Mass("5"), Coins("5")));
        _ana.IsAlive = false;

        Tell(moments, RuleTrigger.Hurt, _ana);
        Pass(runner);

        Assert.Equal((0L, 0L), (_world.Mass, _world.Coins));
    }

    [Fact]
    public void APowerUp_LastsAtMost120Seconds_ASwitchReadsNoAmount()
    {
        var (runner, _, moments) = Runner(Rule("shield", RuleTrigger.Eat, null,
            new RuleMechanicEffect { Effect = RuleEffectKind.PowerUp, Kind = "invulnerable", Seconds = "min(120, foodValue)" }));

        Tell(moments, RuleTrigger.Eat, _ana, a: 500);
        Pass(runner);

        Assert.Equal(((IPlayer)_ana, "Invulnerable", 0.0, 120), Assert.Single(_world.PowerUps));
    }

    [Fact]
    public void DropFood_FallsAroundTheHead_AtMost20_UntilTheRoomIsFull()
    {
        var (runner, _, moments) = Runner(Rule("rain", RuleTrigger.Eat, null, new RuleMechanicEffect { Effect = RuleEffectKind.DropFood, Count = "20", Value = "4" }));

        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        Assert.Equal(20, _rained.Count);
        Assert.All(_rained, food => Assert.True(Math.Sqrt(Math.Pow(food.X - 1000, 2) + Math.Pow(food.Y - 500, 2)) <= RuleMechanicLimits.DropFoodSpread + 1e-9));
        Assert.All(_rained, food => Assert.Equal(4, food.Value));

        Tell(moments, RuleTrigger.Eat, _bob);
        Pass(runner);
        Assert.Equal(25, _rained.Count);
    }

    [Fact]
    public void AStrike_IsMarkedAtTheHead_AndFallsAfterItsWarning_HeadsOnlyWhenAsked()
    {
        var (runner, _, moments) = Runner(Rule("bolt", RuleTrigger.Hit, null,
            new RuleMechanicEffect { Effect = RuleEffectKind.Strike, Target = RuleTarget.Other, Radius = "80", WarningMilliseconds = "1000" }));

        Tell(moments, RuleTrigger.Hit, _ana, _bob);
        Pass(runner);
        var marked = Assert.Single(_state.Strikes.Values);
        Assert.Equal((200.0, 200.0, 80.0), (marked.X, marked.Y, marked.Radius));

        Pass(runner, 0.5);
        _gameStates.DidNotReceiveWithAnyArgs().StrikeArea(default!, default, default, default, default, default);
        Pass(runner, 0.6);
        _gameStates.Received(1).StrikeArea(_state, 200, 200, 80, WorldStrikeKind.Lightning, false);
        Assert.Empty(_state.Strikes);
    }

    [Fact]
    public void AStrike_IsDropped_WhenTheRoomHasItsCapOfMarkedStrikes()
    {
        var (runner, _, moments) = Runner(Rule("bolt", RuleTrigger.Eat, null, new RuleMechanicEffect { Effect = RuleEffectKind.Strike, Radius = "50" }));
        for (var index = 0; index < WorldEventTuningOptions.Defaults.MaxActiveStrikes; index++) _state.Strikes[Guid.NewGuid()] = new WorldStrike(0, 0, 10, _time.Now.AddHours(1));

        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);

        Assert.Equal(WorldEventTuningOptions.Defaults.MaxActiveStrikes, _state.Strikes.Count);
    }

    /// <summary>An expression can pass the sample grid and still give more somewhere between its points: the cap holds at run time anyway.</summary>
    [Fact]
    public void CoinsAndXp_AreHeldToTheirCapAFiring_EvenWhereTheGridDidNotLook()
    {
        const string sly = "if(abs(foodValue - 555) < 0.5, 1000, 1)";
        var (runner, _, moments) = Runner(Rule("pay", RuleTrigger.Eat, null, Coins(sly), new RuleMechanicEffect { Effect = RuleEffectKind.GiveXp, Amount = sly }));

        Tell(moments, RuleTrigger.Eat, _ana, a: 555);
        Pass(runner);

        Assert.Equal((50L, 100L), (_world.Coins, _world.Xp));
    }

    [Fact]
    public void AnEffect_NeverFiresATrigger_SoRulesNeverChain()
    {
        var (runner, _, moments) = Runner(Rule("feed", RuleTrigger.Eat, null, Mass("1")));
        _world.DuringEffect = () => Tell(moments, RuleTrigger.Eat, _ana);

        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        Pass(runner);
        Pass(runner);

        Assert.Equal(1, _world.Mass);
    }

    [Fact]
    public void ARuleThatThrows_IsEndedInTheRoom_AndTheRoomGoesOn()
    {
        _world.Throws = true;
        var (runner, catalog, moments) = Runner(Rule("bad", RuleTrigger.Eat, null, Mass("1")), Rule("good", RuleTrigger.Eat, null, Coins("1")));

        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        _world.Throws = false;
        Tell(moments, RuleTrigger.Eat, _bob);
        Pass(runner);

        var failure = Assert.Single(_failures);
        Assert.Equal(("bad", false), (failure.RuleId, failure.SwitchedOff));
        Assert.IsType<InvalidOperationException>(failure.Exception);
        Assert.Equal((0L, 2L), (_world.Mass, _world.Coins));
        Assert.False(catalog.IsSwitchedOff("bad"));
    }

    [Fact]
    public void ThreeFailuresInARow_AcrossRooms_SwitchTheRuleOffOnTheServer_UntilTheRevisionChanges()
    {
        _world.Throws = true;
        var rule = Rule("bad", RuleTrigger.Eat, null, Mass("1"));
        var (runner, catalog, moments) = Runner(rule);
        var rooms = Enumerable.Range(0, 3).Select(_ =>
        {
            var room = Substitute.For<IRoom>();
            room.Guid.Returns(Guid.NewGuid());
            room.Gameplay = RoomGameplay.Default;
            var state = new GameState(room);
            var player = new Player(Guid.NewGuid(), "p") { CurrentPosition = new PointAxis(), Path = [] };
            state.Players.Add(player.Guid, player);
            return (state, player);
        }).ToArray();

        foreach (var (state, player) in rooms)
        {
            moments.Record(state.Room.Guid, RuleTrigger.Eat, player, null, default);
            runner.Update(state);
        }

        Assert.Equal(new[] { false, false, true }, _failures.Select(failure => failure.SwitchedOff));
        Assert.True(catalog.IsSwitchedOff("bad"));
        Assert.Contains("bad", catalog.SwitchedOff.Keys);

        _world.Throws = false;
        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        Assert.Equal(0, _world.Mass);

        catalog.Reconfigure([rule]);
        Assert.False(catalog.IsSwitchedOff("bad"));
        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        Assert.Equal(1, _world.Mass);
    }

    [Fact]
    public void RulesOverTheirWorkBudget_For30FramesInARow_EndTheBusiestInTheRoom()
    {
        // Conditions that never hold: each moment costs a rule 2 (the firing and its condition). The light rules alone go over the budget; the heavy one,
        // told one moment more, is the busiest.
        const int lights = 8;
        var hurts = RuleMechanicLimits.WorkBudget / (2 * lights) + 1;
        var rules = Enumerable.Range(0, lights).Select(index => Rule($"light-{index}", RuleTrigger.Hurt, "mass < 0", Coins("1")))
            .Prepend(Rule("heavy", RuleTrigger.Eat, "mass < 0", Coins("1"))).ToArray();
        var (runner, _, moments) = Runner(rules);

        void Frame()
        {
            for (var moment = 0; moment < hurts; moment++) Tell(moments, RuleTrigger.Hurt, _bob, _ana);
            for (var moment = 0; moment <= hurts; moment++) Tell(moments, RuleTrigger.Eat, _ana);
            Pass(runner);
        }

        for (var frame = 0; frame < RuleMechanicLimits.SlowTicksToFail - 1; frame++) Frame();
        Assert.Empty(_failures);
        Frame();

        var failure = Assert.Single(_failures);
        Assert.Equal("heavy", failure.RuleId);
        Assert.Contains("work budget", failure.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ASnakeThatCannotBeRead_OutsideAFiring_EndsTheRulesThatNeededIt_AndTheFrameGoesOn()
    {
        var (runner, _, moments) = Runner(
            Rule("eat", RuleTrigger.Eat, null, new RuleMechanicEffect { Effect = RuleEffectKind.TakeMass, Amount = "5" }),
            Rule("tick", RuleTrigger.Tick, null, Coins("1")) with { EverySeconds = 1 },
            Rule("spawn", RuleTrigger.Spawn, null, Coins("1")));
        Pass(runner);
        Tell(moments, RuleTrigger.Eat, _ana);
        moments.RecordLate(_room.Guid, RuleTrigger.Spawn, _bob);
        _world.CannotDescribe = _bob;
        _world.KillsOnTake = true;

        var died = Pass(runner, 1);

        Assert.Equal(new IPlayer[] { _ana }, died);
        Assert.Equal(["spawn", "tick"], _failures.Select(failure => failure.RuleId).Order());
        Assert.All(_failures, failure => Assert.IsType<InvalidOperationException>(failure.Exception));

        // The rules ended stay ended in the room; the one that did not fail goes on.
        var coins = _world.Coins;
        Tell(moments, RuleTrigger.Eat, _ana);
        Assert.Single(Pass(runner, 1));
        Assert.Equal(coins, _world.Coins);
        Assert.Equal(2, _failures.Count);
    }

    [Fact]
    public void AHeadThatCannotBeFound_ForATickRule_EndsIt_AndTheFrameGoesOn()
    {
        var (runner, _, moments) = Runner(
            Rule("tick", RuleTrigger.Tick, null, Coins("1")) with { EverySeconds = 1 },
            Rule("eat", RuleTrigger.Eat, null, Mass("1")));
        Pass(runner);
        _world.CannotFindHead = _ana;

        var frame = Record.Exception(() => Pass(runner, 1));

        Assert.Null(frame);
        Assert.Equal("tick", Assert.Single(_failures).RuleId);
        Tell(moments, RuleTrigger.Eat, _bob);
        Pass(runner);
        Assert.Equal(1, _world.Mass);
    }

    [Fact]
    public void ARoomThatCannotBeRead_EndsEveryRuleInIt_TakesTheirStrikesOff_AndItsFrameGoesOn()
    {
        var room = Substitute.For<IRoom>();
        room.Guid.Returns(Guid.NewGuid());
        var gameplay = RoomGameplay.Default;
        room.Gameplay.Returns(_ => gameplay ?? throw new InvalidOperationException("no gameplay"));
        var state = new GameState(room);
        var player = new Player(Guid.NewGuid(), "p") { CurrentPosition = new PointAxis(), Path = [] };
        state.Players.Add(player.Guid, player);
        var (runner, _, moments) = Runner(
            Rule("bolt", RuleTrigger.Eat, null, new RuleMechanicEffect { Effect = RuleEffectKind.Strike, Radius = "50" }),
            Rule("tick", RuleTrigger.Tick, null, Coins("1")) with { EverySeconds = 1 });
        moments.Record(room.Guid, RuleTrigger.Eat, player, null, default);
        runner.Update(state);
        Assert.Single(state.Strikes);

        gameplay = null;
        var frame = Record.Exception(() => runner.Update(state));

        Assert.Null(frame);
        Assert.Equal(["bolt", "tick"], _failures.Select(failure => failure.RuleId).Order());
        Assert.Empty(state.Strikes);
        moments.Record(room.Guid, RuleTrigger.Eat, player, null, default);
        Assert.Empty(runner.Update(state));
        Assert.Empty(state.Strikes);
        Assert.Equal(2, _failures.Count);
    }

    [Fact]
    public void RulesWithinTheirWorkBudget_AreNeverEnded_HoweverSlowTheServerIs()
    {
        var (runner, _, _) = Runner(Rule("slow", RuleTrigger.Tick, null, Coins("1")) with { EverySeconds = 1 });
        _bob.IsAlive = false;
        Pass(runner);
        // Every read of the stopwatch a second later: a server preempted or paused around every firing.
        _time.Step = 1000;

        for (var frame = 0; frame < RuleMechanicLimits.SlowTicksToFail * 3; frame++) Pass(runner, 1);

        Assert.Empty(_failures);
        Assert.True(_world.Coins >= RuleMechanicLimits.SlowTicksToFail * 3 - 1);
    }

    [Fact]
    public void ARoomWithoutPlayers_ForgetsItsRules_AndTheStrikesTheyMarked()
    {
        var (runner, _, moments) = Runner(Rule("bolt", RuleTrigger.Eat, null, new RuleMechanicEffect { Effect = RuleEffectKind.Strike, Radius = "50" }));
        Tell(moments, RuleTrigger.Eat, _ana);
        Pass(runner);
        Assert.Single(_state.Strikes);

        _state.Players.Clear();
        Pass(runner);

        Assert.Empty(_state.Strikes);
    }

    [Fact]
    public void WithoutRules_AMomentIsNotKept_AndAFrameAllocatesNothing()
    {
        var (runner, _, moments) = Runner();
        Assert.False(moments.Wants(RuleTrigger.Eat));
        var sum = 0;
        for (var frame = 0; frame < 1000; frame++) sum += Pass(runner).Count;

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 10_000; frame++)
        {
            sum += moments.Wants(RuleTrigger.Eat) ? 1 : 0;
            sum += runner.Update(_state).Count;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(0, sum);
    }

    [Fact]
    public void WithRules_AFrameOfMomentsAndTicks_AllocatesNothing()
    {
        var (runner, _, moments) = Runner(
            Rule("eat", RuleTrigger.Eat, "(foodValue > 1) * (mass >= shotCostMass)", Coins("1")) with { CooldownSeconds = 0.5 },
            Rule("tick", RuleTrigger.Tick, "inZone == 1", new RuleMechanicEffect { Effect = RuleEffectKind.GiveXp, Amount = "1" }) with { EverySeconds = 1 },
            Rule("never", RuleTrigger.Hurt, "mass < 0", Mass("1")));
        var self = Self(_ana);
        Run(2_000);

        // The fewest bytes of three stretches: a one-off allocation of the runtime (tiered JIT recompiling a method on a busy CI runner) shows in one
        // stretch only, a per-frame allocation of the runner in all of them.
        var allocated = Enumerable.Range(0, 3).Min(_ => Measured());

        Assert.Equal(0, allocated);
        Assert.True(_world.Coins > 50);
        Assert.True(_world.Xp > 50);

        long Measured()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Run(2_000);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        void Run(int frames)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                moments.Record(_room.Guid, RuleTrigger.Eat, _ana, null, self, 2);
                moments.Record(_room.Guid, RuleTrigger.Hurt, _bob, _ana, self, 0, 3, 0);
                _time.Now = _time.Now.AddSeconds(1 / 60.0);
                runner.Update(_state);
            }
        }
    }

    [Fact]
    public void ARuleRead_FromTheJsonOfTheDesign_RunsAsWritten()
    {
        var rule = JsonSerializer.Deserialize<RuleMechanicDefinition>("""
            { "id": "feast", "status": "Live", "trigger": "Eat", "when": "foodValue >= 3", "chance": 1, "mostPerLife": 1,
              "effects": [{ "effect": "GiveCoins", "amount": 5 }] }
            """, GameplayConfig.Json)!;
        var (runner, _, moments) = Runner(rule);

        Tell(moments, RuleTrigger.Eat, _ana, a: 3);
        Tell(moments, RuleTrigger.Eat, _ana, a: 3);
        Pass(runner);

        Assert.Equal(5, _world.Coins);
    }
}
