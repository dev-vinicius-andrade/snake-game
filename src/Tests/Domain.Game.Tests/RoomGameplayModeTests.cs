using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>
/// A room can be a survival room (docs/SURVIVAL_MODE.md): its gameplay says <c>"mode": "survival"</c>. Anything else, or nothing, is the
/// normal game. A survival room never has bot snakes, of either kind.
/// </summary>
public sealed class RoomGameplayModeTests
{
    [Fact]
    public void ANewOne_IsTheNormalGame()
    {
        var gameplay = new RoomGameplay();

        Assert.Equal(GameMode.Normal, gameplay.Mode);
        Assert.False(gameplay.IsSurvival);
    }

    [Fact]
    public void ASurvivalRoom_IsNotTheDefault()
        => Assert.False(new RoomGameplay { Mode = GameMode.Survival }.IsDefault);

    [Fact]
    public void ToMap_WritesTheModeOfASurvivalRoom()
        => Assert.Equal("survival", new RoomGameplay { Mode = GameMode.Survival }.ToMap()[RoomGameplay.ModeKey]);

    [Fact]
    public void ToMap_OfANormalRoom_SaysNothingOfTheMode()
        => Assert.False(new RoomGameplay().ToMap().ContainsKey(RoomGameplay.ModeKey));

    [Theory]
    [InlineData("survival")]
    [InlineData("SURVIVAL")]
    [InlineData(" Survival ")]
    public void FromMap_ReadsTheSurvivalMode_WhateverItsCase(string mode)
        => Assert.True(RoomGameplay.FromMap(new Dictionary<string, string> { ["mode"] = mode }).IsSurvival);

    [Theory]
    [InlineData("")]
    [InlineData("normal")]
    [InlineData("horde")]
    [InlineData("1")]
    public void FromMap_AModeItDoesNotKnow_IsTheNormalGame(string mode)
    {
        var gameplay = RoomGameplay.FromMap(new Dictionary<string, string> { ["mode"] = mode });

        Assert.Equal(GameMode.Normal, gameplay.Mode);
        Assert.True(gameplay.IsDefault);
    }

    [Fact]
    public void FromMap_WithoutAMode_IsTheNormalGame()
        => Assert.Equal(GameMode.Normal, RoomGameplay.FromMap(new Dictionary<string, string> { ["perks"] = "off" }).Mode);

    [Fact]
    public void FromMap_TheKeyIsReadWhateverItsCase()
        => Assert.True(RoomGameplay.FromMap(new Dictionary<string, string> { ["MODE"] = "survival" }).IsSurvival);

    [Fact]
    public void FromMap_ReadsWhatToMapWrote()
    {
        var gameplay = new RoomGameplay { Mode = GameMode.Survival, Perks = FeaturePreset.Off, Skills = 0.5 };

        Assert.Equal(gameplay, RoomGameplay.FromMap(gameplay.ToMap()));
    }

    [Fact]
    public void Equals_TellsASurvivalRoomFromANormalOne()
    {
        Assert.NotEqual(new RoomGameplay(), new RoomGameplay { Mode = GameMode.Survival });
        Assert.Equal(new RoomGameplay { Mode = GameMode.Survival }, new RoomGameplay { Mode = GameMode.Survival });
        Assert.NotEqual(new RoomGameplay().GetHashCode(), new RoomGameplay { Mode = GameMode.Survival }.GetHashCode());
    }

    [Fact]
    public void ASurvivalRoom_RefusesTheBotsAHostAskedFor()
    {
        var gameplay = RoomGameplay.FromMap(new Dictionary<string, string> { ["mode"] = "survival", ["bots"] = "3", ["botDifficulty"] = "hard" });

        Assert.Equal(0, gameplay.Bots);
        Assert.False(gameplay.ToMap().ContainsKey(RoomGameplay.BotsKey));
        Assert.False(gameplay.ToMap().ContainsKey(RoomGameplay.BotDifficultyKey));
    }

    [Fact]
    public void ASurvivalRoom_HasNoBots_EvenWhenTheyAreSetOnIt()
    {
        Assert.Equal(0, new RoomGameplay { Bots = 3, Mode = GameMode.Survival }.Bots);
        Assert.Equal(0, (new RoomGameplay { Bots = 3 } with { Mode = GameMode.Survival }).Bots);
    }

    [Fact]
    public void OpenBots_ASurvivalRoomAsksForNone()
    {
        var room = Substitute.For<IRoom>();
        room.IsPrivate.Returns(true);
        var gameplay = new RoomGameplay { Bots = 3, Mode = GameMode.Survival };
        room.Gameplay.Returns(gameplay);

        Assert.Equal(0, OpenBots.Asked(room));
    }

    [Fact]
    public void TheModeTravelsToTheGameServers_WithTheRequestToMakeTheRoom()
    {
        var payload = new Library.Commons.Game.Domain.Entities.Eventbus.Payloads.RoomCreatePayload
        {
            RequesterId = "host", Code = "ABCDEF", Gameplay = new RoomGameplay { Mode = GameMode.Survival, Perks = FeaturePreset.Off }
        };

        var read = System.Text.Json.JsonSerializer.Deserialize<Library.Commons.Game.Domain.Entities.Eventbus.Payloads.RoomCreatePayload>(
            System.Text.Json.JsonSerializer.Serialize(payload))!;

        Assert.Equal(payload.Gameplay, read.Gameplay);
        Assert.True(read.Gameplay!.IsSurvival);
    }

    [Fact]
    public void ItsModeKey_IsNoToggle()
        => Assert.Empty(RoomGameplay.FromMap(new RoomGameplay { Mode = GameMode.Survival }.ToMap()).Toggles);
}
