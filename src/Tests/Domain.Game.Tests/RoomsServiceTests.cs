using Domain.Game.Rules;
using Domain.Game.Services;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Exceptions;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Domain.Game.Tests;

public sealed class RoomsServiceTests
{
    private const int MaxPlayersPerRoom = 4;
    private readonly PlayerRoomService _playerRooms;
    private readonly RoomsService _rooms;

    public RoomsServiceTests()
    {
        var configuration = Options.Create(new ServerConfiguration
        {
            RoomsConfiguration = new RoomsConfiguration { MaxRooms = 3, MaxPlayersPerRoom = MaxPlayersPerRoom },
        });
        _playerRooms = new PlayerRoomService(configuration, Substitute.For<IManagementApiService>(), Substitute.For<ITrackableIdGeneratorService>());
        _rooms = new RoomsService(configuration, new(), _playerRooms);
    }

    private void Fill(IRoom room, int players)
    {
        for (var i = 0; i < players; i++) _playerRooms.ConnectPlayer(Substitute.For<IPlayer>(), room);
    }

    [Fact]
    public void CreateRoom_WithoutOptions_IsPublicWithDefaults()
    {
        var room = _rooms.CreateRoom();

        Assert.False(room.IsPrivate);
        Assert.Null(room.Code);
        Assert.Equal(0, room.MaxPlayers);
    }

    [Fact]
    public void CreateRoom_WithoutGameplay_InheritsTheDefault()
    {
        Assert.True(_rooms.CreateRoom().Gameplay.IsDefault);
    }

    [Fact]
    public void CreateRoom_KeepsTheGameplayTheHostPicked()
    {
        var picked = new RoomGameplay { Turret = FeaturePreset.Off, Lightning = FeaturePreset.Wild };

        var room = _rooms.CreateRoom(new RoomOptions { IsPrivate = true, Gameplay = picked });

        Assert.Equal(picked, room.Gameplay);
    }

    [Fact]
    public void CreateRoom_StampsTheCreationTime()
    {
        var before = DateTimeOffset.UtcNow;

        var room = _rooms.CreateRoom();

        Assert.InRange(room.CreatedAt, before, DateTimeOffset.UtcNow);
    }

    [Fact]
    public void CreateRoom_WithOptions_KeepsTheseOptions()
    {
        var room = _rooms.CreateRoom(new RoomOptions { Name = "Friends", Code = "ABC234", IsPrivate = true, MaxPlayers = 3 });

        Assert.Equal("Friends", room.Name);
        Assert.Equal("ABC234", room.Code);
        Assert.True(room.IsPrivate);
        Assert.Equal(3, room.MaxPlayers);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(MaxPlayersPerRoom, MaxPlayersPerRoom)]
    [InlineData(99, MaxPlayersPerRoom)]
    public void CreateRoom_LimitsTheHostMaxPlayersToWhatTheServerAllows(int requested, int expected)
    {
        var room = _rooms.CreateRoom(new RoomOptions { MaxPlayers = requested });

        Assert.Equal(expected, room.MaxPlayers);
    }

    [Fact]
    public void CreateRoom_CodeAlreadyUsed_Throws()
    {
        _rooms.CreateRoom(new RoomOptions { Code = "ABC234" });

        Assert.Throws<UnableToCreateRoomException>(() => _rooms.CreateRoom(new RoomOptions { Code = "abc234" }));
    }

    [Fact]
    public void GetRoomByCode_IgnoresCase()
    {
        var room = _rooms.CreateRoom(new RoomOptions { Code = "ABC234", IsPrivate = true });

        Assert.Same(room, _rooms.GetRoomByCode("abc234"));
    }

    [Fact]
    public void GetRoomByCode_UnknownCode_ReturnsNull()
    {
        Assert.Null(_rooms.GetRoomByCode("NOPE22"));
    }

    [Fact]
    public void GetAvailableRooms_LeavesPrivateRoomsOut()
    {
        var open = _rooms.CreateRoom();
        _rooms.CreateRoom(new RoomOptions { IsPrivate = true, Code = "ABC234" });

        Assert.Equal([open], _rooms.GetAvailableRooms());
    }

    [Fact]
    public void GetAvailableRooms_LeavesFullRoomsOut()
    {
        var full = _rooms.CreateRoom();
        var free = _rooms.CreateRoom();
        Fill(full, MaxPlayersPerRoom);

        Assert.Equal([free], _rooms.GetAvailableRooms());
    }

    [Fact]
    public void TryGetRoom_UnknownRoom_ReturnsNullInsteadOfThrowing()
    {
        Assert.Null(_rooms.TryGetRoom(Guid.NewGuid()));
    }

    [Fact]
    public void TryGetRoom_KnownRoom_ReturnsIt()
    {
        var room = _rooms.CreateRoom();

        Assert.Same(room, _rooms.TryGetRoom(room.Guid));
    }
}

