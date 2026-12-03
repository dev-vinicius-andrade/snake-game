using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Domain.Game.Settings;
using McpChangeLog = Application.Manager.Api.Mcp.McpChangeLog;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>The one way game settings are read and changed (docs/GAME_SETTINGS.md): all or nothing, against a revision, owner-only settings hidden, every change logged.</summary>
public sealed class GameSettingsServiceTests : IDisposable
{
    private static readonly GameSettingsActor Admin = new(GameSettingsChannels.Admin, "admin");

    private readonly PersistenceTestHost _database = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly GameplayConfigStore _store = new();
    private readonly McpChangeLog _history;

    public GameSettingsServiceTests() => _history = new McpChangeLog(_database.Factory, _time);

    public void Dispose() => _database.Dispose();

    private GameSettingsService Service(IReadOnlyList<SettingDescriptor>? schema = null) => new(_store, _history, schema: schema);

    private static SettingChange Change(string key, object value) => new(key, JsonSerializer.SerializeToElement(value));

    /// <summary>The real schema with one setting marked owner only, as the bot settings will be.</summary>
    private static IReadOnlyList<SettingDescriptor> WithOwnerOnly(string key)
        => GameSettings.Schema.Select(setting => setting.Key == key ? setting with { OwnerOnly = true } : setting).ToList();

    private string Revision => _store.Current.Revision;

    [Fact]
    public void Schema_AndCurrent_HaveEveryRegisteredSetting_WithTheDefaults()
    {
        var service = Service();

        var schema = service.Schema(isOwner: false);
        var state = service.Current(isOwner: false);

        var visible = GameSettings.Schema.Where(setting => !setting.OwnerOnly).ToList();
        Assert.Equal(visible.Select(setting => setting.Key), schema.Settings.Select(setting => setting.Key));
        Assert.Equal(GameSettings.Categories.Where(category => visible.Any(setting => setting.Category == category)), schema.Categories);
        Assert.Equal(_store.Current.Revision, state.Revision);
        Assert.Equal(1L, state.Values["snakeRules.shotCostMass"]);
        Assert.Equal(visible.Select(setting => setting.Key).Order(), state.Defaults.Keys.Order());
    }

