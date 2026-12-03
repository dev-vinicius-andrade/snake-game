using Domain.Game.Entities;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Domain.Game.Tests;

public sealed class CustomEventRunnerTests
{
    /// <summary>A clock whose stopwatch moves <see cref="Step"/> milliseconds every time it is read, so a tick can be made slow.</summary>
    private sealed class FakeTime(DateTimeOffset now) : TimeProvider
    {
        private long _stamp;
        public DateTimeOffset Now { get; set; } = now;
        public long Step { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _stamp += Step;
    }

    private readonly FakeTime _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly IGameStateService _gameStates = Substitute.For<IGameStateService>();
    private readonly IRoom _room = Substitute.For<IRoom>();
    private readonly GameState _state;
    private readonly List<(double X, double Y, long Value)> _rained = [];
    private readonly List<CustomEventFailure> _failures = [];
    private bool _roomFull;

    public CustomEventRunnerTests()
    {
        _room.Guid.Returns(Guid.NewGuid());
        _room.Width = 2000;
        _room.Height = 1000;
        _room.Gameplay = RoomGameplay.Default;
        _state = new GameState(_room);
        AddPlayer("ana", 1000, 500);
        _gameStates.RainFood(default!, default, default, default, default).ReturnsForAnyArgs(call =>
        {
            if (_roomFull) return null;
            _rained.Add((call.ArgAt<double>(1), call.ArgAt<double>(2), call.ArgAt<long>(3)));
            return Substitute.For<IFood>();
        });
        _gameStates.StrikeArea(default!, default, default, default, default, default).ReturnsForAnyArgs([]);
    }

    private Player AddPlayer(string name, double x, double y)
    {
        var player = new Player(Guid.NewGuid(), name) { Id = "conn-" + name, CurrentPosition = new PointAxis { X = x, Y = y } };
        _state.Players.Add(player.Guid, player);
        return player;
    }

    private static WorldEventRules Rules(bool worldEvents = true) => new(new WorldEventOptions { Enabled = worldEvents }, () => 0.5);

    private (CustomEventRunner Runner, CustomEventCatalog Catalog) Runner(params CustomEventDefinition[] events) => Runner(Rules(), events);

    private (CustomEventRunner Runner, CustomEventCatalog Catalog) Runner(WorldEventRules rules, params CustomEventDefinition[] events)
    {
        var catalog = new CustomEventCatalog(events);
        return (new CustomEventRunner(rules, catalog, _gameStates, _time, () => 0.5, _failures.Add), catalog);
    }

    private static CustomEventDefinition Rush(Func<CustomEventDefinition, CustomEventDefinition>? change = null) => CustomEventRulesTests.GoldRush(change);

    private static CustomEventDefinition Quick(string id, Func<CustomEventDefinition, CustomEventDefinition>? change = null)
        => Rush(rush => (change ?? (same => same))(rush with { Id = id, MinIntervalSeconds = 60, MaxIntervalSeconds = 60, WarningSeconds = 0, DurationSeconds = 10 }));

    private IReadOnlyList<IPlayer> Pass(CustomEventRunner runner, double seconds)
    {
        _time.Now = _time.Now.AddSeconds(seconds);
        return runner.Update(_state);
    }

    private void PassInSteps(CustomEventRunner runner, double seconds, double step = 0.1)
    {
        for (var passed = 0.0; passed < seconds - 1e-9; passed += step) Pass(runner, step);
    }

    /// <summary>The gold rush begins 450 s after the room is first seen (300 + 0.5 x 300).</summary>
    private CustomEventRunner Begun(params CustomEventDefinition[] events)
    {
        var (runner, _) = Runner(events.Length == 0 ? [Rush()] : events);
        runner.Update(_state);
        Pass(runner, 450);
        return runner;
    }

    [Fact]
    public void Update_BeforeItsTime_NothingHappens()
    {
        var (runner, _) = Runner(Rush());
        runner.Update(_state);
        Pass(runner, 449);

        Assert.Empty(_state.CustomEvents);
    }