public sealed class PlayerRoomCapacityTests
{
    [Fact]
    public void RemoveRoom_ForgetsItsPlayers()
    {
        var (players, rooms) = Create();
        var room = rooms.CreateRoom();
        players.ConnectPlayer(Substitute.For<IPlayer>(), room);

        players.RemoveRoom(room.Guid);

        Assert.DoesNotContain(room.Guid, players.GetRoomsPlayers().Keys);
        Assert.Equal(0, players.CountPlayers(room));
    }

    [Fact]
    public void RemoveRoom_UnknownRoom_DoesNothing()
    {
        var (players, _) = Create();

        players.RemoveRoom(Guid.NewGuid());
    }

    [Theory]
    [InlineData(4, 2, 2)]
    [InlineData(4, 9, 3)]
    [InlineData(0, 9, 3)]
    [InlineData(2, 5, 1)]
    public void CreateRoom_APrivateRoom_KeepsTheBotsItsHostAskedFor_LeavingThePlaceOfTheHost(int maxPlayers, int asked, int expected)
    {
        var (_, rooms) = Create();
        var room = rooms.CreateRoom(new RoomOptions
        {
            IsPrivate = true, MaxPlayers = maxPlayers, Gameplay = new RoomGameplay { Bots = asked, BotDifficulty = BotDifficulty.Hard }
        });

        Assert.Equal(expected, room.Gameplay.Bots);
        Assert.Equal(BotDifficulty.Hard, room.Gameplay.BotDifficulty);
    }

    [Fact]
    public void CreateRoom_APublicRoom_HasNoBotsAskedFor()
    {
        var (_, rooms) = Create();
        var room = rooms.CreateRoom(new RoomOptions { Gameplay = new RoomGameplay { Bots = 3, Turret = FeaturePreset.Off } });

        Assert.Equal(0, room.Gameplay.Bots);
        Assert.Equal(FeaturePreset.Off, room.Gameplay.Turret);
    }

    [Fact]
    public void CreateRoom_APublicRoom_HasTheFullMapAsConfigured()
    {
        var (_, rooms) = Create(30, 5760, 3240);

        var room = rooms.CreateRoom();

        Assert.Equal((5760, 3240), (room.Width, room.Height));
    }

    [Theory]
    [InlineData(2, 2280, 1320)]
    [InlineData(8, 3000, 1680)]
    [InlineData(16, 4200, 2400)]
    [InlineData(30, 5760, 3240)]
    [InlineData(0, 5760, 3240)]
    [InlineData(64, 5760, 3240)]
    public void CreateRoom_APrivateRoom_HasAMapForAsManyPeopleAsItTakes(int maxPlayers, int width, int height)
    {
        var (_, rooms) = Create(30, 5760, 3240);

        var room = rooms.CreateRoom(new RoomOptions { IsPrivate = true, MaxPlayers = maxPlayers });

        Assert.Equal((width, height), (room.Width, room.Height));
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(30, 4)]
    public void CreateRoom_ASurvivalRoom_IsForOneTo4People_OnTheSmallMap(int maxPlayers, int expected)
    {
        var (_, rooms) = Create(30, 5760, 3240);

        var room = rooms.CreateRoom(new RoomOptions { IsPrivate = true, MaxPlayers = maxPlayers, Gameplay = new RoomGameplay { Mode = GameMode.Survival, Bots = 3 } });

        Assert.Equal(expected, room.MaxPlayers);
        Assert.Equal((2280, 1320), (room.Width, room.Height));
        Assert.True(room.Gameplay.IsSurvival);
        Assert.Equal(0, room.Gameplay.Bots);
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(5, 5)]
    [InlineData(30, 6)]
    public void CreateRoom_ASurvivalRoom_TakesAsManyPeopleAsTheSettingSays(int maxPlayers, int expected)
    {
        // survival.maxPlayers at 6 instead of 4: a run takes up to 6, and a room made without a number takes 6.
        var rooms = WithSurvival(new LiveSettings<SurvivalOptions>(new SurvivalOptions { MaxPlayers = 6 }));

        var room = rooms.CreateRoom(new RoomOptions { IsPrivate = true, MaxPlayers = maxPlayers, Gameplay = new RoomGameplay { Mode = GameMode.Survival } });

        Assert.Equal(expected, room.MaxPlayers);
    }

    [Fact]
    public void CreateRoom_TheMostPeopleOfASurvivalRun_ChangedLive_CountsFromTheNextRoom()
    {
        var survival = new LiveSettings<SurvivalOptions>(new SurvivalOptions());
        var rooms = WithSurvival(survival);
        RoomOptions Survival() => new() { IsPrivate = true, Gameplay = new RoomGameplay { Mode = GameMode.Survival } };
        var before = rooms.CreateRoom(Survival());
        Assert.Equal(4, before.MaxPlayers);

        survival.Reconfigure(new SurvivalOptions { MaxPlayers = 2 });

        Assert.Equal(2, rooms.CreateRoom(Survival()).MaxPlayers);
        Assert.Equal(4, before.MaxPlayers);
    }

