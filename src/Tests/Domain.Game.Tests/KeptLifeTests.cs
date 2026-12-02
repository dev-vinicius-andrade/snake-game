using Domain.Game.Keeping;
using Domain.Game.Stats;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>A life in keeping as a value (docs/GAME_DESIGN.md, 5c): written and read back whole, or not at all; whose it is and where it may come back.</summary>
public sealed class KeptLifeTests
{
    private static KeptLife ALife() => new()
    {
        Score = 240, PeakScore = 310, FoodsEaten = 57, GrantedPerks = ["magnet", "armor"], TierSurges = new Dictionary<string, int> { ["armor"] = 2 },
        BonusLives = 1, LivesUsed = 1, BoostTrailOwed = 0.5, RegeneratedMass = 0.25, SecondsAlive = 182.5,
        Tally = new KeptTally { Kills = 3, Turrets = 1, Vaults = 0, Prizes = 2, Bounties = 1 },
        Stats = new LifeStatsState { PlayedSeconds = 182.5, Kills = 3, Foods = 57, BestScore = 310, DamageDealt = 12.5, BoostedSeconds = 4 },
    };

    [Fact]
    public void AKeptLife_ReadsBackAsItWasWritten()
    {
        var life = ALife();

        var read = KeptLifeCodec.TryRead(KeptLifeCodec.Write(life));

        Assert.NotNull(read);
        Assert.Equal(life.Score, read!.Score);
        Assert.Equal(life.PeakScore, read.PeakScore);
        Assert.Equal(life.GrantedPerks, read.GrantedPerks);
        Assert.Equal(2, read.TierSurges["armor"]);
        Assert.Equal(life.Tally, read.Tally);
        Assert.Equal(life.Stats, read.Stats);
        Assert.Equal(KeptLife.CurrentVersion, read.Version);
    }