    [Fact]
    public void Update_AtItsTime_ItBeginsWithItsLookAndCircle_WarningFirst()
    {
        var runner = Begun();

        var shown = Assert.Single(_state.CustomEvents.Values);
        Assert.Equal("Gold rush", shown.Look.NameEn);
        Assert.Equal("#ffd23f", shown.Look.Colour);
        Assert.Equal((1000.0, 500.0, 400.0), (shown.X, shown.Y, shown.Radius));
        Assert.Equal(_time.Now.AddSeconds(5), shown.OnAt);
        Assert.Equal(_time.Now.AddSeconds(45), shown.EndsAt);

        PassInSteps(runner, 4.9);
        Assert.Empty(_rained);
        Assert.Empty(_state.Strikes);
    }

    [Fact]
    public void Update_WhileOn_RichFoodFallsInsideTheCircle_TwelveASecond()
    {
        var runner = Begun();
        Pass(runner, 5);
        PassInSteps(runner, 1);

        Assert.InRange(_rained.Count, 11, 13);
        Assert.All(_rained, food =>
        {
            Assert.Equal(4, food.Value);
            Assert.True(CustomEventRules.Contains(new CustomEventArea(1000, 500, 400), new Point(food.X, food.Y), 2000, 1000));
        });
    }

    [Fact]
    public void Update_WhileOn_StrikesAreMarkedWithTheEvent_AndFallOnTheBodyOnly()
    {
        var runner = Begun();
        var instance = Assert.Single(_state.CustomEvents.Keys);
        var marked = new List<WorldStrike>();
        for (var step = 0; step < 450; step++)
        {
            Pass(runner, 0.1);
            marked.AddRange(_state.Strikes.Values);
        }

        Assert.NotEmpty(marked);
        Assert.All(marked, strike => Assert.Equal(instance, strike.Event));
        Assert.All(marked, strike => Assert.Equal(90, strike.Radius));
        _gameStates.Received(8).StrikeArea(_state, Arg.Any<double>(), Arg.Any<double>(), 90, WorldStrikeKind.Lightning, false);
    }

    [Fact]
    public void Update_WhenItsTimeIsUp_ItEnds_AndWhatItMarkedGoes_TheNextIsScheduled()
    {
        var runner = Begun();
        PassInSteps(runner, 45, 0.5);
        Pass(runner, 0.5);

        Assert.Empty(_state.CustomEvents);
        Assert.Empty(_state.Strikes);
        PassInSteps(runner, 449, 1);
        Assert.Empty(_state.CustomEvents);
        Pass(runner, 1);
        Assert.Single(_state.CustomEvents);
    }

    [Fact]
    public void Update_AnAreaEffect_IsGivenOnlyToSnakesInside()
    {
        var outside = AddPlayer("bo", 100, 100);
        var runner = Begun(Rush(rush => rush with { Effects = [new CustomEventEffect { Block = CustomEventBlock.AreaEffect, Effect = "Regeneration", Amount = 20 }] }));
        Pass(runner, 5);
        Pass(runner, 0.1);

        var inside = _state.Players.Values.Single(player => player.Name == "ana");
        _gameStates.Received().RefreshPowerUp(_state, inside, "Regeneration", 20, Arg.Any<DateTimeOffset>());
        _gameStates.DidNotReceive().RefreshPowerUp(_state, outside, Arg.Any<string>(), Arg.Any<double>(), Arg.Any<DateTimeOffset>());
    }

    [Fact]
    public void Update_AnOffRecipe_NeverRuns()
    {
        _room.Gameplay = RoomGameplay.Default.WithToggle("event", "gold-rush", true);
        Begun(Rush(rush => rush with { Status = CustomEventStatus.Off }));
        Assert.Empty(_state.CustomEvents);
    }

    [Fact]
    public void Update_ATrialRecipe_RunsOnlyWhereItWasSwitchedOn()
    {
        var trial = Rush(rush => rush with { Status = CustomEventStatus.Trial });
        Begun(trial);
        Assert.Empty(_state.CustomEvents);

        _room.Gameplay = RoomGameplay.Default.WithToggle("event", "gold-rush", true);
        Begun(trial);
        Assert.Single(_state.CustomEvents);
    }

