using Library.Commons.Game.Domain.Entities;
using Domain.Game.Entities;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Domain.Game.Tests;

public sealed class VaultRunnerTests
{
    private sealed class FakeTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly FakeTime _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly IRoom _room = Substitute.For<IRoom>();
    private readonly GameState _state;

    public VaultRunnerTests()
    {
        _room.Guid.Returns(Guid.NewGuid());
        _room.Width = 1000;
        _room.Height = 500;
        _state = new GameState(_room);
        AddPlayer("ana");
        AddPlayer("bo");
    }

    private static WorldEventOptions Options(Func<VaultOptions, VaultOptions>? change = null)
    {
        var vault = new VaultOptions
        {
            MinIntervalSeconds = 30, MaxIntervalSeconds = 30, LifetimeSeconds = 60, HitPoints = 20, Size = 60, MinPlayers = 2, PotMass = 120,
            FoodsCredit = 9, GrantsPerk = "twin"
        };
        return new WorldEventOptions { Vault = change?.Invoke(vault) ?? vault };
    }

    private VaultRunner Runner(WorldEventOptions? options = null) => new(new WorldEventRules(options ?? Options(), () => 0.5), _time);

    private void AddPlayer(string name)
    {
        var player = new Player(Guid.NewGuid(), name) { CurrentPosition = new PointAxis { X = 10, Y = 10 } };
        _state.Players.Add(player.Guid, player);
    }

    private void Pass(VaultRunner runner, double seconds)
    {
        _time.Now = _time.Now.AddSeconds(seconds);
        runner.Update(_state);
    }

    /// <summary>Through the first look and the wait: the vault has just appeared.</summary>
    private VaultRunner Appeared(WorldEventOptions? options = null)
    {
        var runner = Runner(options);
        runner.Update(_state);
        Pass(runner, 30);
        return runner;
    }

    [Fact]
    public void Update_BeforeTheFirstInterval_HasNoVault()
    {
        var runner = Runner();
        runner.Update(_state);

        Pass(runner, 29);

        Assert.Null(_state.Vault);
    }

    [Fact]
    public void Update_WhenDue_PutsTheVaultInTheRoomWithWhatTheSettingsSay()
    {
        Appeared();

        var vault = _state.Vault!;
        Assert.Equal((20, 20, 60.0, 120L, 9, "twin"), (vault.Hp, vault.MaxHp, vault.Size, vault.PotMass, vault.FoodsCredit, vault.GrantsPerk));
        Assert.Equal((500.0, 250.0), (vault.X, vault.Y));
        Assert.Equal(_time.Now.AddSeconds(60), vault.EndsAt);
        Assert.NotEqual(Guid.Empty, vault.Id);
        Assert.Empty(vault.Damage);
        Assert.Null(vault.Reward);
    }

    [Fact]
    public void Update_TheVaultCarriesTheRewardOfTheSettings()
    {
        var reward = new PerkReward { PowerUpEffect = "Invulnerable", PowerUpSeconds = 10 };

        Appeared(Options(vault => vault with { Reward = reward }));

        Assert.Equal(reward, _state.Vault!.Reward);
    }

    [Fact]
    public void Update_ABlankPerk_IsNone()
    {
        Appeared(Options(vault => vault with { GrantsPerk = " " }));

        Assert.Null(_state.Vault!.GrantsPerk);
    }

    [Fact]
    public void Update_ARoomUnderTwiceTheSizeOfTheVault_GetsNone_EvenWhenAsked()
    {
        // The room is 500 high: a vault of 300 would need 600.
        var runner = Appeared(Options(vault => vault with { Size = 300 }));

        Assert.Null(_state.Vault);
        Assert.False(runner.Trigger(_state));
    }

    [Fact]
    public void Update_TooFewPlayers_HasNoVault()
    {
        _state.Players.Remove(_state.Players.Keys.First());
        var runner = Runner();
        runner.Update(_state);

        Pass(runner, 100);

        Assert.Null(_state.Vault);
    }

    [Fact]
    public void Update_WhenItsTimeIsUp_TheVaultGoesWithNothingGiven_AndTheNextComesAfterTheInterval()
    {
        var runner = Appeared();
        var foods = _state.Foods.Count;

        Pass(runner, 60);
        Assert.Null(_state.Vault);
        Assert.Equal(foods, _state.Foods.Count);

        Pass(runner, 29);
        Assert.Null(_state.Vault);
        Pass(runner, 1);
        Assert.NotNull(_state.Vault);
    }

