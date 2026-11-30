using Domain.Game.Entities;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Domain.Game.Tests;

public sealed class OpenBotsTests
{
    [Fact]
    public void NameFor_IsTheNameOfThePoolWithThePrefixInFront()
        => Assert.Equal("BOT_luca_07", OpenBots.NameFor("luca_07"));

    [Theory]
    [InlineData("BOT_luca", true)]
    [InlineData("bot_luca", true)]
    [InlineData("  Bot_x", true)]
    [InlineData("BOT_", true)]
    [InlineData("BOTluca", false)]
    [InlineData("ROBOT_luca", false)]
    [InlineData("luca", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void HasName_ANameThatStartsWithThePrefix_WhateverItsCase(string? name, bool expected)
        => Assert.Equal(expected, OpenBots.HasName(name));

    [Theory]
    [InlineData("ana", "ana")]
    [InlineData("BOT_ana", "ana")]
    [InlineData("bot_ana", "ana")]
    [InlineData("BOT_BOT_ana", "ana")]
    [InlineData(" Bot_ bot_ana ", "ana")]
    [InlineData("BOT_", "player")]
    [InlineData("ROBOT_ana", "ROBOT_ana")]
    public void PersonName_APersonNeverPlaysUnderTheNameOfAnOpenBot(string nickname, string expected)
        => Assert.Equal(expected, OpenBots.PersonName(nickname));

    [Fact]
    public void PersonName_NoNicknameAtAll_IsLeftAsItIs()
        => Assert.Equal(string.Empty, OpenBots.PersonName(string.Empty));

    [Fact]
    public void IsOpenBot_ABotUnderAnOpenName_IsOne()
    {
        Assert.True(OpenBots.IsOpenBot(new Player(Guid.NewGuid(), "BOT_luca") { Id = BotIdentity.NewId() }));
        Assert.False(OpenBots.IsOpenBot(new Player(Guid.NewGuid(), "luca") { Id = BotIdentity.NewId() }));
        Assert.False(OpenBots.IsOpenBot(new Player(Guid.NewGuid(), "BOT_luca") { Id = "a-connection" }));
    }

    [Theory]
    [InlineData(true, 3, 3)]
    [InlineData(false, 3, 0)]
    [InlineData(true, 0, 0)]
    public void Asked_OnlyAPrivateRoomHasTheBotsItsHostAskedFor(bool isPrivate, int bots, int expected)
    {
        var room = Substitute.For<IRoom>();
        room.IsPrivate.Returns(isPrivate);
        room.Gameplay.Returns(new RoomGameplay { Bots = bots });

        Assert.Equal(expected, OpenBots.Asked(room));
    }

    [Fact]
    public void Asked_ARoomWithoutGameplay_HasNone()
    {
        var room = Substitute.For<IRoom>();
        room.IsPrivate.Returns(true);
        room.Gameplay.Returns((RoomGameplay)null!);

        Assert.Equal(0, OpenBots.Asked(room));
    }

    [Theory]
    [InlineData(3, 1, 8, 3)]
    [InlineData(3, 6, 8, 2)]
    [InlineData(3, 8, 8, 0)]
    [InlineData(9, 1, 8, 7)]
    [InlineData(9, 0, 8, 7)]
    [InlineData(3, 1, 0, 3)]
    [InlineData(0, 1, 8, 0)]
    public void Wanted_AsManyAsAsked_ButTheRoomNeverHoldsMoreSnakesThanItsCapacity(int asked, int people, int capacity, int expected)
        => Assert.Equal(expected, OpenBots.Wanted(asked, people, capacity));
}
