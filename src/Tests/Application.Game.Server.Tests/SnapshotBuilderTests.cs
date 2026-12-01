using System.Text.Json;
using Application.Game.Server.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Application.Game.Server.Tests;

public sealed class SnapshotBuilderTests
{
    private static readonly JsonSerializerOptions Options = GameJsonOptions.Create();
    private readonly IGameState _state = Substitute.For<IGameState>();
    private readonly Dictionary<Guid, IPlayer> _players = new();
    private readonly Dictionary<Guid, IFood> _foods = new();
    private readonly Dictionary<Guid, IObstacle> _obstacles = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, WorldStrike> _strikes = new();

    public SnapshotBuilderTests()
    {
        var room = Substitute.For<IRoom>();
        room.Guid.Returns(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        room.Width.Returns(1920);
        room.Height.Returns(1080);
        _state.Room.Returns(room);
        _state.Players.Returns(_players);
        _state.Foods.Returns(_foods);
        _state.Obstacles.Returns(_obstacles);
        _state.Strikes.Returns(_strikes);
    }

    private static IPointAxis Point(double x, double y)
    {
        var point = Substitute.For<IPointAxis>();
        point.X.Returns(x);
        point.Y.Returns(y);
        return point;
    }

    private static IColor Colour(string fill)
    {
        var color = Substitute.For<IColor>();
        color.FillColor.Returns(fill);
        return color;
    }

    private IPlayer AddPlayer(string name, params (double X, double Y)[] path)
    {
        var player = Substitute.For<IPlayer>();
        player.Guid.Returns(Guid.NewGuid());
        player.Id.Returns("conn-" + name);
        player.Name.Returns(name);
        player.IsAlive.Returns(true);
        var colour = Colour("#aa5500");
        player.BackgroundColor.Returns(colour);
        player.CurrentDirection.Returns(Direction.Right);
        player.Perks.Returns(new List<string>());
        var points = path.Select(p => Point(p.X, p.Y)).ToList();
        var health = path.Select(_ => 1.0).ToList();
        player.Path.Returns(points);
        player.SegmentHealth.Returns(health);
        _players[player.Guid] = player;
        return player;
    }

    private IFood AddFood(double x, double y, long value = 1, FoodKind kind = FoodKind.Normal, string color = "#12ab34")
    {
        var food = Substitute.For<IFood>();
        food.Guid.Returns(Guid.NewGuid());
        var position = Point(x, y);
        var fill = Colour(color);
        food.Position.Returns(position);
        food.Color.Returns(fill);
        food.Value.Returns(value);
        food.Kind.Returns(kind);
        _foods[food.Guid] = food;
        return food;
    }

    private JsonElement Json() => JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state), Options)).RootElement;

    [Fact]
    public void Build_SaysTheGameTimeItIsGiven()
    {
        var json = JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state, gameMs: 2017), Options)).RootElement;

        Assert.Equal(2017, json.GetProperty("t").GetInt64());
    }

    [Fact]
    public void Build_WithoutAGameTime_LeavesItOut()
        => Assert.False(Json().TryGetProperty("t", out _));

    [Fact]
    public void ForViewer_KeepsTheGameTime()
    {
        var viewer = AddPlayer("me", (500, 500));
        var whole = SnapshotBuilder.Build(_state, gameMs: 2017);

        var mine = SnapshotBuilder.ForViewer(whole, _state, viewer, ViewOf(viewer));

        Assert.Equal(2017, mine.T);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 17)]
    [InlineData(2, 33)]
    [InlineData(121, 2017)]
    public void GameMs_IsTheTicksTimesTheLengthOfOne_InWholeMilliseconds(long tick, long expected)
        => Assert.Equal(expected, SnapshotBuilder.GameMs(tick, TimeSpan.FromSeconds(1) / 60));

    [Fact]
    public void Build_ABotSnake_IsNotToldByTheIdItIsSentWith()
    {
        var bot = AddPlayer("luca_07", (10, 10));
        bot.Id.Returns(Domain.Game.Rules.BotIdentity.NewId());
        AddPlayer("ana", (50, 50));

        var text = JsonSerializer.Serialize(SnapshotBuilder.Build(_state), Options);

        Assert.DoesNotContain("bot:", text);
        var ids = JsonDocument.Parse(text).RootElement.GetProperty("snakes").EnumerateArray().Select(snake => snake.GetProperty("id").GetString()).ToList();
        Assert.Contains("conn-ana", ids);
        Assert.All(ids, id => Assert.False(string.IsNullOrEmpty(id)));
    }

    [Fact]
    public void Build_HasTheRoom()
    {
        var room = Json().GetProperty("room");

        Assert.Equal("11111111-1111-1111-1111-111111111111", room.GetProperty("guid").GetString());
        Assert.Equal(1920, room.GetProperty("width").GetInt32());
        Assert.Equal(1080, room.GetProperty("height").GetInt32());
    }

    [Fact]
    public void Build_SnakePathIsTheTailInTenthsThenOneStepFromEachSegmentToTheNext()
    {
        AddPlayer("ana", (100.04, 200.06), (115.449, 200.0), (130.5, 200.0));

        var snake = Json().GetProperty("snakes")[0];

        Assert.Equal(new[] { 1000, 2001, 154, -1, 151, 0 }, snake.GetProperty("pd").EnumerateArray().Select(n => n.GetInt32()));
        Assert.False(snake.TryGetProperty("path", out _));
    }

    [Fact]
    public void Build_SnakePathInSteps_IsMuchSmallerThanTheCoordinatesThemselves()
    {
        var path = Enumerable.Range(0, 100).Select(i => (X: 300 + i * 15.37, Y: 400 + Math.Sin(i / 7.0) * 60)).ToArray();
        AddPlayer("ana", path);

        var bytes = JsonSerializer.Serialize(SnapshotBuilder.Build(_state), Options).Length;

        Assert.True(bytes < 1000, $"a 100 segment snake took {bytes} bytes");
    }

    [Fact]
    public void Build_SnakeHasWhatTheClientDraws()
    {
        var player = AddPlayer("ana", (1, 2), (3, 4));
        player.Score.Returns(7);
        player.FoodsEaten.Returns(9);
        player.IsBoosting.Returns(true);
        player.AutoFire.Returns(true);
        player.Perks.Returns(new List<string> { "swift" });

        var snake = Json().GetProperty("snakes")[0];

        Assert.Equal(player.Guid.ToString(), snake.GetProperty("guid").GetString());
        Assert.Equal("conn-ana", snake.GetProperty("id").GetString());
        Assert.Equal("ana", snake.GetProperty("name").GetString());
        Assert.Equal(7, snake.GetProperty("score").GetInt64());
        Assert.Equal(9, snake.GetProperty("foodsEaten").GetInt32());
        Assert.True(snake.GetProperty("boost").GetBoolean());
        Assert.True(snake.GetProperty("autoFire").GetBoolean());
        Assert.Equal("#aa5500", snake.GetProperty("color").GetString());
        Assert.Equal("right", snake.GetProperty("direction").GetString());
        Assert.Equal("swift", snake.GetProperty("perks")[0].GetString());
    }

    [Fact]
    public void Build_PerkTiersComeAlongsideThePerks_WhenAnyIsAboveTheFirst()
    {
        var player = AddPlayer("ana", (1, 2), (3, 4));
        player.Perks.Returns(new List<string> { "magnet", "swift" });
        player.PerkTiers.Returns(new List<int> { 2, 1 });

        var snake = Json().GetProperty("snakes")[0];

        Assert.Equal(new[] { 2, 1 }, snake.GetProperty("pt").EnumerateArray().Select(n => n.GetInt32()));
    }

    [Fact]
    public void Build_PerkTiersAreLeftOutWhileEveryPerkIsAtTheFirst()
    {
        var player = AddPlayer("ana", (1, 2), (3, 4));
        player.Perks.Returns(new List<string> { "magnet" });
        player.PerkTiers.Returns(new List<int> { 1 });

        Assert.False(Json().GetProperty("snakes")[0].TryGetProperty("pt", out _));
    }

    [Fact]
    public void Build_LeavesOutWhatIsPlainSoItCostsNothing()
    {
        AddPlayer("ana", (1, 2), (3, 4));

        var snake = Json().GetProperty("snakes")[0];

        foreach (var name in new[] { "dead", "boost", "autoFire", "perks", "health", "foodsEaten" })
            Assert.False(snake.TryGetProperty(name, out _), name);
    }

    [Fact]
    public void Build_LivesLeftAndProtectionAreSent_WhenTheSnakeHasThem()
    {
        var player = AddPlayer("ana", (1, 2), (3, 4));
        player.LivesLeft.Returns(2);
        player.ProtectedUntil.Returns(DateTimeOffset.UtcNow.AddSeconds(3));

        var snake = Json().GetProperty("snakes")[0];

        Assert.Equal(2, snake.GetProperty("lives").GetInt32());
        Assert.InRange(snake.GetProperty("prot").GetInt32(), 1, 3000);
    }

    [Fact]
    public void Build_LivesProtectionAndAbilitiesAreLeftOutWhileThereAreNone()
    {
        AddPlayer("ana", (1, 2), (3, 4));

        var snake = Json().GetProperty("snakes")[0];

        foreach (var name in new[] { "lives", "prot", "ab" }) Assert.False(snake.TryGetProperty(name, out _), name);
    }

    [Fact]
    public void Build_CooldownPerksComeWithTheMillisecondsToReadyAndToTheEnd()
    {
        var player = AddPlayer("ana", (1, 2), (3, 4));
        var now = DateTimeOffset.UtcNow;
        player.Abilities.Returns(new Dictionary<string, AbilityTimer>
        {
            ["shield"] = new(now.AddSeconds(30), now.AddSeconds(3)),
            ["dash"] = new(now.AddSeconds(-1), default),
        });

        var abilities = Json().GetProperty("snakes")[0].GetProperty("ab").EnumerateArray().ToList();

        var shield = abilities.Single(item => item.GetProperty("id").GetString() == "shield");
        Assert.InRange(shield.GetProperty("r").GetInt32(), 29000, 30000);
        Assert.InRange(shield.GetProperty("a").GetInt32(), 2000, 3000);
        var dash = abilities.Single(item => item.GetProperty("id").GetString() == "dash");
        Assert.False(dash.TryGetProperty("r", out _));
        Assert.False(dash.TryGetProperty("a", out _));
    }

    [Fact]
    public void Build_PowerUpsComeWithTheirEffectAndTheMillisecondsLeft()
    {
        var player = AddPlayer("ana", (1, 2), (3, 4));
        var now = DateTimeOffset.UtcNow;
        player.PowerUps.Returns(new List<ActivePowerUp> { new("Magnet", 200, now.AddSeconds(12)), new("Invulnerable", 0, now.AddSeconds(3)) });

        var powerUps = JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state, now), Options)).RootElement
            .GetProperty("snakes")[0].GetProperty("pu").EnumerateArray().ToList();

        Assert.Equal([("Magnet", 12000), ("Invulnerable", 3000)], powerUps.Select(item => (item.GetProperty("e").GetString(), item.GetProperty("t").GetInt32())));
    }

    [Fact]
    public void Build_PowerUpsAreLeftOutWhileThereAreNone_OrAllAreOver()
    {
        AddPlayer("ana", (1, 2), (3, 4));
        var over = AddPlayer("bia", (5, 6), (7, 8));
        var now = DateTimeOffset.UtcNow;
        over.PowerUps.Returns(new List<ActivePowerUp> { new("Magnet", 200, now.AddSeconds(-1)) });

        var snakes = JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state, now), Options)).RootElement.GetProperty("snakes");

        Assert.Equal(2, snakes.GetArrayLength());
        Assert.All(snakes.EnumerateArray(), snake => Assert.False(snake.TryGetProperty("pu", out _)));
    }

    [Fact]
    public void Build_HealthIsWholePercentsAndOnlySentWhenSomethingIsHurt()
    {
        var player = AddPlayer("ana", (1, 2), (3, 4), (5, 6));
        player.SegmentHealth.Returns(new List<double> { 0.504, 1.0, 0.0 });

        var snake = Json().GetProperty("snakes")[0];

        Assert.Equal(new[] { 50, 100, 0 }, snake.GetProperty("health").EnumerateArray().Select(n => n.GetInt32()));
    }

    [Fact]
    public void Build_ASnakeThatDiedSaysSo()
    {
        AddPlayer("ana", (1, 2)).IsAlive.Returns(false);

        Assert.True(Json().GetProperty("snakes")[0].GetProperty("dead").GetBoolean());
    }

    [Fact]
    public void Build_SnakeWithoutAPathIsLeftOut()
    {
        AddPlayer("ana");

        Assert.Equal(0, Json().GetProperty("snakes").GetArrayLength());
    }

    [Fact]
    public void Build_FoodIsPositionColourAndOnlyWhatIsUnusual()
    {
        AddFood(10, 20);
        AddFood(30, 40, value: 20, kind: FoodKind.Prize, color: "#ffd23f");

        var foods = Json().GetProperty("foods").EnumerateArray().ToArray();

        var plain = foods.Single(food => food.GetProperty("x").GetInt32() == 10);
        Assert.Equal(20, plain.GetProperty("y").GetInt32());
        Assert.Equal("#12ab34", plain.GetProperty("c").GetString());
        Assert.False(plain.TryGetProperty("v", out _));
        Assert.False(plain.TryGetProperty("k", out _));
        var prize = foods.Single(food => food.GetProperty("x").GetInt32() == 30);
        Assert.Equal(20, prize.GetProperty("v").GetInt64());
        Assert.Equal(1, prize.GetProperty("k").GetInt32());
    }

    [Fact]
    public void Build_NoZone_LeavesItOut()
    {
        Assert.False(Json().TryGetProperty("zone", out _));
    }

    [Fact]
    public void Build_AZone_IsWhereItIsHowFarItReachesNowAndAtTheEndAndWhatPhase()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _state.Zone.Returns(new WorldZone(300.4, 400.6, 812.6, 160, WorldZonePhase.Closing, now.AddMilliseconds(4321)));

        var json = JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state, now), Options)).RootElement;

        var zone = json.GetProperty("zone");
        Assert.Equal(300, zone.GetProperty("x").GetInt32());
        Assert.Equal(401, zone.GetProperty("y").GetInt32());
        Assert.Equal(813, zone.GetProperty("r").GetInt32());
        Assert.Equal(160, zone.GetProperty("f").GetInt32());
        Assert.Equal(1, zone.GetProperty("p").GetInt32());
        Assert.Equal(4321, zone.GetProperty("t").GetInt32());
    }

    [Fact]
    public void Build_AZonePastItsPhase_NeverSaysNegativeTime()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _state.Zone.Returns(new WorldZone(1, 2, 100, 100, WorldZonePhase.Holding, now.AddMilliseconds(-50)));

        var json = JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state, now), Options)).RootElement;

        Assert.Equal(0, json.GetProperty("zone").GetProperty("t").GetInt32());
    }

    [Fact]
    public void Build_NoBoss_LeavesItOut()
    {
        Assert.False(Json().TryGetProperty("boss", out _));
    }

    [Fact]
    public void Build_ABoss_IsWhereItIsHowBigHowHurtAndWhichWayItPoints()
    {
        var boss = new WorldBoss { Id = Guid.NewGuid(), X = 800.4, Y = 400.6, Size = 60, Hp = 15, MaxHp = 40, Angle = Math.PI / 2, Arms = 6 };
        _state.Boss.Returns(boss);

        var sent = Json().GetProperty("boss");

        Assert.Equal(boss.Id.ToString(), sent.GetProperty("guid").GetString());
        Assert.Equal(800, sent.GetProperty("x").GetInt32());
        Assert.Equal(401, sent.GetProperty("y").GetInt32());
        Assert.Equal(60, sent.GetProperty("s").GetInt32());
        Assert.Equal(38, sent.GetProperty("hp").GetInt32());
        Assert.Equal(90, sent.GetProperty("a").GetInt32());
        Assert.Equal(6, sent.GetProperty("n").GetInt32());
    }

    [Fact]
    public void Build_ABossAlmostDead_StillSaysItIsThere()
    {
        _state.Boss.Returns(new WorldBoss { Id = Guid.NewGuid(), X = 1, Y = 1, Size = 60, Hp = 0.2, MaxHp = 400, Arms = 1 });

        Assert.Equal(1, Json().GetProperty("boss").GetProperty("hp").GetInt32());
    }

    [Fact]
    public void Build_NoLightningWarning_LeavesTheListOut()
    {
        Assert.False(Json().TryGetProperty("strikes", out _));
    }

    [Fact]
    public void Build_LightningWarning_IsSpotRadiusAndMillisecondsLeft()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _strikes[Guid.NewGuid()] = new WorldStrike(100.4, 200.6, 90, now.AddMilliseconds(1234));

        var json = JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state, now), Options)).RootElement;

        var strike = json.GetProperty("strikes").EnumerateArray().Single();
        Assert.Equal(100, strike.GetProperty("x").GetInt32());
        Assert.Equal(201, strike.GetProperty("y").GetInt32());
        Assert.Equal(90, strike.GetProperty("r").GetInt32());
        Assert.Equal(1234, strike.GetProperty("t").GetInt32());
        Assert.Equal(0, strike.GetProperty("k").GetInt32());
    }

    [Fact]
    public void Build_AMeteorSaysItIsOne_SoTheClientDrawsItAsOne()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _strikes[Guid.NewGuid()] = new WorldStrike(10, 20, 130, now.AddMilliseconds(2000), WorldStrikeKind.Meteor);
        _strikes[Guid.NewGuid()] = new WorldStrike(30, 40, 90, now.AddMilliseconds(500), WorldStrikeKind.Lightning);

        var json = JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state, now), Options)).RootElement;

        var kinds = json.GetProperty("strikes").EnumerateArray().ToDictionary(strike => strike.GetProperty("x").GetInt32(), strike => strike.GetProperty("k").GetInt32());
        Assert.Equal(1, kinds[10]);
        Assert.Equal(0, kinds[30]);
    }

    [Fact]
    public void Build_LightningWarningPastItsMoment_NeverSaysNegativeTime()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _strikes[Guid.NewGuid()] = new WorldStrike(1, 2, 90, now.AddMilliseconds(-50));

        var json = JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state, now), Options)).RootElement;

        Assert.Equal(0, json.GetProperty("strikes")[0].GetProperty("t").GetInt32());
    }

    [Fact]
    public void Build_ShotHasPositionSizeAndWhoShotIt()
    {
        var shooter = AddPlayer("ana", (1, 2));
        var shot = Substitute.For<IObstacle>();
        shot.Guid.Returns(Guid.NewGuid());
        var at = Point(30.04, 40.0);
        shot.CurrentPosition.Returns(at);
        shot.Size.Returns(15);
        var owner = Substitute.For<ITrackableId>();
        var shooterGuid = shooter.Guid;
        owner.Guid.Returns(shooterGuid);
        shot.CreatedyBy.Returns(owner);
        _obstacles[shot.Guid] = shot;

        var sent = Json().GetProperty("shots")[0];

        Assert.Equal(shot.Guid.ToString(), sent.GetProperty("guid").GetString());
        Assert.Equal(30.0, sent.GetProperty("x").GetDouble());
        Assert.Equal(40.0, sent.GetProperty("y").GetDouble());
        Assert.Equal(15, sent.GetProperty("size").GetInt64());
        Assert.Equal(shooter.Guid.ToString(), sent.GetProperty("owner").GetString());
    }

    [Fact]
    public void Build_IsMuchSmallerThanSendingTheEntities()
    {
        for (var snake = 0; snake < 5; snake++)
            AddPlayer("p" + snake, Enumerable.Range(0, 60).Select(i => (100.0 + i * 15.123456, 100.0 + snake * 80.654321)).ToArray());
        for (var food = 0; food < 50; food++) AddFood(food * 30, food * 20);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(SnapshotBuilder.Build(_state), Options).Length;

        Assert.True(bytes < 9_000, $"{bytes} bytes");
    }

    private JsonElement JsonAt(DateTimeOffset now) => JsonDocument.Parse(JsonSerializer.Serialize(SnapshotBuilder.Build(_state, now), Options)).RootElement;

    [Fact]
    public void Build_NothingGoingOn_LeavesOutMinesBountyShowerAndRush()
    {
        var json = Json();

        Assert.False(json.TryGetProperty("mines", out _));
        Assert.False(json.TryGetProperty("bounty", out _));
        Assert.False(json.TryGetProperty("shower", out _));
        Assert.False(json.TryGetProperty("rush", out _));
    }

    [Fact]
    public void Build_Mines_AreTheirSpotTheBlastAndTheMillisecondsToArming()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var mines = new System.Collections.Concurrent.ConcurrentDictionary<Guid, WorldMine>();
        var fresh = new WorldMine(Guid.NewGuid(), 100.4, 200.6, 60, 20, now.AddMilliseconds(1500));
        var armed = new WorldMine(Guid.NewGuid(), 300, 400, 60, 20, now.AddMilliseconds(-10));
        mines[fresh.Id] = fresh;
        mines[armed.Id] = armed;
        _state.Mines.Returns(mines);

        var list = JsonAt(now).GetProperty("mines").EnumerateArray().ToList();

        Assert.Equal(2, list.Count);
        var unarmed = list.Single(mine => mine.GetProperty("x").GetInt32() == 100);
        Assert.Equal((201, 60, 1500), (unarmed.GetProperty("y").GetInt32(), unarmed.GetProperty("r").GetInt32(), unarmed.GetProperty("t").GetInt32()));
        Assert.Equal(0, list.Single(mine => mine.GetProperty("x").GetInt32() == 300).GetProperty("t").GetInt32());
    }

    [Fact]
    public void Build_NoMinesLeftLeavesTheListOut()
    {
        _state.Mines.Returns(new System.Collections.Concurrent.ConcurrentDictionary<Guid, WorldMine>());

        Assert.False(Json().TryGetProperty("mines", out _));
    }

    [Fact]
    public void Build_ABounty_IsTheWantedSnakeTheTimeLeftAndTheReward()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var target = Guid.NewGuid();
        _state.Bounty.Returns(new WorldBounty(target, now.AddMilliseconds(61234), 250, 10));

        var bounty = JsonAt(now).GetProperty("bounty");

        Assert.Equal(target, bounty.GetProperty("guid").GetGuid());
        Assert.Equal(61234, bounty.GetProperty("t").GetInt32());
        Assert.Equal(250, bounty.GetProperty("m").GetInt64());
    }

    [Fact]
    public void Build_ABountyPastItsTime_NeverSaysNegativeTime()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _state.Bounty.Returns(new WorldBounty(Guid.NewGuid(), now.AddMilliseconds(-5), 1, 0));

        Assert.Equal(0, JsonAt(now).GetProperty("bounty").GetProperty("t").GetInt32());
    }

    [Fact]
    public void Build_AFruitShowerAndASugarRush_AreTheMillisecondsLeft()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _state.FruitShowerEndsAt.Returns(now.AddMilliseconds(12000));
        _state.SugarRushEndsAt.Returns(now.AddMilliseconds(29500));

        var json = JsonAt(now);

        Assert.Equal(12000, json.GetProperty("shower").GetInt32());
        Assert.Equal(29500, json.GetProperty("rush").GetInt32());
    }

    [Fact]
    public void Build_NoVault_LeavesItOut() => Assert.False(Json().TryGetProperty("vault", out _));

    [Fact]
    public void Build_AVault_IsWhereItIsHowBigHowHurtAndHowLongItStays()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var vault = new WorldVault { Id = Guid.NewGuid(), X = 800.4, Y = 400.6, Size = 60, Hp = 15, MaxHp = 40, EndsAt = now.AddMilliseconds(42500), PotMass = 160 };
        vault.Damage[Guid.NewGuid()] = 25;
        _state.Vault.Returns(vault);

        var sent = JsonAt(now).GetProperty("vault");

        Assert.Equal(vault.Id.ToString(), sent.GetProperty("guid").GetString());
        Assert.Equal((800, 401, 60), (sent.GetProperty("x").GetInt32(), sent.GetProperty("y").GetInt32(), sent.GetProperty("s").GetInt32()));
        Assert.Equal(38, sent.GetProperty("hp").GetInt32());
        Assert.Equal(42500, sent.GetProperty("t").GetInt32());
        // Who damaged it and what is in the pot stay on the server.
        Assert.Equal(6, sent.EnumerateObject().Count());
    }

    [Fact]
    public void Build_AVaultAlmostOpen_StillSaysItIsThere_AndPastItsTimeNeverSaysNegativeTime()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _state.Vault.Returns(new WorldVault { Id = Guid.NewGuid(), X = 1, Y = 1, Size = 60, Hp = 1, MaxHp = 400, EndsAt = now.AddMilliseconds(-9) });

        var sent = JsonAt(now).GetProperty("vault");

        Assert.Equal((1, 0), (sent.GetProperty("hp").GetInt32(), sent.GetProperty("t").GetInt32()));
    }

    [Fact]
    public void ForViewer_KeepsTheVault_ItIsForTheWholeRoom()
    {
        var viewer = AddPlayer("me", (0, 0));
        _state.Vault.Returns(new WorldVault { Id = Guid.NewGuid(), X = 3000, Y = 3000, Size = 60, Hp = 4, MaxHp = 4 });
        var whole = SnapshotBuilder.Build(_state);

        var seen = SnapshotBuilder.ForViewer(whole, _state, viewer, ViewOf(viewer));

        Assert.NotNull(seen.Vault);
    }

    [Fact]
    public void Build_NoMaze_LeavesItOut() => Assert.False(Json().TryGetProperty("maze", out _));

    [Fact]
    public void Build_AMaze_IsOnlyWhatTheClientNeedsToBuildTheSameWalls()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var walls = Substitute.For<IMazeWalls>();
        _state.Maze.Returns(new WorldMaze(300.4, 200.6, 12, 8, 4, 60, 4000000000, 15, now.AddMilliseconds(90500), walls, Guid.NewGuid(), 2));

        var maze = JsonAt(now).GetProperty("maze");

        Assert.Equal(300, maze.GetProperty("x").GetInt32());
        Assert.Equal(201, maze.GetProperty("y").GetInt32());
        Assert.Equal(12, maze.GetProperty("c").GetInt32());
        Assert.Equal(8, maze.GetProperty("r").GetInt32());
        Assert.Equal(4, maze.GetProperty("k").GetInt32());
        Assert.Equal(60, maze.GetProperty("v").GetInt32());
        Assert.Equal(4000000000u, maze.GetProperty("s").GetUInt32());
        Assert.Equal(15, maze.GetProperty("u").GetInt32());
        Assert.Equal(90500, maze.GetProperty("t").GetInt32());
        Assert.Equal(9, maze.EnumerateObject().Count());
    }

    [Fact]
    public void Build_AMazePastItsTime_NeverSaysNegativeTime()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _state.Maze.Returns(new WorldMaze(0, 0, 3, 3, 3, 0, 1, 15, now.AddMilliseconds(-9), Substitute.For<IMazeWalls>(), Guid.NewGuid(), 0));

        Assert.Equal(0, JsonAt(now).GetProperty("maze").GetProperty("t").GetInt32());
    }

    [Fact]
    public void Build_AShowerPastItsTime_NeverSaysNegativeTime()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _state.FruitShowerEndsAt.Returns(now.AddMilliseconds(-9));

        Assert.Equal(0, JsonAt(now).GetProperty("shower").GetInt32());
    }

    [Fact]
    public void Build_WithoutFoods_LeavesTheListOut()
    {
        AddFood(10, 20);

        var json = JsonSerializer.SerializeToElement(SnapshotBuilder.Build(_state, includeFoods: false), Options);

        Assert.False(json.TryGetProperty("foods", out _));
    }

    [Fact]
    public void BuildFoods_TheSameFoodsAsASnapshotCarries()
    {
        AddFood(10, 20);
        AddFood(30, 40, value: 20, kind: FoodKind.Prize, color: "#ffd23f");

        var withSnapshot = SnapshotBuilder.Build(_state).Foods;

        Assert.Equal(JsonSerializer.Serialize(withSnapshot, Options), JsonSerializer.Serialize(SnapshotBuilder.BuildFoods(_state).Foods, Options));
    }

    [Fact]
    public void FoodsSignature_ChangesWhenAFoodIsEatenOrAppears_NotWithTheOrder()
    {
        var first = AddFood(10, 20);
        AddFood(30, 40);
        var before = SnapshotBuilder.FoodsSignature(_state);

        Assert.Equal(before, SnapshotBuilder.FoodsSignature(_state));
        AddFood(50, 60);
        var grown = SnapshotBuilder.FoodsSignature(_state);
        Assert.NotEqual(before, grown);
        _foods.Remove(first.Guid, out _);
        Assert.NotEqual(grown, SnapshotBuilder.FoodsSignature(_state));
    }


    [Fact]
    public void Build_AFatSnakeSendsItsWidthInPercent()
    {
        var player = AddPlayer("ana", (1, 2), (3, 4));
        player.WidthScale.Returns(1.734);

        var snake = Json().GetProperty("snakes")[0];

        Assert.Equal(173, snake.GetProperty("w").GetInt32());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Build_AThinSnakeLeavesItsWidthOut(double scale)
    {
        var player = AddPlayer("ana", (1, 2), (3, 4));
        player.WidthScale.Returns(scale);

        Assert.False(Json().GetProperty("snakes")[0].TryGetProperty("w", out _));
    }

    private IObstacle AddShot(double x, double y)
    {
        var shot = Substitute.For<IObstacle>();
        shot.Guid.Returns(Guid.NewGuid());
        var at = Point(x, y);
        shot.CurrentPosition.Returns(at);
        var owner = Substitute.For<ITrackableId>();
        shot.CreatedyBy.Returns(owner);
        _obstacles[shot.Guid] = shot;
        return shot;
    }

    /// <summary>The view of a player whose screen shows 400 by 200, so with the margin 450 and 350 to each side of its head.</summary>
    private ViewArea ViewOf(IPlayer viewer) => ViewArea.Of(viewer, new ViewSize(400, 200), _state.Room)!.Value;

    private List<Guid> SeenBy(IPlayer viewer)
        => SnapshotBuilder.ForViewer(SnapshotBuilder.Build(_state), _state, viewer, ViewOf(viewer)).Snakes.Select(snake => snake.Guid).ToList();

    [Fact]
    public void ForViewer_LeavesOutTheSnakesFarFromTheViewer()
    {
        var viewer = AddPlayer("me", (500, 500));
        var near = AddPlayer("near", (800, 600));
        AddPlayer("far", (1400, 500));

        Assert.Equal(new[] { viewer.Guid, near.Guid }.Order(), SeenBy(viewer).Order());
    }

    [Fact]
    public void ForViewer_KeepsASnakeWhoseHeadIsFarButWhoseBodyIsInView()
    {
        var viewer = AddPlayer("me", (500, 500));
        var longOne = AddPlayer("long", (700, 500), (1100, 500), (1400, 500));

        Assert.Contains(longOne.Guid, SeenBy(viewer));
    }

    [Fact]
    public void ForViewer_KeepsTheWantedSnakeWhereverItIs()
    {
        var viewer = AddPlayer("me", (500, 500));
        var wanted = AddPlayer("wanted", (1400, 950));
        var target = wanted.Guid;
        _state.Bounty.Returns(new WorldBounty(target, DateTimeOffset.UtcNow.AddSeconds(30), 250, 10));

        Assert.Contains(target, SeenBy(viewer));
    }

    [Fact]
    public void ForViewer_KeepsASnakeAcrossTheEdgeOfTheWorld()
    {
        var viewer = AddPlayer("me", (20, 500));
        var across = AddPlayer("across", (1800, 500));

        Assert.Contains(across.Guid, SeenBy(viewer));
    }

    [Fact]
    public void ForViewer_LeavesOutTheShotsFarFromTheViewer()
    {
        var viewer = AddPlayer("me", (500, 500));
        var near = AddShot(600, 520);
        AddShot(1400, 500);

        var shots = SnapshotBuilder.ForViewer(SnapshotBuilder.Build(_state), _state, viewer, ViewOf(viewer)).Shots;

        Assert.Equal(near.Guid, Assert.Single(shots).Guid);
    }

    [Fact]
    public void ForViewer_KeepsWhatBelongsToTheWholeRoom()
    {
        var viewer = AddPlayer("me", (500, 500));
        var whole = SnapshotBuilder.Build(_state);

        var mine = SnapshotBuilder.ForViewer(whole, _state, viewer, ViewOf(viewer));

        Assert.Same(whole.Room, mine.Room);
        Assert.Same(whole.Strikes, mine.Strikes);
        Assert.Same(whole.Mines, mine.Mines);
    }

    [Fact]
    public void BuildFoods_ForAView_IsTheFoodsInItAndEveryPrize()
    {
        var viewer = AddPlayer("me", (500, 500));
        AddFood(600, 500);
        AddFood(1400, 950);
        AddFood(1450, 1000, value: 20, kind: FoodKind.Prize);

        var foods = SnapshotBuilder.BuildFoods(_state, ViewOf(viewer)).Foods;

        Assert.Equal(new[] { 600, 1450 }, foods.Select(food => food.X).Order());
    }

    [Fact]
    public void FoodsById_IsTheFoodsOfBuildFoods_UnderTheirGuids()
    {
        var viewer = AddPlayer("me", (500, 500));
        var near = AddFood(600, 500);
        AddFood(1400, 950);

        var foods = SnapshotBuilder.FoodsById(_state, ViewOf(viewer));

        Assert.Equal(near.Guid, Assert.Single(foods).Key);
        Assert.Equal(SnapshotBuilder.BuildFoods(_state, ViewOf(viewer)).Foods, foods.Values);
    }

    [Fact]
    public void FoodsSignature_ForAView_ChangesOnlyWithTheFoodsInIt()
    {
        var viewer = AddPlayer("me", (500, 500));
        AddFood(600, 500);
        var before = SnapshotBuilder.FoodsSignature(_state, ViewOf(viewer));

        AddFood(1400, 950);
        Assert.Equal(before, SnapshotBuilder.FoodsSignature(_state, ViewOf(viewer)));

        AddFood(620, 520);
        Assert.NotEqual(before, SnapshotBuilder.FoodsSignature(_state, ViewOf(viewer)));
    }
}
