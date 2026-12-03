using Library.Commons.Game.Domain.Entities;
using System.Text.Json;
using Application.Manager.Api.Persistence;
using Domain.Game.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Persistence;

public sealed class EfGameplayConfigStoreTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 20, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => _host.Dispose();

    private EfGameplayConfigStore Store(Func<GameplayConfig>? seed = null) => new(_host.Factory, _time, seed);

    private static string Written(GameplayConfig config) => JsonSerializer.Serialize(config, GameplayConfig.Json);

    private static GameplayConfig Custom() => GameplayConfig.Defaults with
    {
        Perks = GameplayConfig.Defaults.Perks with
        {
            ShotSpreadDegrees = 9,
            BurstIntervalMilliseconds = 70,
            KillFoodsCredit = 4,
            ExtraLifeKeepShare = 0.25,
            ExtraLifeProtectSeconds = 7,
            Perks =
            [
                new PerkDefinition
                {
                    Id = "scripted", Name = "Scripted", FoodsRequired = 7, Icon = "mdi-shield", Description = "Does a thing.",
                    Script = "function onTick(ctx) { }",
                    Effects = [new PerkEffectEntry { Effect = PerkEffect.Armor, Amount = 0.2 }, new PerkEffectEntry { Effect = PerkEffect.Magnet, Amount = 40 }],
                    Tiers = [new PerkTier { FoodsRequired = 20, Multiplier = 1.5 }, new PerkTier { FoodsRequired = 40, Multiplier = 2 }, new PerkTier { FoodsRequired = 60, Multiplier = 5, RewardOnly = true }],
                    Rooms = ["lobby", "AB12"], ExcludedRooms = ["quiet"],
                },
                new PerkDefinition
                {
                    Id = "stormproof", Name = "Stormproof", FoodsRequired = 11, CooldownSeconds = 30, DurationSeconds = 4,
                    Effects =
                    [
                        new PerkEffectEntry { Effect = PerkEffect.EventResistance, Amount = 0.5, Target = "zone" },
                        new PerkEffectEntry { Effect = PerkEffect.EventResistance, Amount = 0.2 },
                        new PerkEffectEntry { Effect = PerkEffect.ShieldBurst, Amount = 1 },
                        new PerkEffectEntry { Effect = PerkEffect.ExtraLife, Amount = 2 },
                    ],
                },
                new PerkDefinition { Id = "plain", Name = "Plain", FoodsRequired = 3, Enabled = false, Effects = [new PerkEffectEntry { Effect = PerkEffect.AutoFire, Amount = 1 }] },
            ],
        },
        Prize = new PrizeOptions
        {
            Enabled = false,
            Prizes = [new PrizeDefinition { Id = "gold", Name = "Gold", Value = 55, FoodsCredit = 9, MinPlayers = 3, GrantsPerk = "scripted", Color = "#112233", Rooms = ["lobby"], ExcludedRooms = ["quiet", "other"],
                Reward = new PerkReward { GrantsRandomPerk = true, ExtraLives = 2, TierSurgeMin = 1, TierSurgeMax = 3, TierSurgePerk = "scripted", BonusMass = 90, Mend = true } }],
        },
        Rooms = new RoomLifetimeOptions { EmptyPrivateRoomMinutes = 15, MaxPrivateRoomMinutes = 120 },
        WorldEvents = new WorldEventOptions
        {
            Enabled = false,
            Lightning = new LightningOptions { Enabled = false, MinIntervalSeconds = 50, MaxIntervalSeconds = 70, Radius = 80, TelegraphMilliseconds = 1200, MinStrikes = 3, MaxStrikes = 9, StormSeconds = 5, AimedShare = 0.4, Rooms = ["lobby"] },
            Meteors = new MeteorOptions { MinMeteors = 2, MaxMeteors = 4, RainSeconds = 3, ExcludedRooms = ["quiet"] },
            Turret = new TurretOptions
            {
                HitPoints = 77, Arms = 8, GrantsPerk = "scripted", Rooms = ["boss-room"],
                Reward = new PerkReward { ExtraLives = 1, TierSurgeMin = 2, TierSurgeMax = 2, PowerUpEffect = "ShotSpeed", PowerUpAmount = 0.75, PowerUpSeconds = 25 },
            },
            Zone = new ZoneOptions { FinalRadius = 111, DamageMass = 9, ExcludedRooms = ["quiet"] },
            FruitShower = new FruitShowerOptions
            {
                Enabled = false, MinIntervalSeconds = 11, MaxIntervalSeconds = 22, DurationSeconds = 33, FruitsPerSecond = 4, MinPlayers = 2,
                Rooms = ["lobby", "AB12"], ExcludedRooms = ["quiet"],
            },
            Bounty = new BountyOptions
            {
                Enabled = false, MinIntervalSeconds = 12, MaxIntervalSeconds = 24, DurationSeconds = 36, RewardMass = 4321, FoodsCredit = 17, MinPlayers = 5,
                Reward = new PerkReward { GrantsRandomPerk = true, Mend = true, BonusMass = 12 },
                Rooms = ["arena"], ExcludedRooms = ["quiet", "other"],
            },
            Mines = new MineFieldOptions
            {
                Enabled = false, MinIntervalSeconds = 13, MaxIntervalSeconds = 26, MinMines = 3, MaxMines = 5, Radius = 77, TriggerRadius = 15,
                ArmMilliseconds = 1500, MinPlayers = 4, Rooms = ["mine-room"], ExcludedRooms = ["lobby"],
            },
            SugarRush = new SugarRushOptions
            {
                Enabled = false, MinIntervalSeconds = 14, MaxIntervalSeconds = 28, DurationSeconds = 42, MinPlayers = 6,
                Rooms = ["sweet", "AB12"], ExcludedRooms = ["sour"],
            },
            Maze = new MazeOptions
            {
                Enabled = false, MinIntervalSeconds = 15, MaxIntervalSeconds = 30, DurationSeconds = 77, Columns = 9, Rows = 7, CorridorHeads = 5,
                Twistiness = 33, WallMassLoss = 6, FoodPercent = 40, MinPlayers = 3, PrizeMass = 555, PrizeFoodsCredit = 31, PrizeGrantsPerk = "scripted",
                PrizeColor = "#abcdef", Rooms = ["maze-room", "AB12"], ExcludedRooms = ["lobby"],
                PrizeReward = new PerkReward { ExtraLives = 3, TierSurgeMin = 1, TierSurgeMax = 1 },
            },
            Vault = new VaultOptions
            {
                Enabled = false, MinIntervalSeconds = 16, MaxIntervalSeconds = 32, LifetimeSeconds = 48, HitPoints = 64, Size = 80, MinPlayers = 4,
                PotMass = 2222, FoodsCredit = 19, GrantsPerk = "scripted", Rooms = ["vault-room"], ExcludedRooms = ["lobby", "AB12"],
                Reward = new PerkReward { PowerUpEffect = "Invulnerable", PowerUpSeconds = 12 },
            },
        },
    };

    [Fact]
    public void Current_OnAnEmptyDatabase_SeedsTheDefaults_AndKeepsThemInTables()
    {
        var store = Store();

        var current = store.Current;

        Assert.Equal(Written(GameplayConfig.Defaults), Written(current.Config));
        Assert.False(string.IsNullOrEmpty(current.Revision));
        using var context = _host.Factory.CreateDbContext();
        Assert.Equal(PerkOptions.BuiltIn.Count, context.Perks.Count());
        Assert.Equal(PerkOptions.BuiltIn.Sum(perk => perk.AllEffects().Count), context.PerkEffects.Count());
        Assert.Single(context.GameplaySettings);
        Assert.Single(context.Bosses);
    }

    [Fact]
    public void Update_TheNewFieldsAreReallyInTheTables()
    {
        Store().Update(Custom());

        using var context = _host.Factory.CreateDbContext();
        var settings = context.GameplaySettings.Single();
        Assert.Equal((0.25, 7), (settings.ExtraLifeKeepShare, settings.ExtraLifeProtectSeconds));
        var perk = context.Perks.Single(row => row.Id == "stormproof");
        Assert.Equal((30, 4), (perk.CooldownSeconds, perk.DurationSeconds));
        Assert.Equal(["zone", null], context.PerkEffects.Where(row => row.PerkId == "stormproof").OrderBy(row => row.Position).Take(2).Select(row => row.Target).ToArray());
        // The rewards written inside a prize, the boss, the bounty and the maze are in the catalog now, and each points at its own.
        var gold = context.Rewards.Single(row => row.Id == "prize-gold-reward");
        Assert.Equal((true, 2, 1, 3, "scripted", 90L, true), (gold.GrantsRandomPerk, gold.ExtraLives, gold.TierSurgeMin, gold.TierSurgeMax, gold.TierSurgePerk, gold.BonusMass, gold.Mend));
        Assert.Equal(["prize-gold-reward"], context.PrizeRewards.Where(row => row.PrizeId == "gold").Select(row => row.RewardId).ToArray());
        Assert.Equal(1, context.Rewards.Single(row => row.Id == "turret-reward").ExtraLives);
        Assert.Equal(12L, context.Rewards.Single(row => row.Id == "bounty-reward").BonusMass);
        Assert.Equal(3, context.Rewards.Single(row => row.Id == "maze-reward").ExtraLives);
        Assert.Equal(["bounty", "maze", "turret", "vault"], context.WorldEventRewards.Select(row => row.Event).OrderBy(name => name).ToArray());
    }

    [Fact]
    public void Update_ThePowerUpOfAReward_IsInItsColumns_AndComesBack()
    {
        var config = DefaultRewards.Without(GameplayConfig.Defaults) with
        {
            Rewards = [new RewardDefinition { Id = "rush", Name = "Rush", Reward = new PerkReward { PowerUpEffect = "Magnet", PowerUpAmount = 250, PowerUpSeconds = 40 } }],
            WorldEvents = DefaultRewards.Without(GameplayConfig.Defaults).WorldEvents with { Turret = new TurretOptions { RewardIds = ["rush"] } },
        };

        Store().Update(config);

        using var context = _host.Factory.CreateDbContext();
        var row = context.Rewards.Single();
        Assert.Equal(("Magnet", 250.0, 40), (row.PowerUpEffect, row.PowerUpAmount, row.PowerUpSeconds));
        var turret = Store().Current.Config.WorldEvents.Turret.Reward;
        Assert.Equal(("Magnet", 250.0, 40), (turret.PowerUpEffect, turret.PowerUpAmount, turret.PowerUpSeconds));
    }

    [Fact]
    public void Update_ARewardWithoutAPowerUp_LeavesItsColumnsEmpty()
    {
        Store().Update(DefaultRewards.Without(GameplayConfig.Defaults) with { Rewards = [new RewardDefinition { Id = "life", Name = "Life", Reward = new PerkReward { ExtraLives = 1 } }] });

        using var context = _host.Factory.CreateDbContext();
        var row = context.Rewards.Single();
        Assert.Equal((null, 0.0, 0), (row.PowerUpEffect, row.PowerUpAmount, row.PowerUpSeconds));
        Assert.False(Store().Current.Config.Rewards.Single().Reward.HasPowerUp);
    }

    [Fact]
    public void Update_ARewardLeftOff_IsStoredAsNothing_AndReadsBackAsNothing()
    {
        Store().Update(DefaultRewards.Without(GameplayConfig.Defaults));

        var back = Store().Current.Config;

        Assert.Empty(back.Rewards);
        Assert.True(back.Prize.Prizes.All(prize => prize.Reward.IsEmpty));
        Assert.True(back.WorldEvents.Turret.Reward.IsEmpty);
        Assert.True(back.WorldEvents.Bounty.Reward.IsEmpty);
        Assert.True(back.WorldEvents.Maze.PrizeReward.IsEmpty);
    }

    [Fact]
    public void Update_APrizeAndTheEventsThatPickSeveralRewards_KeepThemInOrder_AndGiveThemAll()
    {
        var config = DefaultRewards.Without(GameplayConfig.Defaults) with
        {
            Rewards =
            [
                new RewardDefinition { Id = "life", Name = "Life", Reward = new PerkReward { ExtraLives = 1 } },
                new RewardDefinition { Id = "mass", Name = "Mass", Reward = new PerkReward { BonusMass = 70 } },
                new RewardDefinition { Id = "spare", Name = "Spare", Reward = new PerkReward { Mend = true } },
            ],
            Prize = new PrizeOptions { Prizes = [new PrizeDefinition { Id = "gift", Name = "Gift", RewardIds = ["mass", "life"] }] },
            WorldEvents = DefaultRewards.Without(GameplayConfig.Defaults).WorldEvents with
            {
                Turret = new TurretOptions { RewardIds = ["life", "mass"] }, Bounty = new BountyOptions { RewardIds = ["spare"] }, Maze = new MazeOptions { RewardIds = ["mass", "spare", "life"] }
            },
        };

        Store().Update(config);
        var back = Store().Current.Config;

        Assert.Equal(["life", "mass", "spare"], back.Rewards.Select(reward => reward.Id));
        Assert.Equal(["mass", "life"], back.Prize.Prizes.Single().RewardIds);
        Assert.Equal((1, 70L), (back.Prize.Prizes.Single().Reward.ExtraLives, back.Prize.Prizes.Single().Reward.BonusMass));
        Assert.Equal(["life", "mass"], back.WorldEvents.Turret.RewardIds);
        Assert.Equal(["mass", "spare", "life"], back.WorldEvents.Maze.RewardIds);
        Assert.True(back.WorldEvents.Bounty.Reward.Mend);
        using var context = _host.Factory.CreateDbContext();
        Assert.Equal(3, context.Rewards.Count());
        Assert.Equal(2, context.PrizeRewards.Count());
        Assert.Equal(6, context.WorldEventRewards.Count());
    }

    [Fact]
    public void Update_ARewardTakenOutOfTheCatalog_LeavesNoRowsBehind()
    {
        var store = Store();
        store.Update(DefaultRewards.Without(GameplayConfig.Defaults) with { Rewards = [new RewardDefinition { Id = "life", Name = "Life", Reward = new PerkReward { ExtraLives = 1 } }] });

        store.Update(DefaultRewards.Without(GameplayConfig.Defaults));

        using var context = _host.Factory.CreateDbContext();
        Assert.Empty(context.Rewards);
        Assert.Empty(context.PrizeRewards);
        Assert.Empty(context.WorldEventRewards);
    }

    [Fact]
    public void Update_APickThatIsNotInTheCatalog_IsRefusedAndNothingChanges()
    {
        var store = Store();
        var before = store.Current;
        var config = GameplayConfig.Defaults with { Prize = new PrizeOptions { Prizes = [new PrizeDefinition { Id = "gift", Name = "Gift", RewardIds = ["ghost"] }] } };

        Assert.ThrowsAny<ArgumentException>(() => store.Update(config));

        Assert.Equal(before.Revision, Store().Current.Revision);
    }

    [Fact]
    public void Current_SeedsFromTheSeedGivenAndNotTheDefaults_Once()
    {
        var seed = Custom();

        var first = Store(() => seed).Current;
        var second = Store(() => GameplayConfig.Defaults).Current;

        Assert.Equal(Written(seed.Normalized()), Written(first.Config));
        Assert.Equal(first.Revision, second.Revision);
        Assert.Equal(Written(first.Config), Written(second.Config));
    }

    [Fact]
    public void Update_AConfigWithEverythingSet_ComesBackExactlyFromTheTables()
    {
        var store = Store();

        var saved = store.Update(Custom());

        var fresh = Store().Current;
        Assert.Equal(Written(Custom().Normalized()), Written(fresh.Config));
        Assert.Equal(saved.Revision, fresh.Revision);
    }

    [Fact]
    public void Current_AConfigSavedBeforeTheNewEvents_LoadsWithTheirDefaults_AndTheNextSaveWritesTheirRows()
    {
        var saved = Store().Update(Custom());
        using (var context = _host.Factory.CreateDbContext())
        {
            context.FruitShowerEvents.ExecuteDelete();
            context.BountyEvents.ExecuteDelete();
            context.MineFieldEvents.ExecuteDelete();
            context.SugarRushEvents.ExecuteDelete();
            context.WorldEventRooms.Where(row => row.Event == "fruit_shower" || row.Event == "bounty" || row.Event == "mine_field" || row.Event == "sugar_rush")
                .ExecuteDelete();
        }

        var loaded = Store().Current;

        Assert.Equal(saved.Revision, loaded.Revision);
        var events = loaded.Config.WorldEvents;
        Assert.Equal(Written(GameplayConfig.Defaults with { WorldEvents = new WorldEventOptions() }), Written(GameplayConfig.Defaults with
        {
            WorldEvents = new WorldEventOptions { FruitShower = events.FruitShower, Bounty = events.Bounty, Mines = events.Mines, SugarRush = events.SugarRush },
        }));
        Assert.Equal(111, events.Zone.FinalRadius);

        Store().Update(Custom());

        using var after = _host.Factory.CreateDbContext();
        Assert.Single(after.VaultEvents);
        Assert.Single(after.FruitShowerEvents);
        Assert.Single(after.BountyEvents);
        Assert.Single(after.MineFieldEvents);
        Assert.Single(after.SugarRushEvents);
        Assert.Equal(Written(Custom().Normalized()), Written(Store().Current.Config));
    }

    [Fact]
    public void Current_AConfigSavedBeforeTheMaze_LoadsWithTheMazeDefaults_AndTheNextSaveWritesItsRow()
    {
        var saved = Store().Update(Custom());
        using (var context = _host.Factory.CreateDbContext())
        {
            context.MazeEvents.ExecuteDelete();
            context.WorldEventRooms.Where(row => row.Event == "maze").ExecuteDelete();
        }

        var loaded = Store().Current;

        Assert.Equal(saved.Revision, loaded.Revision);
        Assert.Equal(JsonSerializer.Serialize(new MazeOptions(), GameplayConfig.Json), JsonSerializer.Serialize(loaded.Config.WorldEvents.Maze, GameplayConfig.Json));
        Assert.Equal(111, loaded.Config.WorldEvents.Zone.FinalRadius);

        Store().Update(Custom());

        using var after = _host.Factory.CreateDbContext();
        Assert.Single(after.MazeEvents);
        Assert.Equal(Written(Custom().Normalized()), Written(Store().Current.Config));
    }

    [Fact]
    public void Current_AConfigSavedBeforeTheVault_LoadsWithTheVaultDefaults_AndTheNextSaveWritesItsRow()
    {
        var saved = Store().Update(Custom());
        using (var context = _host.Factory.CreateDbContext())
        {
            context.VaultEvents.ExecuteDelete();
            context.WorldEventRooms.Where(row => row.Event == "vault").ExecuteDelete();
            context.WorldEventRewards.Where(row => row.Event == "vault").ExecuteDelete();
        }

        var loaded = Store().Current;

        Assert.Equal(saved.Revision, loaded.Revision);
        Assert.Equal(JsonSerializer.Serialize(new VaultOptions(), GameplayConfig.Json), JsonSerializer.Serialize(loaded.Config.WorldEvents.Vault, GameplayConfig.Json));
        Assert.Equal(111, loaded.Config.WorldEvents.Zone.FinalRadius);

        Store().Update(Custom());

        using var after = _host.Factory.CreateDbContext();
        Assert.Single(after.VaultEvents);
        Assert.Equal(Written(Custom().Normalized()), Written(Store().Current.Config));
    }

    [Fact]
    public void Update_TheVaultComesBackWithEveryFieldItsRoomsAndItsRewards()
    {
        Store().Update(Custom());

        var vault = Store().Current.Config.WorldEvents.Vault;

        Assert.Equal((false, 16, 32, 48), (vault.Enabled, vault.MinIntervalSeconds, vault.MaxIntervalSeconds, vault.LifetimeSeconds));
        Assert.Equal((64, 80, 4), (vault.HitPoints, vault.Size, vault.MinPlayers));
        Assert.Equal((2222L, 19, "scripted"), (vault.PotMass, vault.FoodsCredit, vault.GrantsPerk));
        Assert.Equal(["vault-room"], vault.Rooms);
        Assert.Equal(["lobby", "AB12"], vault.ExcludedRooms);
        Assert.Equal(["vault-reward"], vault.RewardIds);
        Assert.Equal(("Invulnerable", 12), (vault.Reward.PowerUpEffect, vault.Reward.PowerUpSeconds));
    }

    [Fact]
    public void Update_AVaultThatGivesAPerkThatDoesNotExist_IsRefusedAndNothingChanges()
    {
        var store = Store();
        var before = store.Current;
        var config = Custom() with { WorldEvents = Custom().WorldEvents with { Vault = new VaultOptions { GrantsPerk = "missing" } } };

        Assert.ThrowsAny<ArgumentException>(() => store.Update(config));

        Assert.Equal(before.Revision, Store().Current.Revision);
    }

    [Fact]
    public void TheVaultsPerk_IsNoForeignKey_SoAManagerThatDoesNotKnowTheVaultCanStillEmptyThePerks()
    {
        Store().Update(Custom());
        using var context = _host.Factory.CreateDbContext();

        // What an older manager's save does: it empties every table it knows, the perks among them, and leaves the vault's row as it is.
        context.WorldEventRewards.ExecuteDelete();
        context.PrizeRewards.ExecuteDelete();
        context.Rewards.ExecuteDelete();
        context.Prizes.ExecuteDelete();
        context.Bosses.ExecuteDelete();
        context.MazeEvents.ExecuteDelete();
        var emptied = Record.Exception(() => context.Perks.ExecuteDelete());

        Assert.Null(emptied);
        Assert.Equal("scripted", context.VaultEvents.Single().GrantsPerk);
    }

    [Fact]
    public void Update_TheMazeComesBackWithEveryFieldAndItsRooms()
    {
        Store().Update(Custom());

        var maze = Store().Current.Config.WorldEvents.Maze;

        Assert.Equal((false, 15, 30, 77), (maze.Enabled, maze.MinIntervalSeconds, maze.MaxIntervalSeconds, maze.DurationSeconds));
        Assert.Equal((9, 7, 5, 33), (maze.Columns, maze.Rows, maze.CorridorHeads, maze.Twistiness));
        Assert.Equal((6L, 40, 3), (maze.WallMassLoss, maze.FoodPercent, maze.MinPlayers));
        Assert.Equal((555L, 31, "scripted", "#abcdef"), (maze.PrizeMass, maze.PrizeFoodsCredit, maze.PrizeGrantsPerk, maze.PrizeColor));
        Assert.Equal(["maze-room", "AB12"], maze.Rooms);
        Assert.Equal(["lobby"], maze.ExcludedRooms);
    }

    [Fact]
    public void Update_AMazePrizeThatGivesAPerkThatDoesNotExist_IsRefusedAndNothingChanges()
    {
        var store = Store();
        var before = store.Current;
        var config = Custom() with { WorldEvents = Custom().WorldEvents with { Maze = new MazeOptions { PrizeGrantsPerk = "missing" } } };

        Assert.ThrowsAny<ArgumentException>(() => store.Update(config));

        Assert.Equal(before.Revision, Store().Current.Revision);
    }

    [Fact]
    public void Update_GivesANewRevision_AndWhatIsServedChanges()
    {
        var store = Store();
        var before = store.Current.Revision;

        var saved = store.Update(Custom());

        Assert.NotEqual(before, saved.Revision);
        Assert.Equal(saved.Revision, store.Current.Revision);
        Assert.Equal(77, store.Current.Config.WorldEvents.Turret.HitPoints);
    }

    [Fact]
    public void Update_ARemovedPerk_LeavesNoRowsBehind()
    {
        var store = Store();
        store.Update(Custom());

        store.Update(Custom() with { Perks = Custom().Perks with { Perks = [Custom().Perks.Perks.Single(perk => perk.Id == "plain")] }, Prize = new PrizeOptions(), WorldEvents = new WorldEventOptions() });

        using var context = _host.Factory.CreateDbContext();
        Assert.Equal(new[] { "plain" }, context.Perks.Select(perk => perk.Id));
        Assert.DoesNotContain(context.PerkEffects, effect => effect.PerkId == "scripted");
        Assert.Empty(context.PerkTiers);
        Assert.Empty(context.PerkRooms);
    }

    [Fact]
    public void Update_AConfigThatCannotRun_IsRefusedAndNothingChanges()
    {
        var store = Store();
        var before = store.Current;

        Assert.ThrowsAny<ArgumentException>(() => store.Update(Custom() with { Prize = new PrizeOptions { Prizes = [new PrizeDefinition { Id = "x", Name = "X", GrantsPerk = "missing" }] } }));

        Assert.Equal(before.Revision, Store().Current.Revision);
        Assert.Equal(Written(before.Config), Written(Store().Current.Config));
    }

    [Fact]
    public void Update_APrizeAndTheBossCanOnlyGiveAPerkThatIsInTheTable()
    {
        Store().Update(Custom());
        using var context = _host.Factory.CreateDbContext();

        context.Prizes.Single().GrantsPerk = "not-a-perk";

        Assert.Throws<DbUpdateException>(() => context.SaveChanges());
    }

    [Fact]
    public void Update_TheMazePrizeCanOnlyGiveAPerkThatIsInTheTable()
    {
        Store().Update(Custom());
        using var context = _host.Factory.CreateDbContext();

        context.MazeEvents.Single().PrizeGrantsPerk = "not-a-perk";

        Assert.Throws<DbUpdateException>(() => context.SaveChanges());
    }

    [Fact]
    public void Current_AnotherStoreSeesAChangeAfterTheRefreshTime_AndNotBefore()
    {
        var first = Store();
        var second = Store();
        var seen = second.Current.Revision;

        var saved = first.Update(Custom());

        Assert.Equal(seen, second.Current.Revision);
        _time.Advance(EfGameplayConfigStore.RefreshEvery + TimeSpan.FromSeconds(1));
        Assert.Equal(saved.Revision, second.Current.Revision);
        Assert.Equal(77, second.Current.Config.WorldEvents.Turret.HitPoints);
    }

    [Fact]
    public void Current_IsTheSameObjectUntilSomethingChanges()
    {
        var store = Store();

        Assert.Same(store.Current, store.Current);
    }

    /// <summary>The test database behind a switch: it can fail, or hold every context made until let go, and counts the contexts made.</summary>
    private sealed class Switchable(IDbContextFactory<SnakeDbContext> inner) : IDbContextFactory<SnakeDbContext>
    {
        public volatile bool Fails;
        public volatile ManualResetEventSlim? Gate;
        public ManualResetEventSlim Entered { get; } = new();
        private int _made;

        public int Made => Volatile.Read(ref _made);

        public SnakeDbContext CreateDbContext()
        {
            Interlocked.Increment(ref _made);
            Entered.Set();
            Gate?.Wait(TimeSpan.FromSeconds(10));
            if (Fails) throw new InvalidOperationException("The database is away.");
            return inner.CreateDbContext();
        }
    }

    [Fact]
    public void Current_WhileTheDatabaseIsAway_ServesWhatItHas_AndTriesAgainLessAndLessOften()
    {
        var database = new Switchable(_host.Factory);
        var store = new EfGameplayConfigStore(database, _time);
        var served = store.Current;
        database.Fails = true;
        var made = database.Made;

        _time.Advance(EfGameplayConfigStore.RefreshEvery);
        Assert.Same(served, store.Current);
        Assert.Equal(made + 1, database.Made);
        // Read again at once, and after the usual time: no new try until the doubled wait is over.
        Assert.Same(served, store.Current);
        _time.Advance(EfGameplayConfigStore.RefreshEvery);
        Assert.Same(served, store.Current);
        Assert.Equal(made + 1, database.Made);
        _time.Advance(EfGameplayConfigStore.RefreshEvery);
        Assert.Same(served, store.Current);
        Assert.Equal(made + 2, database.Made);

        database.Fails = false;
        var saved = new EfGameplayConfigStore(_host.Factory, _time).Update(Custom());
        _time.Advance(EfGameplayConfigStore.RefreshEvery * 4);
        Assert.Equal(saved.Revision, store.Current.Revision);
        // Back to the usual pace once it answered.
        made = database.Made;
        _time.Advance(EfGameplayConfigStore.RefreshEvery);
        _ = store.Current;
        Assert.Equal(made + 1, database.Made);
    }

    [Fact]
    public void Current_WhileOneCallerLooksAtTheDatabase_TheOthersAreAnsweredAtOnceWithWhatIsKept()
    {
        var database = new Switchable(_host.Factory);
        var store = new EfGameplayConfigStore(database, _time);
        var served = store.Current;
        using var gate = new ManualResetEventSlim();
        database.Entered.Reset();
        database.Gate = gate;
        _time.Advance(EfGameplayConfigStore.RefreshEvery);

        var looking = Task.Run(() => store.Current);
        Assert.True(database.Entered.Wait(TimeSpan.FromSeconds(10)));
        var others = Enumerable.Range(0, 4).Select(_ => Task.Run(() => store.Current)).ToArray();

        Assert.True(Task.WaitAll(others, TimeSpan.FromSeconds(5)), "Readers waited for a slow database.");
        Assert.All(others, other => Assert.Same(served, other.Result));
        database.Gate = null;
        gate.Set();
        Assert.Same(served, looking.Result);
    }

    [Fact]
    public void UpdateIf_WhileTheChangeIsWorkedOut_CurrentIsNotHeld()
    {
        var store = Store();
        var before = store.Current;
        using var inside = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        var writer = Task.Run(() => store.UpdateIf(before.Revision, config =>
        {
            inside.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return Custom();
        }));
        Assert.True(inside.Wait(TimeSpan.FromSeconds(10)));

        var read = Task.Run(() => store.Current);
        Assert.True(read.Wait(TimeSpan.FromSeconds(5)), "Current waited for a change being worked out.");
        Assert.Same(before, read.Result);

        release.Set();
        Assert.Equal(77, writer.Result!.Config.WorldEvents.Turret.HitPoints);
        Assert.Same(writer.Result, store.Current);
    }

    [Fact]
    public void UpdateIf_AnotherManagerSavesWhileTheChangeIsWorkedOut_SavesNothing()
    {
        var store = Store();
        var before = store.Current;
        GameplayDocument? meanwhile = null;

        var saved = store.UpdateIf(before.Revision, config =>
        {
            meanwhile = Store().Update(Custom());
            return WithTurret(config, 55);
        });

        Assert.Null(saved);
        Assert.Equal(meanwhile!.Revision, store.Current.Revision);
        Assert.Equal(meanwhile.Revision, Store().Current.Revision);
        Assert.Equal(77, Store().Current.Config.WorldEvents.Turret.HitPoints);
    }

    private static GameplayConfig WithTurret(GameplayConfig config, int hitPoints)
        => config with { WorldEvents = config.WorldEvents with { Turret = config.WorldEvents.Turret with { HitPoints = hitPoints } } };

    [Fact]
    public void UpdateIf_OnTheRevisionAnotherManagerSaved_SeesItEvenBeforeTheRefreshTime()
    {
        var store = Store();
        _ = store.Current;
        var other = Store().Update(Custom());

        var saved = store.UpdateIf(other.Revision, config => WithTurret(config, 55));

        Assert.NotNull(saved);
        Assert.Equal(55, Store().Current.Config.WorldEvents.Turret.HitPoints);
    }
}