    [Fact]
    public void Update_WhenSnakesOpenIt_TheNextComesAfterTheIntervalFromThen()
    {
        var runner = Appeared();
        Pass(runner, 10);

        _state.Vault = null;
        Pass(runner, 0.1);
        Assert.Null(_state.Vault);

        Pass(runner, 29);
        Assert.Null(_state.Vault);
        Pass(runner, 1);
        Assert.NotNull(_state.Vault);
    }

    [Fact]
    public void Update_ARoomWithoutPlayers_LosesItsVault()
    {
        var runner = Appeared();

        foreach (var key in _state.Players.Keys.ToArray()) _state.Players.Remove(key);
        Pass(runner, 0.5);

        Assert.Null(_state.Vault);
    }

    [Fact]
    public void Update_ARoomThatSwitchedTheVaultOff_HasNone()
    {
        _room.Gameplay.Returns(new RoomGameplay().WithToggle("event", "vault", false));
        var runner = Runner();
        runner.Update(_state);

        Pass(runner, 100);

        Assert.Null(_state.Vault);
    }

    [Fact]
    public void Update_ARoomThatPickedTheVaultWild_GetsATougherOneWithABiggerPot()
    {
        _room.Gameplay.Returns(new RoomGameplay { Vault = FeaturePreset.Wild });

        Appeared(Options(vault => vault with { MinIntervalSeconds = 60, MaxIntervalSeconds = 60 }));

        Assert.Equal((30, 180L), (_state.Vault!.Hp, _state.Vault!.PotMass));
    }

    [Fact]
    public void Update_ARoomThatPickedTheVaultOn_HasOneWhereTheAdminSwitchedItOff()
    {
        _room.Gameplay.Returns(new RoomGameplay { Vault = FeaturePreset.Normal });

        Appeared(Options(vault => vault with { Enabled = false }));

        Assert.NotNull(_state.Vault);
    }

    [Fact]
    public void Update_SwitchedOffWhileItStands_TakesItAway()
    {
        var rules = new WorldEventRules(Options(), () => 0.5);
        var runner = new VaultRunner(rules, _time);
        runner.Update(_state);
        Pass(runner, 30);
        Assert.NotNull(_state.Vault);

        rules.Reconfigure(Options(vault => vault with { Enabled = false }));
        Pass(runner, 1);

        Assert.Null(_state.Vault);
    }

    [Fact]
    public void Trigger_PutsTheVaultInTheRoomAtOnce_EvenWithFewerPlayersThanItNeeds()
    {
        _state.Players.Remove(_state.Players.Keys.First());
        var runner = Runner();
        runner.Update(_state);

        Assert.True(runner.Trigger(_state));
        Pass(runner, 0.1);

        Assert.NotNull(_state.Vault);
    }

    [Fact]
    public void Trigger_WhileAVaultStands_IsRefused()
    {
        var runner = Appeared();

        Assert.False(runner.Trigger(_state));
    }

    [Fact]
    public void Trigger_ARoomThatSwitchedTheVaultOff_OrWithNoPlayers_IsRefused()
    {
        _room.Gameplay.Returns(new RoomGameplay { Vault = FeaturePreset.Off });
        Assert.False(Runner().Trigger(_state));

        _room.Gameplay.Returns(new RoomGameplay());
        foreach (var key in _state.Players.Keys.ToArray()) _state.Players.Remove(key);
        Assert.False(Runner().Trigger(_state));
    }

    [Fact]
    public void Trigger_OnlyOnce_TheNextOneWaitsForItsPlayersAgain()
    {
        _state.Players.Remove(_state.Players.Keys.First());
        var runner = Runner();
        runner.Update(_state);
        runner.Trigger(_state);
        Pass(runner, 0.1);
        _state.Vault = null;
        Pass(runner, 0.1);

        Pass(runner, 100);

        Assert.Null(_state.Vault);
    }

    [Fact]
    public void Update_RoomsAreIndependent()
    {
        var other = Substitute.For<IRoom>();
        other.Guid.Returns(Guid.NewGuid());
        other.Width = 1000;
        other.Height = 500;
        var otherState = new GameState(other);
        var runner = Runner();
        runner.Update(_state);
        runner.Update(otherState);

        Pass(runner, 30);
        runner.Update(otherState);

        Assert.NotNull(_state.Vault);
        Assert.Null(otherState.Vault);
    }
}
