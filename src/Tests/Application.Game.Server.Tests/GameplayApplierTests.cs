using System.Text.Json;
using Application.Game.Server.Services;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Application.Game.Server.Tests;

public sealed class GameplayApplierTests
{
    private readonly PerkRules _perks = new(new PerkOptions());
    private readonly PrizeRules _prize = new(new PrizeOptions());
    private readonly RoomLifetimeSettings _lifetime = new();
    private readonly WorldEventRules _worldEvents = new(new WorldEventOptions());
    private readonly GameplayApplier _applier;

    public GameplayApplierTests()
    {
        _applier = new GameplayApplier(_perks, _prize, _lifetime, _worldEvents);
    }

    [Fact]
    public void Apply_PutsThePerkSideNumbersTheEventsFixedPartsAndTheSkillTreeOnTheRules()
    {
        var skillTree = new LiveSettings<SkillTreeSettings>(SkillTreeSettings.Defaults);
        var applier = new GameplayApplier(_perks, _prize, _lifetime, _worldEvents, skillTree: skillTree);
        var config = GameSettings.Apply(Config(), [
            new SettingChange("perkTuning.magnetPullPerTick", 9), new SettingChange("worldEventTuning.turretWarmUpSeconds", 5),
            new SettingChange("skillTree.pointsPerLevel", 2)]);

        Assert.True(applier.Apply(Document("r9", config)));

        Assert.Equal(9, _perks.Tuning.MagnetPullPerTick);
        Assert.Equal(5, _worldEvents.Tuning.TurretWarmUpSeconds);
        Assert.Equal(2, skillTree.Current.PointsPerLevel);
        Assert.Equal("a", Assert.Single(_perks.Options.Perks).Id);
    }

    private static string Document(string revision, GameplayConfig config)
        => JsonSerializer.Serialize(new GameplayDocument(revision, config), GameplayConfig.Json);

    private static GameplayConfig Config(long prizeValue = 77, int foods = 3) => new()
    {
        Perks = new PerkOptions { Perks = [new() { Id = "a", Name = "A", FoodsRequired = foods, Effect = PerkEffect.Magnet, Amount = 90 }] },
        Prize = new PrizeOptions { Value = prizeValue }
    };

    [Fact]
    public void Apply_SwitchesThePerkAndPrizeRules()
    {
        var applied = _applier.Apply(Document("r1", Config()));

        Assert.True(applied);
        Assert.Equal(77, _prize.Options.Value);
        Assert.Equal(90, _perks.EffectsFor(3).MagnetRadius);
        Assert.Equal("r1", _applier.Revision);
    }

    [Fact]
    public void Apply_APrizeKeepsTheCatalogRewardsItPicked_SoARoomCanSwitchOneOff()
    {
        var config = Config() with
        {
            Rewards = [new() { Id = "life", Name = "Life", Reward = new() { ExtraLives = 1 } }, new() { Id = "mass", Name = "Mass", Reward = new() { BonusMass = 30 } }],
            Prize = new PrizeOptions { Prizes = [new() { Id = "gift", Name = "Gift", RewardIds = ["life", "mass"] }] }
        };

        _applier.Apply(Document("r1", config));

        var prize = _prize.Definitions.Single();
        Assert.Equal(2, prize.PickedRewards.Count);
        Assert.Equal((1, 30L), (prize.Reward.ExtraLives, prize.Reward.BonusMass));
    }

    [Fact]
    public void Apply_TheSameRevisionAgain_ChangesNothing()
    {
        _applier.Apply(Document("r1", Config(prizeValue: 77)));

        var applied = _applier.Apply(Document("r1", Config(prizeValue: 5)));

        Assert.False(applied);
        Assert.Equal(77, _prize.Options.Value);
    }

    [Fact]
    public void Apply_ANewRevisionReplacesTheOldOne()
    {
        _applier.Apply(Document("r1", Config(prizeValue: 77)));

        Assert.True(_applier.Apply(Document("r2", Config(prizeValue: 5))));

        Assert.Equal(5, _prize.Options.Value);
        Assert.Equal("r2", _applier.Revision);
    }