    [Fact]
    public void Change_SavesTheValue_BumpsTheRevision_AndLogsOldAndNew()
    {
        var before = Revision;

        var outcome = Service().Change([Change("snakeRules.shotCostMass", 3), Change("massDamage.bodyShare", 0.1)], before, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.Saved, outcome.Status);
        Assert.NotEqual(before, outcome.Revision);
        Assert.Equal(Revision, outcome.Revision);
        Assert.Equal(3, _store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(0.1, _store.Current.Config.MassDamage.BodyShare);
        Assert.Equal(3L, outcome.State!.Values["snakeRules.shotCostMass"]);
        var entry = Assert.Single(_history.Page(0, 10).Items);
        Assert.Equal(("admin", "admin", GameSettingsService.ChangeTool, "applied"), (entry.KeyLevel, entry.KeyLabel, entry.Tool, entry.Outcome));
        Assert.Contains("snakeRules.shotCostMass: from 1 to 3.", entry.Summary);
        Assert.Contains("massDamage.bodyShare: from 0.08 to 0.1.", entry.Summary);
        Assert.Equal((before, outcome.Revision), (entry.RevisionBefore, entry.RevisionAfter));
    }

    [Fact]
    public void Change_AFormula_SavesTheText_AndLogsIt()
    {
        var outcome = Service().Change([Change("snakeRules.shotCostFormula", "max(shotCostMass, floor(mass / 100))")], Revision, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.Saved, outcome.Status);
        Assert.Equal("max(shotCostMass, floor(mass / 100))", _store.Current.Config.SnakeRules.ShotCostFormula);
        Assert.Equal("max(shotCostMass, floor(mass / 100))", outcome.State!.Values["snakeRules.shotCostFormula"]);
        Assert.Equal(GameSettings.Defaults["snakeRules.shotCostFormula"], outcome.State.Defaults["snakeRules.shotCostFormula"]);
        Assert.Contains("snakeRules.shotCostFormula: from max(shotCostMass, floor(mass * shotCostShare + 1e-9)) to max(shotCostMass, floor(mass / 100)).",
            Assert.Single(_history.Page(0, 10).Items).Summary);
    }

    [Fact]
    public void Change_ABadFormula_IsRefusedOnItsKey_WithThePosition()
    {
        var before = Revision;

        var outcome = Service().Change([Change("snakeRules.lengthFormula", "initialLength + mas")], before, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.Invalid, outcome.Status);
        var error = Assert.Single(outcome.Errors);
        Assert.Equal("snakeRules.lengthFormula", error.Key);
        Assert.Contains("Unknown name 'mas' at position 16.", error.Message);
        Assert.Equal(before, Revision);
    }

    [Fact]
    public void Reset_AFormula_PutsTheDefaultTextBack()
    {
        var service = Service();
        service.Change([Change("massDamage.healFormula", "min(healMost, points)")], Revision, Admin, isOwner: false);

        var (changes, errors) = service.ResetChanges(new GameSettingsReset(["massDamage.healFormula"]), isOwner: false);
        var outcome = service.Change(changes, Revision, Admin, isOwner: false);

        Assert.Empty(errors);
        Assert.Equal(GameSettingsStatus.Saved, outcome.Status);
        Assert.Equal(new Domain.Game.Rules.MassDamageOptions().HealFormula, _store.Current.Config.MassDamage.HealFormula);
    }

    [Fact]
    public void Change_AnUnknownKey_IsRefused_AndNothingIsSaved_NotEvenTheGoodOne()
    {
        var before = _store.Current;

        var outcome = Service().Change([Change("snakeRules.shotCostMass", 3), Change("snakeRules.nope", 1)], before.Revision, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.Invalid, outcome.Status);
        Assert.Equal(("snakeRules.nope", GameSettingsService.UnknownSetting), (outcome.Errors.Single().Key, outcome.Errors.Single().Message));
        Assert.Same(before, _store.Current);
        Assert.Empty(_history.Page(0, 10).Items);
    }

    [Fact]
    public void Change_OutOfRange_IsRefusedOnItsKey()
    {
        var outcome = Service().Change([Change("snakeRules.shotCooldownMilliseconds", 10)], Revision, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.Invalid, outcome.Status);
        Assert.Equal("snakeRules.shotCooldownMilliseconds", outcome.Errors.Single().Key);
        Assert.Contains("50", outcome.Errors.Single().Message);
        Assert.Equal(250, _store.Current.Config.SnakeRules.ShotCooldownMilliseconds);
    }

    [Fact]
    public void Change_OnAStaleRevision_IsRevisionChanged_WithTheRevisionInForce()
    {
        var stale = Revision;
        Service().Change([Change("snakeRules.shotCostMass", 2)], stale, Admin, isOwner: false);

        var outcome = Service().Change([Change("snakeRules.shotCostMass", 5)], stale, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.RevisionChanged, outcome.Status);
        Assert.Equal(Revision, outcome.Revision);
        Assert.Equal(2, _store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Single(_history.Page(0, 10).Items);
    }

    [Fact]
    public void Change_WithoutARevision_OrWithNoChanges_IsRefused()
    {
        Assert.Equal("expectedRevision", Service().Change([Change("snakeRules.shotCostMass", 2)], null, Admin, isOwner: false).Errors.Single().Key);
        Assert.Equal(GameSettingsStatus.Invalid, Service().Change([], Revision, Admin, isOwner: false).Status);
    }

    [Fact]
    public void Change_ToTheValuesInForce_SavesNothing_AndKeepsTheRevision()
    {
        var before = Revision;

        var outcome = Service().Change([Change("snakeRules.shotCostMass", 1)], before, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.Saved, outcome.Status);
        Assert.Equal(before, Revision);
        Assert.Empty(_history.Page(0, 10).Items);
    }

    [Fact]
    public void Check_SaysWhatIsWrong_AndSavesNothing()
    {
        var before = _store.Current;

        var errors = Service().Check([Change("snakeRules.shotCostMass", 2), Change("massDamage.bodyShare", 7)], isOwner: false);
        var fine = Service().Check([Change("snakeRules.shotCostMass", 2)], isOwner: false);

        Assert.Equal("massDamage.bodyShare", errors.Single().Key);
        Assert.Empty(fine);
        Assert.Same(before, _store.Current);
        Assert.Empty(_history.Page(0, 10).Items);
    }

    [Fact]
    public void Reset_AKey_ACategory_AndAll_PutTheDefaultsBack()
    {
        var service = Service();
        service.Change([Change("snakeRules.shotCostMass", 4), Change("snakeRules.shotCooldownMilliseconds", 500), Change("massDamage.headShare", 0.3),
            Change("snakeRules.boostSpeedMultiplier", 2)], Revision, Admin, isOwner: false);

        var key = service.Reset(new GameSettingsReset(Keys: ["snakeRules.shotCostMass"]), Revision, Admin, isOwner: false);
        Assert.Equal(GameSettingsStatus.Saved, key.Status);
        Assert.Equal(1, _store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(500, _store.Current.Config.SnakeRules.ShotCooldownMilliseconds);

        var category = service.Reset(new GameSettingsReset(Category: "shots"), Revision, Admin, isOwner: false);
        Assert.Equal(GameSettingsStatus.Saved, category.Status);
        Assert.Equal(250, _store.Current.Config.SnakeRules.ShotCooldownMilliseconds);
        Assert.Equal(0.3, _store.Current.Config.MassDamage.HeadShare);

        var all = service.Reset(new GameSettingsReset(All: true), Revision, Admin, isOwner: false);
        Assert.Equal(GameSettingsStatus.Saved, all.Status);
        Assert.Equal(GameSettings.Defaults, (IEnumerable<KeyValuePair<string, object>>)GameSettings.Read(_store.Current.Config));
        Assert.Equal(4, _history.Page(0, 10).Total);
        Assert.Equal(GameSettingsService.ResetTool, _history.Page(0, 10).Items[0].Tool);
    }

    [Fact]
    public void Reset_NamingNothing_TwoThings_AnUnknownKey_OrAnUnknownCategory_IsRefused()
    {
        var service = Service();

        Assert.Equal(GameSettingsStatus.Invalid, service.Reset(new GameSettingsReset(), Revision, Admin, isOwner: false).Status);
        Assert.Equal(GameSettingsStatus.Invalid, service.Reset(new GameSettingsReset(Category: "Shots", All: true), Revision, Admin, isOwner: false).Status);
        Assert.Equal("snakeRules.nope", service.Reset(new GameSettingsReset(Keys: ["snakeRules.nope"]), Revision, Admin, isOwner: false).Errors.Single().Key);
        Assert.Equal(GameSettingsStatus.Invalid, service.Reset(new GameSettingsReset(Category: "Nowhere"), Revision, Admin, isOwner: false).Status);
    }

    [Fact]
    public void Reset_OnAStaleRevision_IsRevisionChanged()
    {
        var stale = Revision;
        Service().Change([Change("snakeRules.shotCostMass", 4)], stale, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.RevisionChanged, Service().Reset(new GameSettingsReset(All: true), stale, Admin, isOwner: false).Status);
        Assert.Equal(4, _store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public void OwnerOnlySettings_AreInvisibleToOthers_AndRefusedAsUnknown_ButTheOwnerSeesAndChangesThem()
    {
        var service = Service(WithOwnerOnly("snakeRules.shotRange"));

        Assert.DoesNotContain(service.Schema(isOwner: false).Settings, setting => setting.Key == "snakeRules.shotRange");
        Assert.DoesNotContain("snakeRules.shotRange", service.Current(isOwner: false).Values.Keys);
        Assert.DoesNotContain("snakeRules.shotRange", service.Current(isOwner: false).Defaults.Keys);
        var refused = service.Change([Change("snakeRules.shotRange", 1000)], Revision, Admin, isOwner: false);
        Assert.Equal(("snakeRules.shotRange", GameSettingsService.UnknownSetting), (refused.Errors.Single().Key, refused.Errors.Single().Message));
        Assert.Equal(GameSettingsService.UnknownSetting, service.Check([Change("SNAKERULES.SHOTRANGE", 1000)], isOwner: false).Single().Message);
        Assert.Equal(GameSettingsStatus.Invalid, service.Reset(new GameSettingsReset(Keys: ["snakeRules.shotRange"]), Revision, Admin, isOwner: false).Status);
        service.Reset(new GameSettingsReset(All: true), Revision, Admin, isOwner: false);

        Assert.Contains(service.Schema(isOwner: true).Settings, setting => setting.Key == "snakeRules.shotRange");
        Assert.Equal(GameSettingsStatus.Saved, service.Change([Change("snakeRules.shotRange", 1000)], Revision, Admin, isOwner: true).Status);
        Assert.Equal(1000, _store.Current.Config.SnakeRules.ShotRange);

        service.Reset(new GameSettingsReset(All: true), Revision, Admin, isOwner: false);
        Assert.Equal(1000, _store.Current.Config.SnakeRules.ShotRange);
    }

    [Fact]
    public void AnOwnerOnlyFormula_CannotBeEvaluatedOrSampledByOthers_ButByTheOwner()
    {
        const string key = "snakeRules.shotCostFormula";
        var service = Service(WithOwnerOnly(key));
        var request = new FormulaEvaluationRequest(key, Inputs: new Dictionary<string, double> { ["mass"] = 2000 });
        SettingChange[] changes = [Change(key, "max(shotCostMass, floor(mass * 0.01))")];

        var hidden = service.Evaluate(request with { Key = "SNAKERULES.SHOTCOSTFORMULA" }, isOwner: false);
        var seen = service.Evaluate(request, isOwner: true);

        Assert.Equal(GameSettingsService.UnknownSetting, hidden.Errors.Single().Message);
        Assert.Empty(hidden.Outputs);
        Assert.Equal(10, seen.Outputs.Single().Output);
        Assert.Empty(service.Samples(changes, isOwner: false));
        Assert.Equal(key, service.Samples(changes, isOwner: true).Single().Key);
    }

    [Fact]
    public void Evaluate_UsesTheConfigInForce_AndChangesNothing()
    {
        var service = Service();
        var revision = Revision;
        service.Change([Change("snakeRules.shotCostMass", 50)], revision, Admin, isOwner: false);
        var changed = Revision;

        var evaluation = service.Evaluate(new FormulaEvaluationRequest("snakeRules.shotCostFormula", Inputs: new Dictionary<string, double> { ["mass"] = 2000 }), isOwner: false);

        Assert.Empty(evaluation.Errors);
        Assert.Equal(50, evaluation.Outputs.Single().Output);
        Assert.Equal(changed, Revision);
    }

    [Fact]
    public void TheBotGroups_AreTheOwnersOnly_TheRestIsSeenByEveryone()
    {
        var service = Service();

        var owner = service.Schema(isOwner: true);
        var other = service.Schema(isOwner: false);

        Assert.Equal(GameSettings.Schema.Select(setting => setting.Key), owner.Settings.Select(setting => setting.Key));
        Assert.Equal(GameSettings.Schema.Where(setting => !new[] { "botCareer.", "bots.", "botBrain." }.Any(prefix => setting.Key.StartsWith(prefix, StringComparison.Ordinal)))
                .Select(setting => setting.Key),
            other.Settings.Select(setting => setting.Key));
        Assert.Contains(owner.Settings, setting => setting.Key == "botCareer.maxGames");
        Assert.Contains(SettingCategories.Bots, owner.Categories);
        Assert.DoesNotContain(SettingCategories.Bots, other.Categories);
        Assert.DoesNotContain(service.Current(isOwner: false).Values.Keys, key => key.StartsWith("botCareer.", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(service.Current(isOwner: false).Defaults.Keys, key => key.StartsWith("botCareer.", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(300L, service.Current(isOwner: true).Values["botCareer.maxGames"]);
        foreach (var prefix in new[] { "progression.", "coins.", "keptLives.", "cosmeticDrops." })
            Assert.Contains(other.Settings, setting => setting.Key.StartsWith(prefix, StringComparison.Ordinal));
    }

    [Fact]
    public void BotCareers_ChangedByAnyoneButTheOwner_AreAnUnknownSetting()
    {
        var service = Service();

        var refused = service.Change([Change("botCareer.maxGames", 50)], Revision, Admin, isOwner: false);
        var reset = service.Reset(new GameSettingsReset(Category: "Bots"), Revision, Admin, isOwner: false);
        var saved = service.Change([Change("botCareer.maxGames", 50)], Revision, Admin, isOwner: true);

        Assert.Equal(("botCareer.maxGames", GameSettingsService.UnknownSetting), (refused.Errors.Single().Key, refused.Errors.Single().Message));
        Assert.Equal(GameSettingsStatus.Invalid, reset.Status);
        Assert.Equal(GameSettingsStatus.Saved, saved.Status);
        Assert.Equal(50, _store.Current.Config.BotCareer.MaxGames);
    }

    // A change checked against the whole config: a stored rule mechanic that reads a setting

    /// <summary>Stores a rule whose gift reads the shot cost: 50 times it, inside the 200 a firing may give while the shot cost is at most 4.</summary>
    private void StoreTheCostGift()
        => _store.Update(_store.Current.Config with
        {
            RuleMechanics =
            [
                new RuleMechanicDefinition
                {
                    Id = "cost-gift", Status = RuleMechanicStatus.Trial, Trigger = RuleTrigger.Eat,
                    Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Amount = "shotCostMass * 50" }],
                },
            ],
        });

    [Fact]
    public void Check_AndPreview_OfAChangeThatBreaksAStoredRule_NameTheRule_OnTheKeyChanged()
    {
        StoreTheCostGift();
        var service = Service();

        var errors = service.Check([Change("snakeRules.shotCostMass", 5)], isOwner: false);
        var preview = service.Preview([Change("snakeRules.shotCostMass", 5)], isOwner: false);

        var error = Assert.Single(errors);
        Assert.Equal("snakeRules.shotCostMass", error.Key);
        Assert.Contains("cost-gift", error.Message);
        Assert.Contains("effects[0].amount", error.Message);
        Assert.Equal(errors, preview.Errors);
        Assert.Empty(preview.Differences);
        Assert.Empty(service.Check([Change("snakeRules.shotCostMass", 4)], isOwner: false));
    }

    [Fact]
    public void Change_ThatBreaksAStoredRule_IsRefusedWithTheSameError_AndNothingIsSaved()
    {
        StoreTheCostGift();
        var before = Revision;

        var outcome = Service().Change([Change("snakeRules.shotCostMass", 5)], before, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.Invalid, outcome.Status);
        Assert.Contains("cost-gift", Assert.Single(outcome.Errors).Message);
        Assert.Equal(before, Revision);
        Assert.Equal(1, _store.Current.Config.SnakeRules.ShotCostMass);
    }
}