    [Fact]
    public void AKeptLifeOfAVersionThisBuildDoesNotKnow_IsDroppedWhole()
    {
        var text = KeptLifeCodec.Write(ALife() with { Version = KeptLife.CurrentVersion + 1 });

        Assert.Null(KeptLifeCodec.TryRead(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"version\":1,\"score\":\"many\"}")]
    [InlineData("{\"score\":10}")]
    public void TextThatIsNoKeptLife_IsNone(string text) => Assert.Null(KeptLifeCodec.TryRead(text));

    public static TheoryData<KeptLife> Impossible => new()
    {
        ALife() with { Score = -1 },
        ALife() with { Score = KeptLifeCodec.MaxScore + 1 },
        ALife() with { FoodsEaten = -5 },
        ALife() with { BonusLives = PerkReward.MaxLives + 1 },
        ALife() with { BoostTrailOwed = 1 },
        ALife() with { RegeneratedMass = double.NaN },
        ALife() with { SecondsAlive = -1 },
        ALife() with { GrantedPerks = Enumerable.Range(0, KeptLifeCodec.MaxPerks + 1).Select(index => $"p{index}").ToArray() },
        ALife() with { GrantedPerks = [new string('x', KeptLifeCodec.MaxPerkId + 1)] },
        ALife() with { TierSurges = new Dictionary<string, int> { ["armor"] = -1 } },
        ALife() with { Tally = new KeptTally { Kills = -1 } },
        ALife() with { Stats = new LifeStatsState { Kills = -3 } },
    };

    [Theory]
    [MemberData(nameof(Impossible))]
    public void ALifeWithANumberNoLifeCanHave_IsNotGivenBack(KeptLife life) => Assert.False(KeptLifeCodec.IsPlausible(life));

    [Fact]
    public void ATextLongerThanTheMost_IsNotRead()
    {
        var padded = KeptLifeCodec.Write(ALife())[..^1] + ",\"pad\":\"" + new string('a', KeptLifeCodec.MaxBytes) + "\"}";

        Assert.Null(KeptLifeCodec.TryRead(padded));
    }

    [Fact]
    public void FieldsItDoesNotKnow_AreIgnored()
    {
        var written = KeptLifeCodec.Write(ALife());
        var text = written[..^1] + ",\"position\":{\"x\":1}}";

        Assert.Equal(240, KeptLifeCodec.TryRead(text)!.Score);
    }

    private static IRoom Room(bool isPrivate = false, bool survival = false)
    {
        var room = Substitute.For<IRoom>();
        room.Guid.Returns(Guid.Parse("8b1c3f1e-3c51-4d6a-9d3c-1d6c0f5a7e10"));
        room.IsPrivate.Returns(isPrivate);
        room.Gameplay.Returns(survival ? new RoomGameplay { Mode = GameMode.Survival } : null);
        return room;
    }

    [Fact]
    public void ALifeOfAnOpenRoom_ComesBackIntoAnyOpenRoom_OneOfAPrivateRoomOnlyIntoThatRoom_AndASurvivalRunIsNotKept()
    {
        Assert.Equal(KeptLifeRules.OpenOrigin, KeptLifeRules.OriginOf(Room()));
        Assert.Equal("private:8b1c3f1e3c514d6a9d3c1d6c0f5a7e10", KeptLifeRules.OriginOf(Room(isPrivate: true)));
        Assert.Null(KeptLifeRules.OriginOf(Room(survival: true)));
        Assert.True(KeptLifeRules.IsOrigin(KeptLifeRules.OriginOf(Room(isPrivate: true))));
        Assert.False(KeptLifeRules.IsOrigin("private:nope"));
    }

    [Fact]
    public void TheOwner_IsTheAccount_ElseTheDevice_ElseNobody()
    {
        var account = Guid.NewGuid();
        var key = KeptLifeRules.HashKey(new string('k', 43));

        Assert.Equal("a:" + account.ToString("N"), KeptLifeRules.OwnerOf(account, key));
        Assert.Equal("d:" + key, KeptLifeRules.OwnerOf(null, key));
        Assert.Null(KeptLifeRules.OwnerOf(null, null));
        Assert.True(KeptLifeRules.IsOwner(KeptLifeRules.OwnerOf(account, null)));
        Assert.True(KeptLifeRules.IsOwner(KeptLifeRules.OwnerOf(null, key)));
        Assert.False(KeptLifeRules.IsOwner("d:short"));
        Assert.False(KeptLifeRules.IsOwner("someone"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("has spaces in it and is long enough to pass")]
    [InlineData("plus+signs+are+not+base64url+at+all+here")]
    public void AKeyOfTheWrongShape_HasNoHash(string? key) => Assert.Null(KeptLifeRules.HashKey(key));

    [Fact]
    public void AKey_IsKeptAsItsHashOnly()
    {
        var key = "Abc_def-0123456789ABCDEFGHIJKLMNOPQRSTUVWXY";

        var hash = KeptLifeRules.HashKey(key);

        Assert.Equal(64, hash!.Length);
        Assert.DoesNotContain(key, hash);
        Assert.Equal(hash, KeptLifeRules.HashKey(key));
    }

    [Fact]
    public void TheStatsOfALife_GoOnAfterTheTimeAway_AsOneLife()
    {
        var start = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        var stats = LifeStats.Begin(start, 0, 6);
        stats.Ate(FoodKind.Normal);
        stats.Killed(start.AddSeconds(30));
        stats.Observe(120, 20);

        var kept = stats.Export(start.AddSeconds(100));
        // Ten minutes away, then forty more seconds of play.
        var resumed = LifeStats.Resume(kept, start.AddSeconds(700));
        resumed.Killed(start.AddSeconds(710));
        var report = resumed.Finish(start.AddSeconds(740), Guid.NewGuid());

        Assert.Equal(1, report.Counters[StatKeys.Games]);
        Assert.Equal(2, report.Counters[StatKeys.Kills]);
        Assert.Equal(1, report.Counters[StatKeys.Foods]);
        Assert.Equal(140, report.Counters[StatKeys.PlaySeconds]);
        Assert.Equal(140, report.Maxima[StatKeys.LongestLife]);
        Assert.Equal(2, report.Maxima[StatKeys.BestKillsInLife]);
        Assert.Equal(120, report.Maxima[StatKeys.BestScore]);
    }
}