    [Fact]
    public void Apply_ValuesThatCannotWork_AreRefusedAndTheRulesStay()
    {
        _applier.Apply(Document("r1", Config(prizeValue: 77)));

        var applied = _applier.Apply(Document("r2", Config(foods: -1)));

        Assert.False(applied);
        Assert.Equal(77, _prize.Options.Value);
        Assert.Equal("r1", _applier.Revision);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    public void Apply_SomethingThatIsNotADocument_ChangesNothing(string? json)
    {
        Assert.False(_applier.Apply(json));
        Assert.Null(_applier.Revision);
    }

    [Fact]
    public void Apply_ARefusedRevision_IsNotCheckedAgain_UntilANewOneComes()
    {
        Assert.False(_applier.Apply(Document("r2", Config(foods: -1))));

        // A revision's config never changes: the one refused is not looked at again (the document here would hold up, to show it is not checked).
        Assert.False(_applier.Apply(Document("r2", Config(prizeValue: 5))));
        Assert.NotEqual(5, _prize.Options.Value);
        Assert.Null(_applier.Revision);

        Assert.True(_applier.Apply(Document("r3", Config(prizeValue: 6))));
        Assert.Equal(6, _prize.Options.Value);
        Assert.Equal("r3", _applier.Revision);
    }

    [Fact]
    public void Apply_ARefusedRevisionAfterAnApplied_KeepsTheAppliedOne_AndIsNotCheckedAgain()
    {
        Assert.True(_applier.Apply(Document("r1", Config(prizeValue: 7))));

        Assert.False(_applier.Apply(Document("r2", Config(foods: -1))));
        Assert.False(_applier.Apply(Document("r2", Config(prizeValue: 5))));

        Assert.Equal(7, _prize.Options.Value);
        Assert.Equal("r1", _applier.Revision);
    }

    [Fact]
    public void Apply_SwitchesTheRoomLifetimeToo()
    {
        var config = Config() with { Rooms = new RoomLifetimeOptions { EmptyPrivateRoomMinutes = 4, MaxPrivateRoomMinutes = 120 } };

        _applier.Apply(Document("r1", config));

        Assert.Equal(TimeSpan.FromMinutes(4), _lifetime.EmptyFor);
        Assert.Equal(TimeSpan.FromMinutes(120), _lifetime.MaxAge);
    }

    [Fact]
    public void Apply_RoomLifetimeThatCannotWorkRefusesTheWholeConfig()
    {
        _applier.Apply(Document("r1", Config(prizeValue: 77)));

        var applied = _applier.Apply(Document("r2", Config(prizeValue: 5) with { Rooms = new RoomLifetimeOptions { EmptyPrivateRoomMinutes = 0 } }));

        Assert.False(applied);
        Assert.Equal(77, _prize.Options.Value);
    }

    [Fact]
    public void Apply_SwitchesTheWorldEventsToo()
    {
        var config = Config() with { WorldEvents = new WorldEventOptions { Lightning = new LightningOptions { Radius = 150 } } };

        Assert.True(_applier.Apply(Document("r1", config)));

        Assert.Equal(150, _worldEvents.Options.Lightning.Radius);
    }

    [Fact]
    public void Apply_WorldEventsThatCannotWorkRefuseTheWholeConfig()
    {
        _applier.Apply(Document("r1", Config(prizeValue: 77)));
        var bad = Config(prizeValue: 5) with { WorldEvents = new WorldEventOptions { Lightning = new LightningOptions { Radius = 0 } } };

        var applied = _applier.Apply(Document("r2", bad));

        Assert.False(applied);
        Assert.Equal(77, _prize.Options.Value);
        Assert.Equal(90, _worldEvents.Options.Lightning.Radius);
    }

    [Fact]
    public void Apply_SwitchesTheSnakeAndDamageRules_SoAShotCostsTheNewMassAtOnce()
    {
        var snakeRules = new LiveSettings<SnakeRulesOptions>(new SnakeRulesOptions());
        var massDamage = new LiveSettings<MassDamageOptions>(new MassDamageOptions());
        var applier = new GameplayApplier(_perks, _prize, _lifetime, _worldEvents, snakeRules: snakeRules, massDamage: massDamage);
        var shotCost = new ShotCostRules(snakeRules);
        var damage = new MassDamageRules(massDamage);
        var config = GameSettings.Apply(Config(), [new SettingChange("snakeRules.shotCostMass", 4), new SettingChange("massDamage.bodyShare", 0.1)]);

        Assert.True(applier.Apply(Document("r1", config)));

        Assert.Equal(4, shotCost.CostPerShot(100));
        Assert.Equal(10, damage.MassLost(HitPart.Body, 10, 10, 100));
    }

    [Fact]
    public void Apply_ARevisionWithoutTheRules_PutsBackTheDefaults()
    {
        var snakeRules = new LiveSettings<SnakeRulesOptions>(new SnakeRulesOptions { ShotCostMass = 9 });
        var applier = new GameplayApplier(_perks, _prize, _lifetime, _worldEvents, snakeRules: snakeRules);

        applier.Apply(JsonSerializer.Serialize(new { revision = "r1", config = new { prize = new { value = 77 } } }, GameplayConfig.Json));

        Assert.Equal(new SnakeRulesOptions(), snakeRules.Current);
    }

    [Fact]
    public void Apply_RulesThatCannotWorkRefuseTheWholeConfig()
    {
        var snakeRules = new LiveSettings<SnakeRulesOptions>(new SnakeRulesOptions());
        var applier = new GameplayApplier(_perks, _prize, _lifetime, _worldEvents, snakeRules: snakeRules);
        applier.Apply(Document("r1", Config(prizeValue: 77)));

        var applied = applier.Apply(Document("r2", Config(prizeValue: 5) with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 0, ShotCostShare = 0 } }));

        Assert.False(applied);
        Assert.Equal(77, _prize.Options.Value);
        Assert.Equal(1, snakeRules.Current.ShotCostMass);
    }
}
