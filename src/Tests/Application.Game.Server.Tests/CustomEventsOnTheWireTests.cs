using System.Collections.Concurrent;
using System.Text.Json;
using Application.Game.Server.Services;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Application.Game.Server.Tests;

/// <summary>Custom events on the wire (docs/CUSTOM_EVENTS.md): the <c>ev</c> list, the <c>e</c> of a strike, and the look told once.</summary>
public sealed class CustomEventsOnTheWireTests
{
    private static readonly JsonSerializerOptions Options = GameJsonOptions.Create();
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly IGameState _state = Substitute.For<IGameState>();
    private readonly ConcurrentDictionary<Guid, WorldStrike> _strikes = new();
    private readonly ConcurrentDictionary<int, WorldCustomEvent> _custom = new();
    private readonly IRoom _room = Substitute.For<IRoom>();

    public CustomEventsOnTheWireTests()
    {
        _room.Guid.Returns(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        _room.Width.Returns(1920);
        _room.Height.Returns(1080);
        _state.Room.Returns(_room);
        _state.Players.Returns(new Dictionary<Guid, IPlayer>());
        _state.Foods.Returns(new Dictionary<Guid, IFood>());
        _state.Obstacles.Returns(new Dictionary<Guid, IObstacle>());
        _state.Strikes.Returns(_strikes);
        _state.CustomEvents.Returns(_custom);
    }

    private static readonly CustomEventLook Look = new("Gold rush", "Corrida do ouro", "{n}: gold falls, {s}s", null, "game-icons:two-coins", "#ffd23f", "shower", null, null, true);

    private string Serialized() => JsonSerializer.Serialize(SnapshotBuilder.Build(_state, Now), Options);

    [Fact]
    public void ASnapshotWithoutCustomEvents_IsByteForByteWhatItWas()
    {
        _strikes[Guid.NewGuid()] = new WorldStrike(100.4, 200.6, 90, Now.AddMilliseconds(1500), WorldStrikeKind.Meteor);

        Assert.Equal(
            """{"room":{"guid":"11111111-1111-1111-1111-111111111111","width":1920,"height":1080},"snakes":[],"foods":[],"shots":[],"strikes":[{"x":100,"y":201,"r":90,"t":1500,"k":1}]}""",
            Serialized());
    }

    [Fact]
    public void ASnapshotWithACustomEvent_HasItsPhaseTimeAndCircle_AndItsStrikesSayWhichEvent()
    {
        _custom[7] = new WorldCustomEvent(7, Look, Now.AddSeconds(5), Now.AddSeconds(45), 960.4, 540, 400);
        _custom[8] = new WorldCustomEvent(8, Look, Now.AddSeconds(-1), Now.AddSeconds(30), 0, 0, 0);
        _strikes[Guid.NewGuid()] = new WorldStrike(100, 200, 90, Now.AddMilliseconds(1500), WorldStrikeKind.Lightning, Event: 7);

        var text = Serialized();

        Assert.EndsWith(""","ev":[{"i":7,"p":0,"t":5000,"a":{"x":960,"y":540,"r":400}},{"i":8,"p":1,"t":30000}]}""", text);
        Assert.Contains("""{"x":100,"y":200,"r":90,"t":1500,"k":0,"e":7}""", text);
        Assert.DoesNotContain("Gold", text);
    }

    [Fact]
    public void TheLook_IsToldOnceToEachConnection_AndTheEndOnceItIsOver()
    {
        var told = new CustomEventsTold();
        Assert.Equal((0, 0), Counts(told.NewsOf("ana", _state)));

        _custom[7] = new WorldCustomEvent(7, Look, Now, Now.AddSeconds(40), 960, 540, 400);
        var (begun, _) = told.NewsOf("ana", _state);
        var begin = Assert.Single(begun);
        Assert.Equal((7, "Gold rush", "Corrida do ouro", "#ffd23f", true), (begin.I, begin.N.En, begin.N.Pt, begin.Col, begin.Cmp));
        Assert.Equal((0, 0), Counts(told.NewsOf("ana", _state)));

        // Somebody who comes in while it runs is told too.
        Assert.Single(told.NewsOf("bo", _state).Begun);

        _custom.Clear();
        var (_, ended) = told.NewsOf("ana", _state);
        Assert.Equal(7, Assert.Single(ended).I);
        Assert.Equal((0, 0), Counts(told.NewsOf("ana", _state)));
    }

    private static (int, int) Counts((IReadOnlyList<Library.Commons.Game.Server.Entities.Hub.Events.EventBeginEvent> Begun, IReadOnlyList<Library.Commons.Game.Server.Entities.Hub.Events.EventEndEvent> Ended) news)
        => (news.Begun.Count, news.Ended.Count);

    [Fact]
    public void TheLookMessage_LeavesOutWhatIsNotSet_AndCarriesTheTextsAsTyped()
    {
        var plain = new CustomEventLook("<Gold & co>", null, null, null, "mdi-star", "#000000", "rush", "#000000", 0.4, true);
        var json = JsonSerializer.Serialize(CustomEventsTold.BeginOf(new WorldCustomEvent(3, plain, Now, Now, 0, 0, 0)), Options);

        Assert.Equal("""{"i":3,"n":{"en":"<Gold & co>"},"ic":"mdi-star","col":"#000000","snd":"rush","tint":{"c":"#000000","a":0.4},"cmp":false}""", json);
    }

    // Start now through the triggers of a room

    private static EventTriggers Triggers(CustomEventRunner custom)
    {
        var gameStates = Substitute.For<IGameStateService>();
        var rules = new WorldEventRules(new WorldEventOptions());
        var schedule = new EventSchedule();
        return new EventTriggers(
            new WorldEventRunner(rules, gameStates, TimeProvider.System), new TurretRunner(rules, gameStates, TimeProvider.System), new ZoneRunner(rules, gameStates, TimeProvider.System),
            new FruitShowerRunner(rules, schedule, gameStates, TimeProvider.System), new BountyRunner(rules, schedule, TimeProvider.System),
            new MineFieldRunner(rules, schedule, gameStates, TimeProvider.System), new SugarRushRunner(rules, schedule, TimeProvider.System),
            new MazeRunner(rules, schedule, Microsoft.Extensions.Options.Options.Create(new Library.Commons.Game.Domain.Entities.Configurations.SnakeConfiguration { HeadSize = 15 }), TimeProvider.System),
            new VaultRunner(rules, TimeProvider.System), custom);
    }

    [Fact]
    public void StartNow_ACustomEventByItsKind_StartsIt_OrSaysWhyNot()
    {
        var recipe = new CustomEventDefinition
        {
            Id = "gold-rush", Status = CustomEventStatus.Live, NameEn = "Gold rush", Radius = 300,
            Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 5 }],
        };
        var runner = new CustomEventRunner(new WorldEventRules(new WorldEventOptions()), new CustomEventCatalog([recipe]), Substitute.For<IGameStateService>(), TimeProvider.System);
        var triggers = Triggers(runner);
        _room.Gameplay = RoomGameplay.Default;
        _state.Players.Returns(new Dictionary<Guid, IPlayer> { [Guid.NewGuid()] = Substitute.For<IPlayer>() });