    [Fact]
    public void Update_ALiveRecipe_SwitchedOffByTheRoomOrWithWorldEventsOff_DoesNotRun()
    {
        _room.Gameplay = RoomGameplay.Default.WithToggle("event", "gold-rush", false);
        Begun();
        Assert.Empty(_state.CustomEvents);

        _room.Gameplay = RoomGameplay.Default;
        var (runner, _) = Runner(Rules(worldEvents: false), Rush());
        runner.Update(_state);
        Pass(runner, 450);
        Assert.Empty(_state.CustomEvents);
    }

    [Fact]
    public void Update_SwitchedOffInTheRoomWhileItRuns_ItEndsAtOnce()
    {
        var runner = Begun();
        Pass(runner, 6);
        _room.Gameplay = RoomGameplay.Default.WithToggle("event", "gold-rush", false);
        Pass(runner, 0.1);

        Assert.Empty(_state.CustomEvents);
    }

    [Fact]
    public void Update_ARoomTooSmallForTheCircle_NeverGetsIt()
    {
        (_room.Width, _room.Height) = (1000, 700);
        Begun();
        Assert.Empty(_state.CustomEvents);
    }

    [Fact]
    public void Update_AtMostTwoAtOnce_AndAQuietGapAfterOneEnds()
    {
        var (runner, _) = Runner(Quick("one"), Quick("two"), Quick("three"));
        runner.Update(_state);
        Pass(runner, 60);
        Assert.Equal(2, _state.CustomEvents.Count);

        Pass(runner, 10);
        Assert.Empty(_state.CustomEvents);
        PassInSteps(runner, 29, 1);
        Assert.Empty(_state.CustomEvents);
        Pass(runner, 1);
        Assert.Single(_state.CustomEvents);
    }

    [Fact]
    public void Update_FoodStopsAt300AnEvent()
    {
        var rain = new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 15 };
        var runner = Begun(Rush(rush => rush with { DurationSeconds = 60, Effects = [rain] }));
        PassInSteps(runner, 65, 0.5);

        Assert.Equal(300, _rained.Count);
    }

    [Fact]
    public void Update_FoodStopsWhileTheRoomIsFull()
    {
        _roomFull = true;
        var runner = Begun();
        PassInSteps(runner, 10, 0.5);

        Assert.Empty(_rained);
        _gameStates.ReceivedWithAnyArgs().RainFood(default!, default, default, default, CustomEventLimits.MaxRoomFoodShare);
    }

    [Fact]
    public void Update_StrikesPastTheCapOfTheRoom_AreDropped()
    {
        for (var index = 0; index < WorldEventTuningOptions.Defaults.MaxActiveStrikes; index++)
            _state.Strikes[Guid.NewGuid()] = new WorldStrike(0, 0, 10, _time.Now.AddHours(1));
        var runner = Begun();
        PassInSteps(runner, 45, 0.5);

        Assert.Equal(WorldEventTuningOptions.Defaults.MaxActiveStrikes, _state.Strikes.Count);
        _gameStates.DidNotReceiveWithAnyArgs().StrikeArea(default!, default, default, default, default, default);
    }

    [Fact]
    public void Update_AnEventThatThrows_IsEndedAndCleared_TheRoomGoesOn()
    {
        _gameStates.StrikeArea(default!, default, default, default, default, default).ThrowsForAnyArgs(new InvalidOperationException("boom"));
        var runner = Begun();
        PassInSteps(runner, 45, 0.5);

        Assert.Empty(_state.CustomEvents);
        Assert.Empty(_state.Strikes);
        var failure = Assert.Single(_failures);
        Assert.Equal("gold-rush", failure.EventId);
        Assert.Equal("boom", failure.Reason);
        Assert.False(failure.SwitchedOff);
    }

