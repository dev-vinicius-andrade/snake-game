using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Domain.Game.Settings;
using McpChangeLog = Application.Manager.Api.Mcp.McpChangeLog;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Styles;

/// <summary>
/// Applying, comparing and exporting game styles (docs/GAME_STYLES.md): one change through the settings service, settings the style leaves out back to their
/// defaults, its rule mechanics replacing the ones in force with the versions the server keeps, the owner-only settings left alone by anyone but the owner, the
/// change log, and an export that applied back changes nothing.
/// </summary>
public sealed class GameStylesTests : IDisposable
{
    private const string Cost = "snakeRules.shotCostMass";
    private const string Body = "massDamage.bodyShare";
    private const string Bots = "bots.targetSnakes";

    private static readonly GameSettingsActor Admin = new(GameSettingsChannels.Admin, "admin");
    private static readonly GameSettingsActor Owner = new(GameSettingsChannels.Admin, "owner");

    private readonly PersistenceTestHost _database = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly GameplayConfigStore _store = new();
    private readonly McpChangeLog _log;
    private readonly GameSettingsService _settings;
    private readonly RuleMechanicsAdmin _rules;
    private readonly MemoryGameStylesSource _source = new();
    private readonly GameStyles _styles;

    public GameStylesTests()
    {
        _log = new McpChangeLog(_database.Factory, _time);
        _settings = new GameSettingsService(_store, _log);
        _rules = new RuleMechanicsAdmin(_store, _log);
        _styles = new GameStyles(_source, _settings, _store);
    }

    public void Dispose() => _database.Dispose();

    private string Revision => _store.Current.Revision;

    private void Set(bool isOwner, params (string Key, object Value)[] values)
        => Assert.Equal(GameSettingsStatus.Saved, _settings.Change(values.Select(value => new SettingChange(value.Key, JsonSerializer.SerializeToElement(value.Value))).ToList(),
            Revision, isOwner ? Owner : Admin, isOwner).Status);

    private object Value(string key) => GameSettings.Read(_store.Current.Config)[key];

    private Task<GameStyleApplied> ApplyAsync(string id, bool isOwner, string? revision = null, string? sha = null)
        => _styles.ApplyAsync(id, revision ?? Revision, sha, isOwner ? Owner : Admin, isOwner, CancellationToken.None);

