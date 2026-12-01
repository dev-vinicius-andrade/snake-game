using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class VaultRulesTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private const double Width = 1000;
    private const double Height = 500;

    private static VaultOptions Vault(Func<VaultOptions, VaultOptions>? change = null)
    {
        var vault = new VaultOptions
        {
            MinIntervalSeconds = 100, MaxIntervalSeconds = 200, LifetimeSeconds = 60, HitPoints = 30, Size = 60, MinPlayers = 2, PotMass = 120
        };
        return change?.Invoke(vault) ?? vault;
    }

    private static WorldEventRules Rules(VaultOptions? vault = null, double random = 0)
        => new(new WorldEventOptions { Vault = vault ?? Vault() }, () => random);

    private static VaultStep Step(WorldEventRules rules, VaultState state, double seconds, int players = 3)
        => rules.VaultStep(state, Start.AddSeconds(seconds), Width, Height, players);

    private static VaultState Waiting(double spawnAtSeconds = 100) => new(Start.AddSeconds(spawnAtSeconds), null, 0, 0);

    private static VaultState Active(double expiresAt = 60) => new(null, Start.AddSeconds(expiresAt), 500, 250);

    [Fact]
    public void Defaults_AreOn_AndFitTheSmallestRoom()
    {
        var vault = new VaultOptions();

        Assert.True(vault.Enabled);
        Assert.Equal((180, 420, 90), (vault.MinIntervalSeconds, vault.MaxIntervalSeconds, vault.LifetimeSeconds));
        Assert.Equal((40, 60, 160L, 15, 2), (vault.HitPoints, vault.Size, vault.PotMass, vault.FoodsCredit, vault.MinPlayers));
        Assert.Null(vault.GrantsPerk);
        Assert.Empty(vault.RewardIds);
        Assert.True(RoomSizeRules.Holds(2280, 1320, vault.Size));
    }

    [Fact]
    public void VaultStep_FirstLook_SchedulesTheFirstOneWithinTheInterval()
    {
        var step = Step(Rules(random: 0.5), VaultState.None, 0);

        Assert.Equal(VaultAction.None, step.Action);
        Assert.Equal(Start.AddSeconds(150), step.State.NextSpawnAt);
        Assert.False(step.State.IsActive);
    }

    [Fact]
    public void VaultStep_BeforeItIsDue_DoesNothing()
    {
        var state = Waiting();

        var step = Step(Rules(), state, 99);

        Assert.Equal(VaultAction.None, step.Action);
        Assert.Same(state, step.State);
    }

    [Fact]
    public void VaultStep_TooFewPlayers_WaitsWithoutSpawning()
    {
        var state = Waiting();

        var step = Step(Rules(), state, 500, players: 1);

        Assert.Equal(VaultAction.None, step.Action);
        Assert.Same(state, step.State);
    }

    [Fact]
    public void VaultStep_WhenDue_SpawnsInsideTheRoomForItsLifetime()
    {
        var step = Step(Rules(random: 0.5), Waiting(), 100);

        Assert.Equal(VaultAction.Spawn, step.Action);
        Assert.True(step.State.IsActive);
        Assert.Equal(Start.AddSeconds(160), step.State.ExpiresAt);
        Assert.Equal((500.0, 250.0), (step.State.X, step.State.Y));
        Assert.Null(step.State.NextSpawnAt);
    }

    [Fact]
    public void VaultStep_SpawnsAwayFromTheEdges_WholeAndWithHalfItsSizeOfFloorAroundIt()
    {
        var corner = Step(Rules(random: 0), Waiting(), 100).State;
        var far = Step(Rules(random: 1), Waiting(), 100).State;

        // Its middle is a whole size from every edge: its square ends half a size before the edge, so it never wraps.
        Assert.Equal((60.0, 60.0), (corner.X, corner.Y));
        Assert.Equal((940.0, 440.0), (far.X, far.Y));
    }

    [Fact]
    public void VaultStep_InARoomJustTwiceItsSize_StandsInTheMiddle()
    {
        var rules = Rules(Vault(vault => vault with { Size = 250 }), random: 0.9);

        var state = rules.VaultStep(Waiting(), Start.AddSeconds(100), Width, Height, 3).State;

        Assert.Equal(250.0, state.Y);
    }

    [Fact]
    public void VaultStep_WhileItStands_DoesNothing()
    {
        var state = Active(expiresAt: 60);

        var step = Step(Rules(), state, 59.9);

        Assert.Equal(VaultAction.None, step.Action);
        Assert.Same(state, step.State);
    }

    [Fact]
    public void VaultStep_WhenItsTimeIsUp_ExpiresAndTheNextIsScheduled()
    {
        var step = Step(Rules(random: 0), Active(expiresAt: 60), 60);

        Assert.Equal(VaultAction.Expire, step.Action);
        Assert.False(step.State.IsActive);
        Assert.Equal(Start.AddSeconds(160), step.State.NextSpawnAt);
    }

    [Fact]
    public void VaultStep_StaysWhenPlayersLeave_ItIsTheRoomThatForgetsIt()
    {
        var state = Active();

        Assert.Same(state, Step(Rules(), state, 10, players: 0).State);
    }

    [Fact]
    public void VaultOpened_SchedulesTheNextFromNow()
    {
        var state = Rules(random: 1).VaultOpened(Start.AddSeconds(30));

        Assert.False(state.IsActive);
        Assert.Equal(Start.AddSeconds(230), state.NextSpawnAt);
    }

    [Fact]
    public void VaultStep_SwitchedOff_ForgetsItAndDoesNothing()
    {
        var off = Rules(Vault(vault => vault with { Enabled = false }));

        var step = Step(off, Active(), 30);

        Assert.Equal(VaultAction.None, step.Action);
        Assert.Same(VaultState.None, step.State);
    }

    [Fact]
    public void VaultStep_AllEventsOff_ForgetsItAndDoesNothing()
    {
        var rules = new WorldEventRules(new WorldEventOptions { Enabled = false, Vault = Vault() });

        Assert.Same(VaultState.None, Step(rules, Active(), 30).State);
    }

    [Fact]
    public void VaultIsHit_IsTheSquareTestOfTheTurret()
    {
        Assert.True(WorldEventRules.VaultIsHit(500, 250, 60, new Point(537.5, 250), 15));
        Assert.False(WorldEventRules.VaultIsHit(500, 250, 60, new Point(538, 250), 15));
    }

    [Theory]
    [InlineData(0, 10, 60, 30, 60, 2, 100, 10)]
    [InlineData(10, 5, 60, 30, 60, 2, 100, 10)]
    [InlineData(5, 10, 9, 30, 60, 2, 100, 10)]
    [InlineData(5, 10, 3601, 30, 60, 2, 100, 10)]
    [InlineData(5, 10, 60, 0, 60, 2, 100, 10)]
    [InlineData(5, 10, 60, 10001, 60, 2, 100, 10)]
    [InlineData(5, 10, 60, 30, 19, 2, 100, 10)]
    [InlineData(5, 10, 60, 30, 301, 2, 100, 10)]
    [InlineData(5, 10, 60, 30, 60, 0, 100, 10)]
    [InlineData(5, 10, 60, 30, 60, 2, -1, 10)]
    [InlineData(5, 10, 60, 30, 60, 2, 10001, 10)]
    [InlineData(5, 10, 60, 30, 60, 2, 100, -1)]
    [InlineData(5, 10, 60, 30, 60, 2, 100, 1001)]
    public void Constructor_VaultOutOfRange_IsRefused(int min, int max, int lifetime, int hitPoints, int size, int minPlayers, long pot, int credit)
    {
        var vault = Vault(options => options with
        {
            MinIntervalSeconds = min, MaxIntervalSeconds = max, LifetimeSeconds = lifetime, HitPoints = hitPoints, Size = size,
            MinPlayers = minPlayers, PotMass = pot, FoodsCredit = credit
        });

        Assert.Throws<ArgumentOutOfRangeException>(() => new WorldEventRules(new WorldEventOptions { Vault = vault }));
    }

    [Fact]
    public void Constructor_TheLimitsThemselves_AreAccepted()
    {
        var low = Vault(options => options with { LifetimeSeconds = 10, HitPoints = 1, Size = 20, PotMass = 0, FoodsCredit = 0 });
        var high = Vault(options => options with { LifetimeSeconds = 3600, HitPoints = 10000, Size = 300, PotMass = 10000, FoodsCredit = 1000 });

        _ = new WorldEventRules(new WorldEventOptions { Vault = low });
        _ = new WorldEventRules(new WorldEventOptions { Vault = high });
    }

    [Fact]
    public void Constructor_ABlankRoom_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => new WorldEventRules(new WorldEventOptions { Vault = Vault(vault => vault with { ExcludedRooms = [" "] }) }));
    }

    [Fact]
    public void Constructor_NoVault_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => new WorldEventRules(new WorldEventOptions { Vault = null! }));
    }
}
