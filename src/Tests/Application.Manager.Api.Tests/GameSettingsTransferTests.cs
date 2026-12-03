using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Settings;
using McpChangeLog = Application.Manager.Api.Mcp.McpChangeLog;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>
/// Presets, export and import of the game settings and the change log read by key (docs/GAME_SETTINGS.md): every change through the settings service, all or
/// nothing on a revision, and the settings only the owner sees never shown to nor changed by anyone else.
/// </summary>
public sealed class GameSettingsTransferTests : IDisposable
{
    private const string Cost = "snakeRules.shotCostMass";
    private const string Body = "massDamage.bodyShare";

    private static readonly GameSettingsActor Admin = new(GameSettingsChannels.Admin, "admin");
    private static readonly GameSettingsActor Owner = new(GameSettingsChannels.Admin, "owner");

    private readonly PersistenceTestHost _database = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly GameplayConfigStore _store = new();
    private readonly McpChangeLog _history;
    private readonly InMemoryGameplayPresetStore _presets = new();

    public GameSettingsTransferTests() => _history = new McpChangeLog(_database.Factory, _time);

    public void Dispose() => _database.Dispose();

    /// <summary>The real schema, <see cref="Cost"/> marked owner only when asked (as the bot settings will be).</summary>
    private GameSettingsService Settings(bool costOwnerOnly = false)
        => new(_store, _history, schema: costOwnerOnly ? GameSettings.Schema.Select(setting => setting.Key == Cost ? setting with { OwnerOnly = true } : setting).ToList() : null);

    private GameSettingsTransfer Transfer(GameSettingsService settings) => new(settings, _presets, _time, _history);

    private static SettingChange Change(string key, object value) => new(key, JsonSerializer.SerializeToElement(value));

    private string Revision => _store.Current.Revision;

    private void Set(GameSettingsService settings, bool isOwner, params (string Key, object Value)[] values)
        => Assert.Equal(GameSettingsStatus.Saved, settings.Change(values.Select(value => Change(value.Key, value.Value)).ToList(), Revision, isOwner ? Owner : Admin, isOwner).Status);

    private static JsonElement ExportDocument(GameSettingsExport export)
        => JsonSerializer.SerializeToElement(new { format = export.Format, version = export.Version, values = export.Values });

    // Presets