    [Fact]
    public async Task Applying_SetsTheStylesValues_PutsEveryOtherSettingBackToItsDefault_AndIsOneChange()
    {
        Set(false, (Cost, 4), (Body, 0.12));
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { [Cost] = 2 }));
        var before = Revision;

        var applied = await ApplyAsync("wild", isOwner: false);

        Assert.Equal(GameSettingsStatus.Saved, applied.Outcome!.Status);
        Assert.Equal(2L, Value(Cost));
        Assert.Equal(GameSettings.Defaults[Body], Value(Body));
        Assert.Equal([Cost, Body], applied.Outcome.Differences.Select(difference => difference.Key).Order(StringComparer.Ordinal).Reverse());
        var entry = _log.Page(0, 5).Items.First();
        Assert.Equal((GameStyles.ApplyTool, "admin", before, Revision), (entry.Tool, entry.KeyLabel, entry.RevisionBefore, entry.RevisionAfter));
        Assert.StartsWith("Game style 'wild' applied.\n", entry.Summary);
        Assert.Contains($"{Body}: from 0.12 to", entry.Summary);
    }

    [Fact]
    public async Task ANonOwnersApply_LeavesTheOwnerOnlySettingsAsTheyAre_WhatEverTheStyleSays_AndTheOwnersSetsThem()
    {
        Set(true, (Bots, 12));
        _source.Add(GameStyleTestFiles.Entry("bots-five", new Dictionary<string, object> { [Bots] = 5 }));
        _source.Add(GameStyleTestFiles.Entry("plain"));

        await ApplyAsync("bots-five", isOwner: false);
        Assert.Equal(12L, Value(Bots));
        await ApplyAsync("plain", isOwner: false);
        Assert.Equal(12L, Value(Bots));

        await ApplyAsync("bots-five", isOwner: true);
        Assert.Equal(5L, Value(Bots));
        await ApplyAsync("plain", isOwner: true);
        Assert.Equal(GameSettings.Defaults[Bots], Value(Bots));
    }

    [Fact]
    public async Task ThePlan_SaysSettingsLeftOutGoBackToDefaults_AndToANonOwnerThatOwnerOnlyOnesStay()
    {
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { [Bots] = 5 }));

        var (_, owners) = await _styles.PlanAsync("wild", isOwner: true, CancellationToken.None);
        var (_, admins) = await _styles.PlanAsync("wild", isOwner: false, CancellationToken.None);

        Assert.Equal([GameStyles.DefaultsNote], owners.Notes);
        Assert.Equal([GameStyles.DefaultsNote, GameStyles.OwnerOnlyNote], admins.Notes);
        Assert.Contains(owners.Changes, change => change.Key == Bots);
        Assert.DoesNotContain(admins.Changes, change => change.Key.StartsWith("bots", StringComparison.Ordinal) || change.Key.StartsWith("botBrain", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheRuleMechanics_AreReplaced_ASameRuleKeepsItsVersion_AChangedOneGetsTheNext_ARemovedOneGoes()
    {
        var slayer = RuleMechanicSamples.GiantSlayer();
        var tax = RuleMechanicSamples.ZoneTax();
        Assert.Equal(RuleMechanicOutcome.Done, _rules.Save(slayer, Owner).Outcome);
        Assert.Equal(RuleMechanicOutcome.Done, _rules.Save(tax, Owner).Outcome);
        Assert.Equal(RuleMechanicOutcome.Done, _rules.Save(slayer with { CooldownSeconds = 20 }, Owner).Outcome);
        var newRule = new RuleMechanicDefinition { Id = "snack", Trigger = RuleTrigger.Eat, Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Amount = "1" }] };
        _source.Add(GameStyleTestFiles.Entry("rules", rules: [slayer with { CooldownSeconds = 20, Version = 9 }, tax with { When = "inZone == 0 * 1" }, newRule]));
        _source.Add(GameStyleTestFiles.Entry("none"));

        var view = await _styles.GetAsync("rules", isOwner: false, CancellationToken.None);
        var applied = await ApplyAsync("rules", isOwner: false);

        Assert.Equal(["snack"], view!.Diff!.RulesAdded);
        Assert.Equal(["zone-tax"], view.Diff.RulesChanged);
        Assert.Empty(view.Diff.RulesRemoved);
        var rules = _store.Current.Config.RuleMechanics.ToDictionary(rule => rule.Id);
        Assert.Equal(2, rules["giant-slayer"].Version);
        Assert.Equal(2, rules["zone-tax"].Version);
        Assert.Equal(1, rules["snack"].Version);
        Assert.Equal(["Rule mechanic 'snack' added.", "Rule mechanic 'zone-tax' changed."], applied.Outcome!.RuleLines);

        var removed = await ApplyAsync("none", isOwner: false);
        Assert.Empty(_store.Current.Config.RuleMechanics);
        Assert.Equal(3, removed.Outcome!.RuleLines.Count);
    }

    [Fact]
    public async Task AStyleWithOnlyRules_ChangesOnlyTheRules_AndAppliedTwice_ChangesNothingTheSecondTime()
    {
        _source.Add(GameStyleTestFiles.Entry("slayer", rules: [RuleMechanicSamples.GiantSlayer()]));

        var first = await ApplyAsync("slayer", isOwner: true);
        var revision = Revision;
        var second = await ApplyAsync("slayer", isOwner: true);

        Assert.Empty(first.Outcome!.Differences);
        Assert.Equal(["Rule mechanic 'giant-slayer' added."], first.Outcome.RuleLines);
        Assert.Equal(GameSettingsStatus.Saved, second.Outcome!.Status);
        Assert.Empty(second.Outcome.RuleLines);
        Assert.Equal(revision, Revision);
        Assert.Single(_log.Page(0, 10).Items);
        var view = await _styles.GetAsync("slayer", isOwner: true, CancellationToken.None);
        Assert.Equal((0, 0, 0, 0), (view!.Diff!.SettingsChanged, view.Diff.RulesAdded.Count, view.Diff.RulesChanged.Count, view.Diff.RulesRemoved.Count));
    }

    [Fact]
    public async Task AStaleRevision_IsRevisionChanged_AndChangesNothing()
    {
        _source.Add(GameStyleTestFiles.Entry("wild", new Dictionary<string, object> { [Cost] = 3 }, [RuleMechanicSamples.GiantSlayer()]));
        var stale = Revision;
        Set(false, (Cost, 2));

        var applied = await ApplyAsync("wild", isOwner: false, revision: stale);

        Assert.Equal(GameSettingsStatus.RevisionChanged, applied.Outcome!.Status);
        Assert.Equal(2L, Value(Cost));
        Assert.Empty(_store.Current.Config.RuleMechanics);
    }

    [Fact]
    public async Task AnInvalidStyle_IsNotApplied_AndAnUnknownOne_IsNotFound_AndAChangedFile_IsStyleChanged()
    {
        _source.Add(GameStyleFiles.Read("bad.json", GameStyleTestFiles.Style("bad", new Dictionary<string, object> { [Cost] = -1 }), "s1"));
        _source.Add(GameStyleTestFiles.Entry("wild", sha: "s2"));
        var revision = Revision;

        var bad = await ApplyAsync("bad", isOwner: false);
        var unknown = await ApplyAsync("nope", isOwner: false);
        var changed = await ApplyAsync("wild", isOwner: false, sha: "s0");

        Assert.Null(bad.Outcome);
        Assert.Equal(Cost, bad.Plan!.Errors.Single().Key);
        Assert.Equal(GameStyleApplyStatus.NotFound, unknown.Status);
        Assert.Equal((GameStyleApplyStatus.StyleChanged, "s2"), (changed.Status, changed.Sha));
        Assert.Equal(revision, Revision);
    }

    [Fact]
    public async Task AStyleThatBreaksTheConfigInForce_IsRefused_OnItsKey()
    {
        // The style holds up against the defaults (a built-in perk gives 1 extra life), not against a perk in force that gives 3.
        _source.Add(GameStyleTestFiles.Entry("few-lives", new Dictionary<string, object> { ["perkTuning.maxExtraLives"] = 2 }));
        Assert.True(_source.Entries.Single().Valid);
        _store.Update(_store.Current.Config with
        {
            Perks = new PerkOptions { Perks = [new() { Id = "lives", Name = "Lives", FoodsRequired = 1, Effect = PerkEffect.ExtraLife, Amount = 3 }] },
        });
        var revision = Revision;

        var applied = await ApplyAsync("few-lives", isOwner: false);

        Assert.Equal(GameSettingsStatus.Invalid, applied.Outcome!.Status);
        Assert.Contains(applied.Outcome.Errors, error => error.Key == "perkTuning.maxExtraLives");
        Assert.Equal(revision, Revision);
    }

    [Fact]
    public async Task TheList_AndAStyle_NeverNameAnOwnerOnlySetting_ToANonOwner()
    {
        _source.Add(GameStyleFiles.Read("bad-bots.json", GameStyleTestFiles.Style("bad-bots", new Dictionary<string, object> { [Bots] = -3 }), "s1"));
        _source.Add(GameStyleTestFiles.Entry("bots", new Dictionary<string, object> { [Bots] = 5, [Cost] = 2 }));

        var admins = JsonSerializer.Serialize(await _styles.ListAsync(isOwner: false, CancellationToken.None));
        var view = await _styles.GetAsync("bots", isOwner: false, CancellationToken.None);
        var owners = JsonSerializer.Serialize(await _styles.ListAsync(isOwner: true, CancellationToken.None));

        Assert.DoesNotContain("bots.", admins, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(GameStyles.HiddenError, admins);
        Assert.Contains(Bots, owners);
        Assert.Equal([Cost], view!.Settings!.Keys);
        Assert.True(view.Diff!.OwnerOnlyKept);
        Assert.DoesNotContain(view.Diff.Settings, change => change.Key.StartsWith("bot", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheChangeLog_ShowsANonOwnerTheRuleLinesOfAStyle_ButNotTheOwnerOnlyValues()
    {
        _source.Add(GameStyleTestFiles.Entry("mix", new Dictionary<string, object> { [Bots] = 5, [Cost] = 2 }, [RuleMechanicSamples.GiantSlayer()]));
        await ApplyAsync("mix", isOwner: true);

        var seen = new GameSettingsHistory(_settings, _log).Page(0, 5, isOwner: false).Items.Single();
        var entry = _log.Page(0, 5).Items.Single();
        var view = new GameSettingsHistory(_settings, _log).View(entry, isOwner: false)!;

        Assert.Equal(GameStyles.ApplyTool, seen.Tool);
        Assert.Equal([Cost], seen.Changes.Select(change => change.Key));
        Assert.Contains("Rule mechanic 'giant-slayer' added.", view.Summary);
        Assert.Contains("Game style 'mix' applied.", view.Summary);
        Assert.DoesNotContain("bots.", view.Summary);
        Assert.Contains(Bots, entry.Summary);
    }

    [Fact]
    public async Task ExportThenApply_ChangesNothing_ForTheOwner_AndForANonOwner()
    {
        Set(true, (Cost, 3), (Body, 0.1), (Bots, 9));
        Assert.Equal(RuleMechanicOutcome.Done, _rules.Save(RuleMechanicSamples.GiantSlayer(), Owner).Outcome);
        Assert.Equal(RuleMechanicOutcome.Done, _rules.Save(RuleMechanicSamples.GiantSlayer() with { CooldownSeconds = 30, Version = 1 }, Owner).Outcome);
        foreach (var isOwner in new[] { true, false })
        {
            var (text, errors) = _styles.Export(isOwner, "current", "Current", null, "What is in force.", null);
            Assert.Empty(errors);
            var entry = GameStyleFiles.Read("current.json", text!, "e1");
            Assert.True(entry.Valid, string.Join(" ", entry.Errors.Select(error => $"{error.Key}: {error.Message}")));
            Assert.Equal(("Current", "Current", "What is in force."), (entry.Name.En, entry.Name.Pt, entry.Description.En));
            Assert.Equal(isOwner, entry.Style!.Settings.ContainsKey(Bots));
            _source.Add(entry);
            var revision = Revision;

            var view = await _styles.GetAsync("current", isOwner, CancellationToken.None);
            var applied = await ApplyAsync("current", isOwner);

            Assert.Equal((0, 0, 0, 0), (view!.Diff!.SettingsChanged, view.Diff.RulesAdded.Count, view.Diff.RulesChanged.Count, view.Diff.RulesRemoved.Count));
            Assert.Equal(GameSettingsStatus.Saved, applied.Outcome!.Status);
            Assert.Equal(revision, Revision);
            Assert.Equal(2, _store.Current.Config.RuleMechanics.Single().Version);
        }
    }

    [Theory]
    [InlineData(null, "id")]
    [InlineData("Not An Id", "id")]
    [InlineData("refresh", "id")]
    public void Export_RefusesABadId(string? id, string key)
    {
        var (text, errors) = _styles.Export(true, id, null, null, null, null);

        Assert.Null(text);
        Assert.Equal(key, errors.Single().Key);
    }

    [Fact]
    public void Export_RefusesANameOrDescriptionTooLongOrWithMarkup_AndANameLeftOutIsTheId()
    {
        var (_, long_) = _styles.Export(true, "ok-id", new string('a', 65), null, null, "<b>");
        var (text, _) = _styles.Export(true, "ok-id", null, null, null, null);

        Assert.Equal(["nameEn", "namePt", "descriptionPt"], long_.Select(error => error.Key));
        var entry = GameStyleFiles.Read("ok-id.json", text!);
        Assert.Equal(("ok-id", "ok-id"), (entry.Name.En, entry.Name.Pt));
    }

    [Fact]
    public async Task Refresh_AsksTheSource()
    {
        await _styles.RefreshAsync(isOwner: false, CancellationToken.None);

        Assert.Equal(1, _source.Refreshes);
    }
}
