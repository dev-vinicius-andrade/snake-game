using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Persistence;
using Domain.Game.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Persistence;

/// <summary>The settings groups of the gameplay config in <c>gameplay_sections</c> (docs/GAME_SETTINGS.md): one row per group, defaults when missing.</summary>
public sealed class EfGameplaySectionsTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => _host.Dispose();

    private EfGameplayConfigStore Store() => new(_host.Factory, _time);

    private static string Written(object value) => JsonSerializer.Serialize(value, GameplayConfig.Json);

    private static GameplayConfig Tuned(GameplayConfig config) => config with
    {
        SnakeRules = config.SnakeRules with { ShotCostMass = 4, BoostSpeedMultiplier = 2.5, MaxLength = 150 },
        MassDamage = config.MassDamage with { BodyShare = 0.1, HeadMinimum = 12 },
    };

    [Fact]
    public void Update_EveryRegisteredGroup_IsOneRowOfJson_AndComesBackExactly()
    {
        var saved = Store().Update(Tuned(GameplayConfig.Defaults));

        using (var context = _host.Factory.CreateDbContext())
        {
            var rows = context.GameplaySections.AsNoTracking().ToList();
            Assert.Equal(GameplaySections.Stored.Select(section => section.Name).Order(), rows.Select(row => row.Name).Order());
            Assert.Contains("\"shotCostMass\":4", rows.Single(row => row.Name == "snakeRules").Json);
            Assert.All(rows, row => Assert.Equal(_time.GetUtcNow(), row.UpdatedAt));
        }
        var fresh = Store().Current;
        Assert.Equal(saved.Revision, fresh.Revision);
        Assert.Equal(4, fresh.Config.SnakeRules.ShotCostMass);
        Assert.Equal(2.5, fresh.Config.SnakeRules.BoostSpeedMultiplier);
        Assert.Equal(150, fresh.Config.SnakeRules.MaxLength);
        Assert.Equal(0.1, fresh.Config.MassDamage.BodyShare);
        Assert.Equal(12, fresh.Config.MassDamage.HeadMinimum);
        Assert.Equal(Written(saved.Config), Written(fresh.Config));
    }

    [Fact]
    public void Update_TheRuleMechanics_AreOneRowOfJson_AndComeBackExactly_WithNoTableOfTheirOwn()
    {
        var rules = new List<RuleMechanicDefinition> { RuleMechanicSamples.GiantSlayer(), RuleMechanicSamples.ZoneTax() with { Version = 3 } };

        var saved = Store().Update(GameplayConfig.Defaults with { RuleMechanics = rules });

        using (var context = _host.Factory.CreateDbContext())
        {
            var row = context.GameplaySections.AsNoTracking().Single(row => row.Name == "ruleMechanics");
            Assert.StartsWith("[", row.Json);
            Assert.Contains("\"giant-slayer\"", row.Json);
        }
        var fresh = Store().Current.Config;
        Assert.Equal(Written(saved.Config.RuleMechanics), Written(fresh.RuleMechanics));
        Assert.Equal(["giant-slayer", "zone-tax"], fresh.RuleMechanics.Select(rule => rule.Id));
        Assert.Equal(3, fresh.RuleMechanics[1].Version);
    }

    [Fact]
    public void Current_NoRowOfRuleMechanics_ReadsAsNone()
    {
        Store().Update(GameplayConfig.Defaults with { RuleMechanics = [RuleMechanicSamples.GiantSlayer()] });
        using (var context = _host.Factory.CreateDbContext())
            context.GameplaySections.Where(row => row.Name == "ruleMechanics").ExecuteDelete();

        Assert.Empty(Store().Current.Config.RuleMechanics);
    }

    [Fact]
    public void WithoutTheTable_RuleMechanicsAreRefusedWithTheReason()
    {
        Store().Update(GameplayConfig.Defaults);
        using (var context = _host.Factory.CreateDbContext())
            context.Database.ExecuteSqlRaw("DROP TABLE gameplay_sections");

        var refused = Assert.Throws<ArgumentException>(() => Store().Update(GameplayConfig.Defaults with { RuleMechanics = [RuleMechanicSamples.GiantSlayer()] }));

        Assert.Contains("GameplaySections", refused.Message);
    }

    [Fact]
    public void Update_AFormula_IsAStringInTheRow_AndComesBackExactly()
    {
        const string formula = "max(bodyMinimum, min(bodyMaxShare, bodyShare * (shooterSize / targetSize) ^ 0.7) * mass)";
        Store().Update(GameplayConfig.Defaults with { MassDamage = new MassDamageOptions { BodyDamageFormula = formula } });

        using (var context = _host.Factory.CreateDbContext())
            Assert.Contains("\"bodyDamageFormula\":" + JsonSerializer.Serialize(formula), context.GameplaySections.AsNoTracking().Single(row => row.Name == "massDamage").Json);
        Assert.Equal(formula, Store().Current.Config.MassDamage.BodyDamageFormula);
        Assert.Equal(new SnakeRulesOptions().ShotCostFormula, Store().Current.Config.SnakeRules.ShotCostFormula);
    }

    [Fact]
    public void Current_ARowWrittenBeforeFormulas_ReadsThemAsTheDefaults()
    {
        Store().Update(Tuned(GameplayConfig.Defaults));
        using (var context = _host.Factory.CreateDbContext())
            context.GameplaySections.Where(row => row.Name == "snakeRules").ExecuteUpdate(row => row.SetProperty(section => section.Json, "{\"shotCostMass\":4}"));

        var loaded = Store().Current.Config.SnakeRules;

        Assert.Equal(4, loaded.ShotCostMass);
        Assert.Equal(new SnakeRulesOptions().LengthFormula, loaded.LengthFormula);
        Assert.Equal(new SnakeRulesOptions().BoostTicksPerMassFormula, loaded.BoostTicksPerMassFormula);
    }

    [Fact]
    public void Current_AGroupWithNoRow_ReadsAsItsDefaults()
    {
        Store().Update(Tuned(GameplayConfig.Defaults));
        using (var context = _host.Factory.CreateDbContext())
            context.GameplaySections.Where(row => row.Name == "massDamage").ExecuteDelete();

        var loaded = Store().Current.Config;

        Assert.Equal(4, loaded.SnakeRules.ShotCostMass);
        Assert.Equal(Written(new MassDamageOptions()), Written(loaded.MassDamage));
    }

    [Fact]
    public void Current_ARowThatIsNotItsJson_ReadsAsTheDefaults()
    {
        Store().Update(Tuned(GameplayConfig.Defaults));
        using (var context = _host.Factory.CreateDbContext())
            context.GameplaySections.Where(row => row.Name == "snakeRules").ExecuteUpdate(row => row.SetProperty(section => section.Json, "not json"));

        Assert.Equal(Written(new SnakeRulesOptions()), Written(Store().Current.Config.SnakeRules));
    }

    [Fact]
    public void WithoutTheTable_TheConfigReadsWithTheDefaults_SavesAsBefore_AndRefusesTunedGroupsWithTheReason()
    {
        Store().Update(GameplayConfig.Defaults);
        using (var context = _host.Factory.CreateDbContext())
            context.Database.ExecuteSqlRaw("DROP TABLE gameplay_sections");

        var store = Store();
        Assert.Equal(Written(new SnakeRulesOptions()), Written(store.Current.Config.SnakeRules));
        store.Update(GameplayConfig.Defaults with { Rooms = new RoomLifetimeOptions { EmptyPrivateRoomMinutes = 9, MaxPrivateRoomMinutes = 90 } });
        Assert.Equal(9, Store().Current.Config.Rooms.EmptyPrivateRoomMinutes);

        var refused = Assert.Throws<ArgumentException>(() => store.Update(Tuned(GameplayConfig.Defaults)));
        Assert.Contains("GameplaySections", refused.Message);
        Assert.Equal(9, Store().Current.Config.Rooms.EmptyPrivateRoomMinutes);
    }

    [Fact]
    public void UpdateIf_TheExpectedRevision_SavesTheChange()
    {
        var store = Store();
        var before = store.Current;

        var saved = store.UpdateIf(before.Revision, config => Tuned(config));

        Assert.NotNull(saved);
        Assert.NotEqual(before.Revision, saved.Revision);
        Assert.Equal(4, Store().Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public void UpdateIf_ARevisionAnotherManagerMovedOn_SavesNothing_EvenBeforeTheRefreshTime()
    {
        var mine = Store();
        var seen = mine.Current.Revision;
        var theirs = Store().Update(GameplayConfig.Defaults with { Rooms = new RoomLifetimeOptions { EmptyPrivateRoomMinutes = 7, MaxPrivateRoomMinutes = 70 } });

        var saved = mine.UpdateIf(seen, config => Tuned(config));

        Assert.Null(saved);
        var current = Store().Current;
        Assert.Equal(theirs.Revision, current.Revision);
        Assert.Equal(1, current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(theirs.Revision, mine.Current.Revision);
    }

    [Fact]
    public void UpdateIf_NothingToSave_KeepsTheRevision()
    {
        var store = Store();
        var before = store.Current;

        var answered = store.UpdateIf(before.Revision, _ => null);

        Assert.Same(before, answered);
        Assert.Equal(before.Revision, Store().Current.Revision);
    }
}
