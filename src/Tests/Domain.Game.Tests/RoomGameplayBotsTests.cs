using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

/// <summary>The bots a host asks for in a private room travel with the other choices of the room, in its gameplay.</summary>
public sealed class RoomGameplayBotsTests
{
    [Fact]
    public void ANewOne_HasNoBots_OfTheNormalDifficulty()
    {
        var gameplay = new RoomGameplay();

        Assert.Equal(0, gameplay.Bots);
        Assert.Equal(BotDifficulty.Normal, gameplay.BotDifficulty);
    }

    [Fact]
    public void AskingForBots_IsNoLongerTheDefault()
        => Assert.False(new RoomGameplay { Bots = 3 }.IsDefault);

    [Fact]
    public void ToMap_WritesTheBotsAndTheirDifficulty_WhenThereAreAny()
    {
        var map = new RoomGameplay { Bots = 3, BotDifficulty = BotDifficulty.Hard }.ToMap();

        Assert.Equal("3", map[RoomGameplay.BotsKey]);
        Assert.Equal("hard", map[RoomGameplay.BotDifficultyKey]);
    }

    [Fact]
    public void ToMap_WithoutBots_SaysNothingOfThem()
    {
        var map = new RoomGameplay { BotDifficulty = BotDifficulty.Easy }.ToMap();

        Assert.False(map.ContainsKey(RoomGameplay.BotsKey));
        Assert.False(map.ContainsKey(RoomGameplay.BotDifficultyKey));
    }

    [Theory]
    [InlineData(BotDifficulty.Easy)]
    [InlineData(BotDifficulty.Normal)]
    [InlineData(BotDifficulty.Hard)]
    public void FromMap_ReadsWhatToMapWrote(BotDifficulty difficulty)
    {
        var gameplay = new RoomGameplay { Turret = FeaturePreset.Off, Bots = 5, BotDifficulty = difficulty };

        Assert.Equal(gameplay, RoomGameplay.FromMap(gameplay.ToMap()));
    }

    [Theory]
    [InlineData("2", "EASY", 2, BotDifficulty.Easy)]
    [InlineData(" 4 ", "hard", 4, BotDifficulty.Hard)]
    [InlineData("3", "brutal", 3, BotDifficulty.Normal)]
    [InlineData("3", "", 3, BotDifficulty.Normal)]
    [InlineData("-2", "hard", 0, BotDifficulty.Normal)]
    [InlineData("many", "hard", 0, BotDifficulty.Normal)]
    [InlineData("9999", "easy", RoomGameplay.MaxBots, BotDifficulty.Easy)]
    public void FromMap_IsKindToWhatItDoesNotUnderstand(string bots, string difficulty, int expectedBots, BotDifficulty expectedDifficulty)
    {
        var gameplay = RoomGameplay.FromMap(new Dictionary<string, string> { ["bots"] = bots, ["botDifficulty"] = difficulty });

        Assert.Equal((expectedBots, expectedDifficulty), (gameplay.Bots, gameplay.BotDifficulty));
    }

    [Fact]
    public void FromMap_ADifficultyWithoutBots_IsTheDefault()
        => Assert.True(RoomGameplay.FromMap(new Dictionary<string, string> { ["botDifficulty"] = "hard" }).IsDefault);

    [Fact]
    public void FromMap_TheKeysAreReadWhateverTheirCase()
    {
        var gameplay = RoomGameplay.FromMap(new Dictionary<string, string> { ["BOTS"] = "2", ["BotDifficulty"] = "easy" });

        Assert.Equal((2, BotDifficulty.Easy), (gameplay.Bots, gameplay.BotDifficulty));
    }

    [Fact]
    public void Equals_TellsRoomsWithOtherBotsApart()
    {
        Assert.NotEqual(new RoomGameplay { Bots = 2 }, new RoomGameplay { Bots = 3 });
        Assert.NotEqual(new RoomGameplay { Bots = 2 }, new RoomGameplay { Bots = 2, BotDifficulty = BotDifficulty.Hard });
        Assert.Equal(new RoomGameplay { Bots = 2, BotDifficulty = BotDifficulty.Easy }, new RoomGameplay { Bots = 2, BotDifficulty = BotDifficulty.Easy });
    }

    [Fact]
    public void ToMap_ItsBotKeysAreNotToggles()
        => Assert.Empty(RoomGameplay.FromMap(new RoomGameplay { Bots = 2 }.ToMap()).Toggles);
}
