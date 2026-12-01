using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

public sealed class CustomEventRulesTests
{
    /// <summary>The gold rush of docs/CUSTOM_EVENTS.md: a circle of 400, 40 s, warning 5 s, rich food rain and 8 strikes on the body.</summary>
    public static CustomEventDefinition GoldRush(Func<CustomEventDefinition, CustomEventDefinition>? change = null)
    {
        var rush = new CustomEventDefinition
        {
            Id = "gold-rush", Status = CustomEventStatus.Live, NameEn = "Gold rush", NamePt = "Corrida do ouro", TextEn = "{n}: gold falls on the circle, {s}s",
            Icon = "game-icons:two-coins", Colour = "#ffd23f", Sound = "shower", MinIntervalSeconds = 300, MaxIntervalSeconds = 600, MinPlayers = 1,
            DurationSeconds = 40, WarningSeconds = 5, Place = CustomEventPlace.Circle, Radius = 400,
            Effects =
            [
                new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 12, ValueFactor = 4 },
                new CustomEventEffect { Block = CustomEventBlock.Strikes, Count = 8, StrikeRadius = 90, WarningMilliseconds = 1500, AimedShare = 0.25 },
            ],
        };
        return change?.Invoke(rush) ?? rush;
    }

    private static IReadOnlyList<string> ProblemsOf(Func<CustomEventDefinition, CustomEventDefinition> change) => CustomEventRules.Problems(GoldRush(change));

    [Fact]
    public void Problems_TheGoldRush_HasNone()
        => Assert.Empty(CustomEventRules.Problems(GoldRush()));

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("Gold-Rush")]
    [InlineData("gold rush")]
    [InlineData("gold_rush")]
    [InlineData("lightning")]
    [InlineData("vault")]
    [InlineData("fruit-shower")]
    [InlineData("custom")]
    public void Problems_AnIdThatIsNotSmallLettersOrIsBuiltIn_IsRefused(string id)
        => Assert.NotEmpty(ProblemsOf(rush => rush with { Id = id }));

    [Fact]
    public void Problems_AnIdOf41Characters_IsRefused()
        => Assert.NotEmpty(ProblemsOf(rush => rush with { Id = new string('a', 41) }));

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(600, true)]
    [InlineData(601, false)]
    public void Problems_TheDuration_IsFiveSecondsToTenMinutes(int seconds, bool accepted)
        => Assert.Equal(accepted, ProblemsOf(rush => rush with { DurationSeconds = seconds, Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 2 }] }).Count == 0);

    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    public void Problems_TwoOfTheSameAreAtLeastSixtySecondsApart(int seconds, bool accepted)
        => Assert.Equal(accepted, ProblemsOf(rush => rush with { MinIntervalSeconds = seconds, MaxIntervalSeconds = 600 }).Count == 0);

    [Fact]
    public void Problems_ALongestWaitShorterThanTheShortest_IsRefused()
        => Assert.NotEmpty(ProblemsOf(rush => rush with { MinIntervalSeconds = 300, MaxIntervalSeconds = 200 }));

    [Fact]
    public void Problems_SevenEffects_AreTooMany()
        => Assert.Contains(ProblemsOf(rush => rush with { Effects = Enumerable.Range(0, 7).Select(_ => new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 1 }).ToList() }),
            problem => problem.Contains("at most 6 effects"));

    [Fact]
    public void Problems_NoEffect_IsRefused()
        => Assert.NotEmpty(ProblemsOf(rush => rush with { Effects = [] }));

    [Theory]
    [InlineData(49, false)]
    [InlineData(50, true)]
    [InlineData(2000, true)]
    [InlineData(2001, false)]
    public void Problems_TheRadiusOfTheCircle_IsCapped(int radius, bool accepted)
        => Assert.Equal(accepted, ProblemsOf(rush => rush with { Radius = radius }).Count == 0);

    [Fact]
    public void Problems_TheWholeMap_DoesNotReadTheRadius()
        => Assert.Empty(ProblemsOf(rush => rush with { Place = CustomEventPlace.Map, Radius = 0 }));

    [Theory]
    [InlineData(9, false)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void Problems_AStrikeReachesAtMost300(int radius, bool accepted)
        => Assert.Equal(accepted, ProblemsOf(rush => rush with { Effects = [new CustomEventEffect { Block = CustomEventBlock.Strikes, StrikeRadius = radius }] }).Count == 0);

    [Fact]
    public void Problems_StrikesOfAllBlocksAddUpToAtMost40()
    {
        var thirty = new CustomEventEffect { Block = CustomEventBlock.Strikes, Count = 30 };
        Assert.Contains(ProblemsOf(rush => rush with { Effects = [thirty, thirty] }), problem => problem.Contains("add up to 60"));
        Assert.Empty(ProblemsOf(rush => rush with { Effects = [thirty, thirty with { Count = 10 }] }));
    }

    [Fact]
    public void Problems_FoodOfAllRainsAddsUpToAtMost15ASecond()
    {
        var ten = new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 10 };
        Assert.Contains(ProblemsOf(rush => rush with { Effects = [ten, ten] }), problem => problem.Contains("a second"));
        Assert.NotEmpty(ProblemsOf(rush => rush with { Effects = [ten with { PerSecond = 16 }] }));
        Assert.NotEmpty(ProblemsOf(rush => rush with { Effects = [ten with { ValueFactor = 11 }] }));
    }

    [Theory]
    [InlineData("Regeneration", 20, true)]
    [InlineData("Regeneration", 0, false)]
    [InlineData("Armor", 0.5, true)]
    [InlineData("Armor", 1, false)]
    [InlineData("Invulnerable", 0, true)]
    [InlineData("Teleport", 1, false)]
    [InlineData(null, 1, false)]
    public void Problems_AnAreaEffect_IsAPowerUpInItsRange(string? effect, double amount, bool accepted)
        => Assert.Equal(accepted, ProblemsOf(rush => rush with { Effects = [new CustomEventEffect { Block = CustomEventBlock.AreaEffect, Effect = effect, Amount = amount }] }).Count == 0);

    [Fact]
    public void Problems_AnEffectOutsideTheEvent_IsRefused()
    {
        Assert.NotEmpty(ProblemsOf(rush => rush with { Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, FromSecond = 40 }] }));
        Assert.NotEmpty(ProblemsOf(rush => rush with { Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, FromSecond = 10, ToSecond = 10 }] }));
        Assert.NotEmpty(ProblemsOf(rush => rush with { Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, ToSecond = 41 }] }));
        Assert.Empty(ProblemsOf(rush => rush with { Effects = [new CustomEventEffect { Block = CustomEventBlock.FoodRain, FromSecond = 10, ToSecond = 40 }] }));
    }

    [Theory]
    [InlineData("<b>Gold</b>")]
    [InlineData("Gold\nrush")]
    [InlineData("Gold {x}")]
    public void Problems_ANameWithMarkupALineBreakOrAPlaceholder_IsRefused(string name)
        => Assert.NotEmpty(ProblemsOf(rush => rush with { NameEn = name }));

    [Fact]
    public void Problems_NamesAndTextsAreLengthCapped()
    {
        Assert.NotEmpty(ProblemsOf(rush => rush with { NameEn = new string('g', 41) }));
        Assert.NotEmpty(ProblemsOf(rush => rush with { NamePt = new string('g', 41) }));
        Assert.NotEmpty(ProblemsOf(rush => rush with { TextEn = new string('g', 141) }));
        Assert.NotEmpty(ProblemsOf(rush => rush with { NameEn = " " }));
        Assert.Empty(ProblemsOf(rush => rush with { NamePt = null, TextEn = null, TextPt = "" }));
    }

    [Fact]
    public void Problems_ATextWithAnUnknownPlaceholder_SaysWhichAreKnown()
        => Assert.Contains(ProblemsOf(rush => rush with { TextEn = "{who} wins" }), problem => problem.Contains("{n}, {s}, {d}"));

    [Theory]
    [InlineData("game-icons:two-coins", "#ffd23f", "shower", true)]
    [InlineData("mdi-star", "#FFD23F", "lightning", true)]
    [InlineData("pixelarticons:trophy", "#ffd23f", "shower", true)]
    [InlineData("ph:crown-simple-fill", "#ffd23f", "shower", true)]
    [InlineData("ph:Crown", "#ffd23f", "shower", false)]
    [InlineData("lucide:trophy", "#ffd23f", "shower", false)]
    [InlineData("javascript:alert(1)", "#ffd23f", "shower", false)]
    [InlineData("game-icons:two-coins", "gold", "shower", false)]
    [InlineData("game-icons:two-coins", "#ffd23f", "trumpet", false)]
    public void Problems_TheIconColourAndSoundComeFromWhatTheClientHas(string icon, string colour, string sound, bool accepted)
        => Assert.Equal(accepted, ProblemsOf(rush => rush with { Icon = icon, Colour = colour, Sound = sound }).Count == 0);

    [Fact]
    public void Problems_ATintIsAColourAndAtMost60Percent()
    {
        Assert.Empty(ProblemsOf(rush => rush with { TintColour = "#000000", TintAlpha = 0.4 }));
        Assert.NotEmpty(ProblemsOf(rush => rush with { TintColour = "black" }));
        Assert.NotEmpty(ProblemsOf(rush => rush with { TintAlpha = 0.7 }));
    }

    [Fact]
    public void Problems_OfTheList_TwoWithOneIdAndMoreThan50_AreRefused()
    {
        Assert.Contains(CustomEventRules.Problems([GoldRush(), GoldRush()]), problem => problem.Contains("share the id"));
        var many = Enumerable.Range(0, 51).Select(index => GoldRush(rush => rush with { Id = $"rush-{index}" })).ToList();
        Assert.Contains(CustomEventRules.Problems(many), problem => problem.Contains("at most 50"));
    }

    [Fact]
    public void EnsureValid_GivesEveryReasonInOneTypedException()
    {
        var thrown = Assert.Throws<CustomEventInvalidException>(() => CustomEventRules.EnsureValid([GoldRush(rush => rush with { Id = "X", DurationSeconds = 1 })]));
        Assert.True(thrown.Problems.Count >= 2);
        Assert.IsAssignableFrom<ArgumentException>(thrown);
    }

    [Fact]
    public void GameplayConfig_EnsureValid_ChecksItsCustomEvents()
    {
        var config = GameplayConfig.Defaults with { CustomEvents = [GoldRush(rush => rush with { DurationSeconds = 1 })] };
        Assert.Throws<CustomEventInvalidException>(config.EnsureValid);
        (GameplayConfig.Defaults with { CustomEvents = [GoldRush()] }).EnsureValid();
    }

    [Fact]
    public void GameplayConfig_WithoutCustomEvents_ReadsAsNone()
    {
        var config = System.Text.Json.JsonSerializer.Deserialize<GameplayConfig>("{}", GameplayConfig.Json)!;
        Assert.Empty(config.CustomEvents);
    }

    [Fact]
    public void GameplayConfig_ARecipe_GoesThereAndBackUnchanged()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(GameplayConfig.Defaults with { CustomEvents = [GoldRush()] }, GameplayConfig.Json);
        var back = System.Text.Json.JsonSerializer.Deserialize<GameplayConfig>(json, GameplayConfig.Json)!;
        Assert.True(CustomEventRules.Same(GoldRush(), Assert.Single(back.CustomEvents)));
        Assert.Contains("\"status\": \"Live\"", json);
    }

    // Status and rooms

    private static Library.Commons.Game.Domain.Interfaces.Entities.IRoom Room(RoomGameplay? gameplay = null)
    {
        var room = NSubstitute.Substitute.For<Library.Commons.Game.Domain.Interfaces.Entities.IRoom>();
        room.Gameplay = gameplay ?? RoomGameplay.Default;
        return room;
    }

    [Fact]
    public void AppliesTo_Off_Never()
        => Assert.False(GoldRush(rush => rush with { Status = CustomEventStatus.Off }).AppliesTo(Room(RoomGameplay.Default.WithToggle("event", "gold-rush", true))));

    [Fact]
    public void AppliesTo_Live_EveryRoomButOneThatSwitchedItOff()
    {
        Assert.True(GoldRush().AppliesTo(Room()));
        Assert.False(GoldRush().AppliesTo(Room(RoomGameplay.Default.WithToggle("event", "gold-rush", false))));
    }

    [Fact]
    public void AppliesTo_Trial_OnlyARoomThatSwitchedItOn()
    {
        var trial = GoldRush(rush => rush with { Status = CustomEventStatus.Trial });
        Assert.False(trial.AppliesTo(Room()));
        Assert.True(trial.AppliesTo(Room(RoomGameplay.Default.WithToggle("event", "gold-rush", true))));
    }

    // Live changes are the owner's

    [Fact]
    public void LiveChanges_ANewLiveOneOneMadeLiveAndAChangedLiveOne_AreListed()
    {
        var trial = GoldRush(rush => rush with { Status = CustomEventStatus.Trial });
        Assert.Equal(["gold-rush"], CustomEventRules.LiveChanges([], [GoldRush()]));
        Assert.Equal(["gold-rush"], CustomEventRules.LiveChanges([trial], [GoldRush()]));
        Assert.Equal(["gold-rush"], CustomEventRules.LiveChanges([GoldRush()], [GoldRush(rush => rush with { Radius = 300 })]));
    }

    [Fact]
    public void LiveChanges_TheSameLiveOneOrOneTakenOffLive_AreNotListed()
    {
        Assert.Empty(CustomEventRules.LiveChanges([GoldRush()], [GoldRush()]));
        Assert.Empty(CustomEventRules.LiveChanges([GoldRush()], [GoldRush(rush => rush with { Status = CustomEventStatus.Off })]));
        Assert.Empty(CustomEventRules.LiveChanges([GoldRush()], []));
    }

    // Cost

    [Fact]
    public void CostOf_TheGoldRush_HasAFewStrikesAliveAndAFewHundredBytes()
    {
        var cost = CustomEventRules.CostOf(GoldRush());
        Assert.InRange(cost.Objects, 1, 8);
        Assert.InRange(cost.SnapshotBytes, 60, 420);
        Assert.True(cost.Danger > 0);
        Assert.True(CustomEventRules.CostOf(GoldRush(rush => rush with { Effects = [rush.Effects[1] with { HeadsToo = true }] })).Danger > cost.Danger);
    }

    // Where

    [Fact]
    public void AreaFor_ACircle_IsWholeInsideTheRoom()
    {
        var area = CustomEventRules.AreaFor(GoldRush(), 2000, 1000, [], () => 0.999);
        Assert.Equal(400, area.Radius);
        Assert.InRange(area.X, 400, 1600);
        Assert.InRange(area.Y, 400, 600);
    }

    [Fact]
    public void AreaFor_AroundASnake_IsAroundAHead_AndTheWholeMapHasNone()
    {
        var area = CustomEventRules.AreaFor(GoldRush(rush => rush with { Place = CustomEventPlace.AroundSnake }), 2000, 1000, [new Point(300, 200)], () => 0.5);
        Assert.Equal((300, 200), (area.X, area.Y));
        Assert.True(CustomEventRules.AreaFor(GoldRush(rush => rush with { Place = CustomEventPlace.Map }), 2000, 1000, [], () => 0.5).IsWholeMap);
    }

    [Fact]
    public void SpotIn_ACircle_IsInsideIt()
    {
        var random = new Random(7);
        var area = new CustomEventArea(1000, 500, 400);
        for (var index = 0; index < 500; index++)
        {
            var spot = CustomEventRules.SpotIn(area, 2000, 1000, random.NextDouble);
            Assert.True(CustomEventRules.Contains(area, spot, 2000, 1000));
        }
    }

    [Fact]
    public void Contains_TheWorldWraps()
        => Assert.True(CustomEventRules.Contains(new CustomEventArea(10, 500, 100), new Point(1980, 500), 2000, 1000));

    [Fact]
    public void StrikeMoments_AreSpreadSoTheLastFallsBeforeTheEffectEnds()
    {
        var onAt = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var random = new Random(3);
        var moments = CustomEventRules.StrikeMoments(new CustomEventEffect { Block = CustomEventBlock.Strikes, Count = 8, FromSecond = 5, ToSecond = 20, WarningMilliseconds = 2000 }, 40, onAt, random.NextDouble);
        Assert.Equal(8, moments.Count);
        Assert.All(moments, moment => Assert.InRange(moment, onAt.AddSeconds(5), onAt.AddSeconds(18)));
        Assert.Equal(moments.Order(), moments);
    }

    [Fact]
    public void StrikeSpot_Aimed_LandsNearAHeadInsideTheArea_NeverOneOutside()
    {
        var area = new CustomEventArea(1000, 500, 200);
        var aimed = new CustomEventEffect { Block = CustomEventBlock.Strikes, AimedShare = 1, StrikeRadius = 50 };
        var random = new Random(5);
        for (var index = 0; index < 100; index++)
        {
            var spot = CustomEventRules.StrikeSpot(aimed, area, 2000, 1000, [new Point(1050, 500), new Point(100, 100)], random.NextDouble);
            Assert.InRange(Math.Sqrt(Math.Pow(spot.X - 1050, 2) + Math.Pow(spot.Y - 500, 2)), 0, 30.001);
        }
    }

    [Fact]
    public void FoodOwed_CarriesTheRestAndCatchesUpAtMostOneSecond()
    {
        Assert.Equal((6, 0.0), CustomEventRules.FoodOwed(12, 0, TimeSpan.FromMilliseconds(500)));
        var (foods, carry) = CustomEventRules.FoodOwed(12, 0.5, TimeSpan.FromMilliseconds(100));
        Assert.Equal(1, foods);
        Assert.Equal(0.7, carry, 6);
        Assert.Equal(12, CustomEventRules.FoodOwed(12, 0, TimeSpan.FromSeconds(10)).Foods);
    }

    [Fact]
    public void ReachOf_IsTheBiggerOfTheCircleAndTheStrikes()
    {
        Assert.Equal(400, CustomEventRules.ReachOf(GoldRush()));
        Assert.Equal(90, CustomEventRules.ReachOf(GoldRush(rush => rush with { Place = CustomEventPlace.Map })));
    }

    [Theory]
    [InlineData("custom:gold-rush", true, "gold-rush")]
    [InlineData("CUSTOM:gold-rush", true, "gold-rush")]
    [InlineData("custom:", false, "")]
    [InlineData("lightning", false, "")]
    public void IsTrigger_ReadsTheCustomKind(string kind, bool custom, string id)
    {
        Assert.Equal(custom, CustomEventRules.IsTrigger(kind, out var found));
        Assert.Equal(id, found);
    }

    // Power-ups refreshed by an area

    [Fact]
    public void Refresh_GivesTheEffect_AndNeverCutsALongerOneShort()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var given = PowerUpRules.Refresh([], "Regeneration", 20, now.AddMilliseconds(600), now);
        Assert.Equal(new ActivePowerUp("Regeneration", 20, now.AddMilliseconds(600)), Assert.Single(given));
        var reward = new ActivePowerUp("Regeneration", 5, now.AddSeconds(30));
        Assert.Equal(reward, Assert.Single(PowerUpRules.Refresh([reward], "Regeneration", 20, now.AddMilliseconds(600), now)));
        Assert.Empty(PowerUpRules.Refresh([], "Teleport", 1, now.AddSeconds(1), now));
    }

    // The ledger of mass made from nothing

    [Fact]
    public void MassLedger_GrantsAtMost500AnEventAnd5000ARoomInAnHour()
    {
        var ledger = new EventMassLedger();
        var room = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(400, ledger.Grant(room, 1, 400, now));
        Assert.Equal(100, ledger.Grant(room, 1, 400, now));
        Assert.Equal(0, ledger.Grant(room, 1, 1, now));
        for (var instance = 2; instance <= 10; instance++) ledger.Grant(room, instance, 500, now);
        Assert.Equal(0, ledger.Grant(room, 11, 100, now.AddMinutes(59)));
        Assert.Equal(100, ledger.Grant(room, 11, 100, now.AddHours(1)));
        Assert.Equal(500, ledger.Grant(Guid.NewGuid(), 1, 500, now));
    }
}