        Assert.Equal(TriggerResult.Started, triggers.Trigger(_state, "custom:gold-rush"));
        Assert.Equal(TriggerResult.UnknownEvent, triggers.Trigger(_state, "custom:nope"));
        _room.Gameplay = RoomGameplay.Default.WithToggle("event", "gold-rush", false);
        Assert.Equal(TriggerResult.NotNow, triggers.Trigger(_state, "custom:gold-rush"));
    }

    [Fact]
    public void RoomGameplayService_PassesACustomKindOnToTheTriggers()
    {
        var rooms = Substitute.For<IRoomsService>();
        rooms.TryGetRoom(_room.Guid).Returns(_room);
        var gameStates = Substitute.For<IGameStateService>();
        gameStates.GetGameState(Arg.Any<ITrackableId>()).Returns(_state);
        var triggers = Substitute.For<IEventTriggers>();
        triggers.Trigger(_state, "custom:gold-rush").Returns(TriggerResult.Started);
        var service = new RoomGameplayService(rooms, gameStates, Substitute.For<ITrackableIdGeneratorService>(), triggers);

        Assert.Equal(TriggerResult.Started, service.Trigger(_room.Guid, "custom:gold-rush"));
        Assert.Equal(TriggerResult.UnknownEvent, service.Trigger(_room.Guid, "earthquake"));
    }

    [Fact]
    public void GameplayApplier_PutsTheRecipesOfANewRevisionOnTheCatalog()
    {
        var catalog = new CustomEventCatalog();
        var applier = new GameplayApplier(new PerkRules(new PerkOptions()), new PrizeRules(new PrizeOptions()), new RoomLifetimeSettings(),
            new WorldEventRules(new WorldEventOptions()), customEvents: catalog);
        var recipe = new CustomEventDefinition { Id = "gold-rush", NameEn = "Gold rush", Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain }] };

        Assert.True(applier.Apply(JsonSerializer.Serialize(new GameplayDocument("r1", new GameplayConfig { CustomEvents = [recipe] }), GameplayConfig.Json)));
        Assert.Equal("gold-rush", Assert.Single(catalog.Events).Id);

        var broken = recipe with { DurationSeconds = 1 };
        Assert.False(applier.Apply(JsonSerializer.Serialize(new GameplayDocument("r2", new GameplayConfig { CustomEvents = [broken] }), GameplayConfig.Json)));
        Assert.Equal(40, Assert.Single(catalog.Events).DurationSeconds);
    }
}