    [Fact]
    public void Update_ThreeFailuresInARow_SwitchTheRecipeOffUntilTheConfigChanges()
    {
        _gameStates.StrikeArea(default!, default, default, default, default, default).ThrowsForAnyArgs(new InvalidOperationException("boom"));
        var (runner, catalog) = Runner(Quick("rush", quick => quick with { Effects = [new CustomEventEffect { Block = CustomEventBlock.Strikes, Count = 1, WarningMilliseconds = 500 }] }));
        runner.Update(_state);
        PassInSteps(runner, 400, 1);

        Assert.Equal(3, _failures.Count);
        Assert.True(_failures[^1].SwitchedOff);
        Assert.True(catalog.IsSwitchedOff("rush"));

        catalog.Reconfigure(catalog.Events);
        Assert.False(catalog.IsSwitchedOff("rush"));
    }

    [Fact]
    public void Update_AnEventOverItsTimeBudget30TicksInARow_IsEnded()
    {
        var runner = Begun();
        Pass(runner, 5);
        _time.Step = 2;
        for (var tick = 0; tick < 29; tick++) Pass(runner, 0.01);
        Assert.Single(_state.CustomEvents);

        Pass(runner, 0.01);
        Assert.Empty(_state.CustomEvents);
        Assert.Contains("time budget", Assert.Single(_failures).Reason);
    }

    [Fact]
    public void Update_ARoomThatEmpties_LosesItsEvent()
    {
        var runner = Begun();
        _state.Players.Clear();
        runner.Update(_state);

        Assert.Empty(_state.CustomEvents);
    }

    [Fact]
    public void Update_ARecipeRemovedFromTheConfig_EndsAtOnce()
    {
        var (runner, catalog) = Runner(Rush());
        runner.Update(_state);
        Pass(runner, 450);
        catalog.Reconfigure([]);
        Pass(runner, 0.1);

        Assert.Empty(_state.CustomEvents);
    }

    [Fact]
    public void Update_StrikesThatKill_AreReturnedToTheLoop()
    {
        var victim = _state.Players.Values.Single();
        _gameStates.StrikeArea(default!, default, default, default, default, default).ReturnsForAnyArgs([victim]);
        var runner = Begun(Rush(rush => rush with { Effects = [new CustomEventEffect { Block = CustomEventBlock.Strikes, Count = 1, HeadsToo = true }] }));
        var died = new List<IPlayer>();
        for (var step = 0; step < 100; step++) died.AddRange(Pass(runner, 0.5));

        Assert.Equal([victim], died);
        _gameStates.Received(1).StrikeArea(_state, Arg.Any<double>(), Arg.Any<double>(), Arg.Any<double>(), WorldStrikeKind.Lightning, true);
    }

    // Start now

    [Fact]
    public void Trigger_StartsItAtTheNextFrame_WhateverThePlayersItAsksFor()
    {
        var (runner, _) = Runner(Rush(rush => rush with { MinPlayers = 5 }));
        runner.Update(_state);

        Assert.Equal(CustomEventStart.Started, runner.Trigger(_state, "gold-rush"));
        Pass(runner, 0.01);
        Assert.Single(_state.CustomEvents);
        Assert.Equal(CustomEventStart.NotNow, runner.Trigger(_state, "gold-rush"));
    }

    [Fact]
    public void Trigger_AnUnknownRecipe_OrOneOffInTheRoom_OrAnEmptyRoom_DoesNotStart()
    {
        var (runner, _) = Runner(Rush(rush => rush with { Status = CustomEventStatus.Trial }));
        Assert.Equal(CustomEventStart.Unknown, runner.Trigger(_state, "nope"));
        Assert.Equal(CustomEventStart.NotNow, runner.Trigger(_state, "gold-rush"));

        _room.Gameplay = RoomGameplay.Default.WithToggle("event", "gold-rush", true);
        _state.Players.Clear();
        Assert.Equal(CustomEventStart.NotNow, runner.Trigger(_state, "gold-rush"));
    }

    [Fact]
    public void Trigger_ATrialRecipeSwitchedOnInTheRoom_Starts()
    {
        _room.Gameplay = RoomGameplay.Default.WithToggle("event", "gold-rush", true);
        var (runner, _) = Runner(Rush(rush => rush with { Status = CustomEventStatus.Trial }));

        Assert.Equal(CustomEventStart.Started, runner.Trigger(_state, "gold-rush"));
        runner.Update(_state);
        Assert.Single(_state.CustomEvents);
    }
}
