using Application.Manager.Api.Accounts;
using Application.Manager.Api.Persistence;
using Library.Commons.Game.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Persistence;

/// <summary>
/// The conditions of a combined achievement in <c>achievement_conditions</c>, and a database that does not have the table yet (the migration
/// <c>AchievementConditions</c> not applied): every achievement that is one stat over all lives still reads, saves and unlocks as before.
/// </summary>
public sealed class EfAchievementConditionsTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => _host.Dispose();

    private EfAchievementCatalog Catalog() => new(_host.Factory, _time);

    private static readonly AchievementDefinition[] Game =
    [
        new("first-blood", "game-icons:pointy-sword", StatKeys.Kills, 1),
        new("storm-hunter", "game-icons:trophy", StatKeys.Kills, 5, AchievementTiers.Epic, Scope: AchievementScopes.OneLife,
            Also: [new AchievementCondition(StatKeys.LongestLife, 600), new AchievementCondition(StatKeys.LightningHits, 3)]),
        new("hunter", "game-icons:crosshair", StatKeys.Kills, 25),
    ];

    private void DropTheTable()
    {
        using var context = _host.Factory.CreateDbContext();
        context.Database.ExecuteSqlRaw("DROP TABLE achievement_conditions");
    }

    private static AchievementEntry Combined(string id = "double-up") => new(id, "game-icons:trophy", StatKeys.Foods, 100, Scope: AchievementScopes.OneLife,
        Also: [new AchievementCondition(StatKeys.Kills, 4)]);

    [Fact]
    public void Sync_PutsACombinedDefaultInWithItsConditions_AndTheCatalogReadsThemBack()
    {
        AchievementCatalog.Sync(_host.Factory, Game);

        var all = Catalog().All();

        Assert.Equal(["first-blood", "storm-hunter", "hunter"], all.Select(entry => entry.Id));
        var storm = all.Single(entry => entry.Id == "storm-hunter");
        Assert.Equal(AchievementScopes.OneLife, storm.Scope);
        Assert.Equal([StatKeys.Kills, StatKeys.LongestLife, StatKeys.LightningHits], storm.Conditions.Select(condition => condition.Stat));
        Assert.Equal([5L, 600L, 3L], storm.Conditions.Select(condition => condition.Threshold));
        Assert.All(all.Where(entry => entry.Id != "storm-hunter"), entry => Assert.Equal(AchievementScopes.Lifetime, entry.Scope));
        Assert.All(all.Where(entry => entry.Id != "storm-hunter"), entry => Assert.Single(entry.Conditions));
    }

    [Fact]
    public void Save_ACombinedAchievement_StoresItsConditions_AndSavingItAsOneStatTakesThemAway()
    {
        var catalog = Catalog();

        Assert.Equal(AchievementChange.Saved, catalog.Save(Combined()));
        var combined = Catalog().All().Single();
        Assert.Equal(AchievementScopes.OneLife, combined.Scope);
        Assert.Equal(2, combined.Conditions.Count);

        Assert.Equal(AchievementChange.Saved, catalog.Save(Combined() with { Scope = AchievementScopes.Lifetime, Also = null }));
        var single = Catalog().All().Single();
        Assert.Equal(AchievementScopes.Lifetime, single.Scope);
        Assert.Single(single.Conditions);
        using var context = _host.Factory.CreateDbContext();
        Assert.Empty(context.AchievementConditions);
    }

    [Fact]
    public void Delete_AnAchievement_TakesItsConditionsWithIt()
    {
        var catalog = Catalog();
        catalog.Save(Combined());

        Assert.Equal(AchievementChange.Deleted, catalog.Delete("double-up"));

        using var context = _host.Factory.CreateDbContext();
        Assert.Empty(context.AchievementConditions);
    }

    [Fact]
    public void ABrokenListOfConditions_IsReadAsOneNobodyReaches_NeverAsAnEasierAchievement()
    {
        Catalog().Save(Combined());
        using (var context = _host.Factory.CreateDbContext())
            context.Database.ExecuteSqlRaw("UPDATE achievement_conditions SET also = 'not json'");

        var read = Catalog().All().Single().ToDefinition();

        Assert.False(read.IsReached(_ => long.MaxValue - 1, _ => long.MaxValue - 1));
    }

    // ---- the migration is not applied ----

    [Fact]
    public void WithoutTheTable_Sync_PutsInEveryAchievementButTheCombinedOnes()
    {
        DropTheTable();

        AchievementCatalog.Sync(_host.Factory, Game);

        Assert.Equal(["first-blood", "hunter"], Catalog().All().Select(entry => entry.Id));
    }

    [Fact]
    public void WithoutTheTable_TheCatalogReadsAndSavesEveryOneStatAchievementAsBefore()
    {
        AchievementCatalog.Sync(_host.Factory, Game);
        DropTheTable();
        var catalog = Catalog();

        var read = catalog.All();
        var saved = catalog.Save(new AchievementEntry("big-eater", "game-icons:sparkles", StatKeys.Foods, 100));
        var changed = catalog.Save(new AchievementEntry("hunter", "game-icons:crosshair", StatKeys.Kills, 30));
        var deleted = catalog.Delete("big-eater");

        Assert.Equal(["first-blood", "storm-hunter", "hunter"], read.Select(entry => entry.Id));
        Assert.Equal(AchievementChange.Saved, saved);
        Assert.Equal(AchievementChange.Saved, changed);
        Assert.Equal(AchievementChange.Deleted, deleted);
        Assert.Equal(30, Catalog().All().Single(entry => entry.Id == "hunter").Threshold);
    }

    [Fact]
    public void WithoutTheTable_ACombinedAchievementCannotBeSaved_AndNothingIsWritten()
    {
        DropTheTable();
        var catalog = Catalog();

        Assert.Equal(AchievementChange.NeedsMigration, catalog.Save(Combined()));
        Assert.Equal(AchievementChange.NeedsMigration, catalog.Save(Combined() with { Also = null }));

        Assert.Empty(Catalog().All());
    }

    [Fact]
    public void WithoutTheTable_ReportsStillUnlockEveryAchievementThatIsOneStat()
    {
        DropTheTable();
        AchievementCatalog.Sync(_host.Factory, Game);
        var accounts = _host.Accounts();
        var account = new Account(Guid.NewGuid(), "Vini", 9291, "pbkdf2-sha256$1$c2FsdA==$aGFzaA==", _time.GetUtcNow(), []);
        accounts.TryAdd(account);
        var service = new AchievementService(accounts, _host.Stats(), _time, catalog: Catalog());

        var result = service.Report(account.Id, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Kills] = 30, [StatKeys.LightningHits] = 9 },
            new Dictionary<string, long> { [StatKeys.LongestLife] = 900 });

        Assert.True(result.Succeeded);
        Assert.Equal(["first-blood", "hunter"], result.Value.Ids);
    }

    [Fact]
    public void WhenTheTableComesLater_TheNextSyncPutsTheCombinedOnesIn_AndTheCatalogSeesTheTable()
    {
        DropTheTable();
        AchievementCatalog.Sync(_host.Factory, Game);
        var catalog = Catalog();
        Assert.Equal(2, catalog.All().Count);
        using (var context = _host.Factory.CreateDbContext())
            context.Database.ExecuteSqlRaw("CREATE TABLE achievement_conditions (achievement_id TEXT NOT NULL PRIMARY KEY, scope TEXT NOT NULL, also TEXT NOT NULL, FOREIGN KEY (achievement_id) REFERENCES achievements (id) ON DELETE CASCADE)");

        AchievementCatalog.Sync(_host.Factory, Game);
        _time.Advance(EfAchievementCatalog.RecheckEvery + TimeSpan.FromSeconds(1));

        var all = catalog.All();
        Assert.Equal(3, all.Count);
        Assert.Equal(AchievementScopes.OneLife, all.Single(entry => entry.Id == "storm-hunter").Scope);
    }

    [Fact]
    public void ACombinedAchievement_UnlocksThroughTheDatabase_OnlyWhenOneLifeMeetsAll()
    {
        AchievementCatalog.Sync(_host.Factory, Game);
        var accounts = _host.Accounts();
        var account = new Account(Guid.NewGuid(), "Vini", 9291, "pbkdf2-sha256$1$c2FsdA==$aGFzaA==", _time.GetUtcNow(), []);
        accounts.TryAdd(account);
        var service = new AchievementService(accounts, _host.Stats(), _time, catalog: Catalog());

        var parts = service.Report(account.Id, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Kills] = 5 }, new Dictionary<string, long> { [StatKeys.LongestLife] = 700 });
        var more = service.Report(account.Id, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.LightningHits] = 3 }, new Dictionary<string, long>());
        var whole = service.Report(account.Id, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Kills] = 6, [StatKeys.LightningHits] = 3 },
            new Dictionary<string, long> { [StatKeys.LongestLife] = 650 });

        Assert.DoesNotContain("storm-hunter", parts.Value.Ids.Concat(more.Value.Ids));
        Assert.Contains("storm-hunter", whole.Value.Ids);
    }
}