    [Fact]
    public void APreset_IsSaved_Listed_Applied_AndDeleted()
    {
        var settings = Settings();
        var transfer = Transfer(settings);
        Set(settings, false, (Cost, 4), (Body, 0.12));

        var saved = transfer.SavePreset("Event night", replace: false, Admin, isOwner: false);
        Set(settings, false, (Cost, 1), (Body, 0.08));
        var listed = transfer.Presets(isOwner: false);
        var (plan, outcome) = transfer.ApplyPreset("event NIGHT", Revision, Admin, isOwner: false);

        Assert.Equal(PresetSaveStatus.Saved, saved.Status);
        var only = Assert.Single(listed);
        Assert.Equal(("Event night", "admin", _time.GetUtcNow(), settings.Schema(isOwner: false).Settings.Count), (only.Name, only.CreatedBy, only.CreatedAt, only.Settings));
        Assert.Empty(plan.Skipped);
        Assert.Equal(GameSettingsStatus.Saved, outcome!.Status);
        Assert.Equal(4, _store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(0.12, _store.Current.Config.MassDamage.BodyShare);
        Assert.Equal(GameSettingsTransfer.ApplyPresetTool, _history.Page(0, 1).Items.Single().Tool);

        Assert.Equal(PresetDeleteResult.Deleted, transfer.DeletePreset("EVENT night", Admin, isOwner: false));
        Assert.Empty(transfer.Presets(isOwner: false));
        Assert.Equal(PresetDeleteResult.NotFound, transfer.DeletePreset("Event night", Admin, isOwner: false));
        Assert.Equal(GameSettingsTransfer.DeletePresetTool, _history.Page(0, 1).Items.Single().Tool);
    }

    [Fact]
    public void ApplyingAPreset_OnAStaleRevision_ChangesNothing()
    {
        var settings = Settings();
        var transfer = Transfer(settings);
        Set(settings, false, (Cost, 4));
        transfer.SavePreset("four", false, Admin, false);
        var stale = Revision;
        Set(settings, false, (Cost, 2));

        var (_, outcome) = transfer.ApplyPreset("four", stale, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.RevisionChanged, outcome!.Status);
        Assert.Equal(Revision, outcome.Revision);
        Assert.Equal(2, _store.Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public void APresetOfTheSameName_IsReplacedOnlyWhenAsked_AndABadName_OrAnUnknownPreset_IsRefused()
    {
        var transfer = Transfer(Settings());

        Assert.Equal(PresetSaveStatus.Saved, transfer.SavePreset("a", false, Admin, false).Status);
        Assert.Equal(PresetSaveStatus.Exists, transfer.SavePreset("A", false, Admin, false).Status);
        Assert.Equal(PresetSaveStatus.Saved, transfer.SavePreset("A", true, Admin, false).Status);
        Assert.Equal("A", Assert.Single(transfer.Presets(false)).Name);
        Assert.Equal(PresetSaveStatus.Invalid, transfer.SavePreset("  ", false, Admin, false).Status);
        Assert.Equal(PresetSaveStatus.Invalid, transfer.SavePreset("a/b", false, Admin, false).Status);
        Assert.Equal(PresetSaveStatus.Invalid, transfer.SavePreset(new string('x', 65), false, Admin, false).Status);
        Assert.Equal("name", Assert.Single(transfer.PresetChanges("nope", false).Errors).Key);
    }

    [Fact]
    public void APresetWithAKeyThatIsNoSettingAnyMore_AppliesTheRest_AndReportsIt()
    {
        var settings = Settings();
        var transfer = Transfer(settings);
        _presets.Save(new GameplayPreset("old", new Dictionary<string, JsonElement>
        {
            [Cost] = JsonSerializer.SerializeToElement(3), ["snakeRules.gone"] = JsonSerializer.SerializeToElement(1),
        }, "admin", _time.GetUtcNow()), replace: false);

        var (plan, outcome) = transfer.ApplyPreset("old", Revision, Admin, isOwner: false);

        Assert.Equal("snakeRules.gone", Assert.Single(plan.Skipped).Key);
        Assert.Equal(GameSettingsStatus.Saved, outcome!.Status);
        Assert.Equal(3, _store.Current.Config.SnakeRules.ShotCostMass);
    }

    // Export and import

    [Fact]
    public void ExportThenImport_GivesBackTheSameValues()
    {
        var settings = Settings();
        var transfer = Transfer(settings);
        Set(settings, false, (Cost, 6), (Body, 0.1), ("snakeRules.shotCostFormula", "max(shotCostMass, floor(mass / 50))"));
        var export = transfer.Export(isOwner: false);
        Set(settings, false, (Cost, 1), (Body, 0.2), ("snakeRules.shotCostFormula", "shotCostMass"));

        var (plan, outcome) = transfer.Import(ExportDocument(export), Revision, Admin, isOwner: false);

        Assert.Equal((GameSettingsTransfer.Format, GameSettingsTransfer.Version), (export.Format, export.Version));
        Assert.Empty(plan.Skipped);
        Assert.Equal(GameSettingsStatus.Saved, outcome!.Status);
        Assert.Equal(export.Values, settings.Current(isOwner: false).Values);
        Assert.Equal(GameSettingsTransfer.ImportTool, _history.Page(0, 1).Items.Single().Tool);
    }

    [Fact]
    public void Import_UnknownKeysAreSkippedAndReported_AWrongValueRefusesAll_AndAnotherVersionIsRefused()
    {
        var settings = Settings();
        var transfer = Transfer(settings);
        var before = Revision;
        var withUnknown = JsonSerializer.SerializeToElement(new { version = 1, values = new Dictionary<string, object> { [Cost] = 2, ["nope.nothing"] = 5 } });
        var wrongValue = JsonSerializer.SerializeToElement(new { version = 1, values = new Dictionary<string, object> { [Cost] = 2.5, [Body] = 0.1 } });
        var otherVersion = JsonSerializer.SerializeToElement(new { version = 2, values = new Dictionary<string, object> { [Cost] = 2 } });

        var (refusedPlan, refused) = transfer.Import(wrongValue, before, Admin, false);
        var (versionPlan, notRead) = transfer.Import(otherVersion, before, Admin, false);
        var (plan, outcome) = transfer.Import(withUnknown, before, Admin, false);

        Assert.Equal(GameSettingsStatus.Invalid, refused!.Status);
        Assert.Equal(Cost, Assert.Single(refused.Errors).Key);
        Assert.Empty(refusedPlan.Skipped);
        Assert.Null(notRead);
        Assert.Equal("version", Assert.Single(versionPlan.Errors).Key);
        Assert.Equal(("nope.nothing", GameSettingsService.UnknownSetting), (Assert.Single(plan.Skipped).Key, plan.Skipped[0].Message));
        Assert.Equal(GameSettingsStatus.Saved, outcome!.Status);
        Assert.Equal(2, _store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(0.08, _store.Current.Config.MassDamage.BodyShare);
    }

    // Owner only

    [Fact]
    public void AnOwnerOnlySetting_IsNotInANonOwnersExport_PresetList_OrPresetValues()
    {
        var settings = Settings(costOwnerOnly: true);
        var transfer = Transfer(settings);
        transfer.SavePreset("owners", false, Owner, isOwner: true);

        var export = transfer.Export(isOwner: false);
        var listed = Assert.Single(transfer.Presets(isOwner: false));
        var preset = transfer.Preset("owners", isOwner: false)!;

        Assert.DoesNotContain(Cost, export.Values.Keys);
        Assert.Contains(Cost, transfer.Export(isOwner: true).Values.Keys);
        Assert.Equal(settings.Schema(isOwner: false).Settings.Count, listed.Settings);
        Assert.DoesNotContain(Cost, preset.Values.Keys);
        Assert.Contains(Cost, transfer.Preset("owners", isOwner: true)!.Values.Keys);
        Assert.Equal(GameSettings.Schema.Count, Assert.Single(transfer.Presets(isOwner: true)).Settings);
    }

    [Fact]
    public void ANonOwnersPresetApply_AndImport_NeitherChangeNorTellAnOwnerOnlySetting()
    {
        var settings = Settings(costOwnerOnly: true);
        var transfer = Transfer(settings);
        Set(settings, true, (Cost, 5), (Body, 0.12));
        transfer.SavePreset("owners", false, Owner, isOwner: true);
        Set(settings, true, (Cost, 7), (Body, 0.08));

        var (presetPlan, applied) = transfer.ApplyPreset("owners", Revision, Admin, isOwner: false);
        var file = JsonSerializer.SerializeToElement(new { version = 1, values = new Dictionary<string, object> { [Cost] = 9, [Body] = 0.15 } });
        var (importPlan, imported) = transfer.Import(file, Revision, Admin, isOwner: false);

        Assert.Equal(GameSettingsStatus.Saved, applied!.Status);
        Assert.Empty(presetPlan.Skipped);
        Assert.DoesNotContain(Cost, applied.State!.Values.Keys);
        Assert.Equal(GameSettingsStatus.Saved, imported!.Status);
        Assert.Equal(Cost, Assert.Single(importPlan.Skipped).Key);
        Assert.Equal(GameSettingsService.UnknownSetting, importPlan.Skipped[0].Message);
        Assert.Equal(7, _store.Current.Config.SnakeRules.ShotCostMass);
        Assert.Equal(0.15, _store.Current.Config.MassDamage.BodyShare);
    }

    [Fact]
    public void ANonOwner_CannotReplaceNorDelete_APresetHoldingOwnerOnlyValues_AndNothingChanges()
    {
        var settings = Settings(costOwnerOnly: true);
        var transfer = Transfer(settings);
        Set(settings, true, (Cost, 5));
        transfer.SavePreset("shared", false, Owner, isOwner: true);
        Set(settings, true, (Cost, 1), (Body, 0.2));
        var logged = _history.Page(0, 50).Total;

        var replaced = transfer.SavePreset("shared", replace: true, Admin, isOwner: false);
        var deleted = transfer.DeletePreset("SHARED", Admin, isOwner: false);

        Assert.Equal(PresetSaveStatus.OwnerOnly, replaced.Status);
        Assert.Contains("owner", replaced.Error);
        Assert.Equal(PresetDeleteResult.OwnerOnly, deleted);
        var values = transfer.Preset("shared", isOwner: true)!.Values;
        Assert.Equal(5, values[Cost].GetInt64());
        Assert.Equal(0.08, values[Body].GetDouble());
        Assert.Equal(logged, _history.Page(0, 50).Total);
        // Not asked to replace, it is told the name is taken, as any preset.
        Assert.Equal(PresetSaveStatus.Exists, transfer.SavePreset("shared", replace: false, Admin, isOwner: false).Status);
    }

    [Fact]
    public void TheOwner_ReplacesAndDeletesItsPresets_AndANonOwner_ThePresetsWithoutOwnerOnlyValues()
    {
        var settings = Settings(costOwnerOnly: true);
        var transfer = Transfer(settings);
        transfer.SavePreset("owners", false, Owner, isOwner: true);
        transfer.SavePreset("admins", false, Admin, isOwner: false);

        Assert.Equal(PresetSaveStatus.Saved, transfer.SavePreset("owners", replace: true, Owner, isOwner: true).Status);
        Assert.Equal(PresetSaveStatus.Saved, transfer.SavePreset("admins", replace: true, Admin, isOwner: false).Status);
        Assert.Equal(PresetDeleteResult.Deleted, transfer.DeletePreset("admins", Admin, isOwner: false));
        Assert.Equal(PresetDeleteResult.Deleted, transfer.DeletePreset("owners", Owner, isOwner: true));
        Assert.Empty(transfer.Presets(isOwner: true));
    }

    // The change log by key

    [Fact]
    public void TheChangeLog_ListsSettingsChangesByKey_AndHidesOwnerOnlyKeysFromANonOwner()
    {
        var settings = Settings(costOwnerOnly: true);
        var history = new GameSettingsHistory(settings, _history);
        Set(settings, true, (Cost, 5), (Body, 0.12));
        Set(settings, true, (Cost, 6));
        _history.RecordSettings("mcp", "admin-1", "change_perk", ["Perk magnet: cooldown from 10 to 12."], applied: true, null, null, null);

        var forOwner = history.Page(0, 10, isOwner: true);
        var forAdmin = history.Page(0, 10, isOwner: false);
        var mcpView = _history.Page(0, 10, withAdminPage: false, view: entry => history.View(entry, isOwner: false));

        Assert.Equal(2, forOwner.Total);
        Assert.Equal((Cost, "5", "6"), (forOwner.Items[0].Changes.Single().Key, forOwner.Items[0].Changes.Single().Old, forOwner.Items[0].Changes.Single().New));
        Assert.Equal(("admin", "owner"), (forOwner.Items[0].Channel, forOwner.Items[0].Who));
        var only = Assert.Single(forAdmin.Items);
        Assert.Equal((Body, "0.08", "0.12"), (only.Changes.Single().Key, only.Changes.Single().Old, only.Changes.Single().New));
        Assert.Equal(1, forAdmin.Total);
        Assert.Equal(2, mcpView.Total);
        Assert.DoesNotContain(mcpView.Items, entry => entry.Summary.Contains(Cost));
        Assert.Contains(mcpView.Items, entry => entry.Tool == "change_perk");
    }
}