    [Fact]
    public void CreateRoom_TheMapOfARoom_DoesNotChangeWithThePeopleInIt()
    {
        var (players, rooms) = Create(30, 5760, 3240);
        var room = rooms.CreateRoom(new RoomOptions { IsPrivate = true, MaxPlayers = 4 });

        foreach (var _ in Enumerable.Range(0, 4)) players.ConnectPlayer(Substitute.For<IPlayer>(), room);

        Assert.Equal((2280, 1320), (room.Width, room.Height));
    }

    [Fact]
    public void CreateRoom_WithoutASizeConfigured_ScalesTheDefaultMap()
    {
        var (_, rooms) = Create(30);

        var full = rooms.CreateRoom();
        var small = rooms.CreateRoom(new RoomOptions { IsPrivate = true, MaxPlayers = 2 });

        Assert.Equal((1920, 1080), (full.Width, full.Height));
        Assert.Equal((720, 480), (small.Width, small.Height));
    }

    /// <summary>Rooms for up to 30 people with the survival rules <paramref name="survival"/>.</summary>
    private static RoomsService WithSurvival(LiveSettings<SurvivalOptions> survival)
    {
        var configuration = Options.Create(new ServerConfiguration
        {
            RoomsConfiguration = new RoomsConfiguration { MaxRooms = 3, MaxPlayersPerRoom = 30, Width = 5760, Height = 3240 },
        });
        var players = new PlayerRoomService(configuration, Substitute.For<IManagementApiService>(), Substitute.For<ITrackableIdGeneratorService>());
        return new RoomsService(configuration, new(), players, survival: survival);
    }

    private static (PlayerRoomService players, RoomsService rooms) Create(int maxPlayersPerRoom = 4, int? width = null, int? height = null)
    {
        var configuration = Options.Create(new ServerConfiguration
        {
            RoomsConfiguration = new RoomsConfiguration { MaxRooms = 3, MaxPlayersPerRoom = maxPlayersPerRoom, Width = width, Height = height },
        });
        var players = new PlayerRoomService(configuration, Substitute.For<IManagementApiService>(), Substitute.For<ITrackableIdGeneratorService>());
        return (players, new RoomsService(configuration, new(), players));
    }

    private static IPlayer Bot()
    {
        var bot = Substitute.For<IPlayer>();
        bot.Id.Returns(Domain.Game.Rules.BotIdentity.NewId());
        return bot;
    }

    [Fact]
    public void ConnectPlayer_BotsTakeNoPlace_ARoomFullOfThemStillLetsPeopleIn()
    {
        var (players, rooms) = Create();
        var room = rooms.CreateRoom(new RoomOptions { MaxPlayers = 2 });
        foreach (var _ in Enumerable.Range(0, 5)) Assert.True(players.ConnectPlayer(Bot(), room));

        var results = Enumerable.Range(0, 3).Select(_ => players.ConnectPlayer(Substitute.For<IPlayer>(), room)).ToArray();

        Assert.Equal([true, true, false], results);
    }

    [Fact]
    public void ConnectPlayer_ARoomFullOfPeople_StillTakesABot()
    {
        var (players, rooms) = Create();
        var room = rooms.CreateRoom(new RoomOptions { MaxPlayers = 1 });
        players.ConnectPlayer(Substitute.For<IPlayer>(), room);

        Assert.True(players.ConnectPlayer(Bot(), room));
    }

    [Fact]
    public void CountPlayers_CountsPeopleOnly()
    {
        var (players, rooms) = Create();
        var room = rooms.CreateRoom();
        players.ConnectPlayer(Substitute.For<IPlayer>(), room);
        players.ConnectPlayer(Bot(), room);
        players.ConnectPlayer(Bot(), room);

        Assert.Equal(1, players.CountPlayers(room));
        Assert.False(players.IsRoomFull(room));
        Assert.Equal(3, players.GetRoomsPlayers()[room.Guid].Count);
    }

    [Fact]
    public void ConnectPlayer_RoomWithHostLimit_StopsAtTheHostLimit()
    {
        var (players, rooms) = Create();
        var room = rooms.CreateRoom(new RoomOptions { MaxPlayers = 2 });

        var results = Enumerable.Range(0, 3).Select(_ => players.ConnectPlayer(Substitute.For<IPlayer>(), room)).ToArray();

        Assert.Equal([true, true, false], results);
        Assert.True(players.IsRoomFull(room));
    }

    [Fact]
    public void ConnectPlayer_RoomWithoutHostLimit_UsesTheServerLimit()
    {
        var (players, rooms) = Create(maxPlayersPerRoom: 2);
        var room = rooms.CreateRoom();

        var results = Enumerable.Range(0, 3).Select(_ => players.ConnectPlayer(Substitute.For<IPlayer>(), room)).ToArray();

        Assert.Equal([true, true, false], results);
    }
}
