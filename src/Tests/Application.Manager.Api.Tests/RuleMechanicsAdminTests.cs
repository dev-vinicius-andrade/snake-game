using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>The one service behind the Mechanics tab and the MCP tools (docs/RULE_MECHANICS.md): saves against the version, any admin Live, every change logged.</summary>
public sealed class RuleMechanicsAdminTests : IDisposable
{
    private static readonly GameSettingsActor Admin = new(GameSettingsChannels.Admin, "admin");

    private readonly PersistenceTestHost _database = new();
    private readonly GameplayConfigStore _store = new();
    private readonly McpChangeLog _history;
    private readonly RuleMechanicsAdmin _rules;

    public RuleMechanicsAdminTests()
    {
        _history = new McpChangeLog(_database.Factory, new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero)));
        _rules = new RuleMechanicsAdmin(_store, _history);
    }

    public void Dispose() => _database.Dispose();

    private IReadOnlyList<McpChangeEntry> Log() => _history.Page(0, 50).Items;

    [Fact]
    public void Save_ANewRule_IsInTheConfig_AtVersionOne_UnderANewRevision_AndLogged()
    {
        var before = _store.Current.Revision;

        var result = _rules.Save(RuleMechanicSamples.GiantSlayer() with { Version = 9 }, Admin);

        Assert.Equal(RuleMechanicOutcome.Done, result.Outcome);
        Assert.Equal(1, result.Rule!.Version);
        Assert.Equal("giant-slayer", Assert.Single(_store.Current.Config.RuleMechanics).Id);
        Assert.NotEqual(before, _store.Current.Revision);
        Assert.Equal(_store.Current.Revision, result.Revision);
        Assert.NotNull(_rules.Get("GIANT-SLAYER"));
        var entry = Assert.Single(Log());
        Assert.Equal(("admin", "admin", RuleMechanicsAdmin.SaveTool, McpChangeLog.Applied), (entry.KeyLevel, entry.KeyLabel, entry.Tool, entry.Outcome));
        Assert.Contains("New rule mechanic 'Giant slayer' (id giant-slayer), status Trial", entry.Summary);
        Assert.Equal((before, _store.Current.Revision), (entry.RevisionBefore, entry.RevisionAfter));
    }

    [Fact]
    public void Save_WithTheStoredVersion_ReplacesIt_OneVersionUp_AndLogsWhatChanged()
    {
        _rules.Save(RuleMechanicSamples.GiantSlayer(), Admin);

        var result = _rules.Save(RuleMechanicSamples.GiantSlayer() with { CooldownSeconds = 20 }, new GameSettingsActor(GameSettingsChannels.Mcp, "admin-1"), "change_rule_giant_slayer");

        Assert.Equal(RuleMechanicOutcome.Done, result.Outcome);
        Assert.Equal((2, 20.0), (result.Rule!.Version, _rules.Get("giant-slayer")!.CooldownSeconds));
        Assert.Equal(["Rule 'giant-slayer': cooldownSeconds from 10 to 20."], result.Changes);
        var entry = Log()[0];
        Assert.Equal(("mcp", "admin-1", "change_rule_giant_slayer"), (entry.KeyLevel, entry.KeyLabel, entry.Tool));
        Assert.Equal("Rule 'giant-slayer': cooldownSeconds from 10 to 20.", entry.Summary);
    }

    [Fact]
    public void Save_WithAStaleVersion_IsRefused_AndNothingChanges()
    {
        _rules.Save(RuleMechanicSamples.GiantSlayer(), Admin);
        _rules.Save(RuleMechanicSamples.GiantSlayer() with { CooldownSeconds = 20 }, Admin);
        var revision = _store.Current.Revision;

        var result = _rules.Save(RuleMechanicSamples.GiantSlayer() with { CooldownSeconds = 30 }, Admin);

        Assert.Equal(RuleMechanicOutcome.Stale, result.Outcome);
        Assert.StartsWith("version: ", Assert.Single(result.Reasons));
        Assert.Equal(revision, _store.Current.Revision);
        Assert.Equal(20, _rules.Get("giant-slayer")!.CooldownSeconds);
        Assert.Equal(2, Log().Count);
    }

    [Fact]
    public void Save_TheSameRuleAgain_ChangesNothing_AndLogsNothing()
    {
        _rules.Save(RuleMechanicSamples.GiantSlayer(), Admin);
        var revision = _store.Current.Revision;

        var result = _rules.Save(RuleMechanicSamples.GiantSlayer(), Admin);

        Assert.Equal(RuleMechanicOutcome.Done, result.Outcome);
        Assert.Empty(result.Changes);
        Assert.Equal(1, result.Rule!.Version);
        Assert.Equal(revision, _store.Current.Revision);
        Assert.Single(Log());
    }

    [Fact]
    public void Save_ARuleThatDoesNotHoldUp_IsRefusedWithEveryProblemByPath_AndNothingChanges()
    {
        var bad = RuleMechanicSamples.ZoneTax() with
        {
            When = "inZone ==",
            Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.TakeMass, Amount = "2" }, new RuleMechanicEffect { Effect = RuleEffectKind.DropFood, Count = "500" }],
        };

        var result = _rules.Save(bad, Admin);

        Assert.Equal(RuleMechanicOutcome.Invalid, result.Outcome);
        Assert.Contains(result.Reasons, problem => problem.StartsWith("when: ", StringComparison.Ordinal));
        Assert.Contains(result.Reasons, problem => problem.StartsWith("effects[1].count: ", StringComparison.Ordinal));
        Assert.Empty(_store.Current.Config.RuleMechanics);
        Assert.Empty(Log());
    }

    [Fact]
    public void Check_SaysWhatWouldBeRefused_AndSavesNothing()
    {
        var revision = _store.Current.Revision;

        Assert.Empty(_rules.Check(RuleMechanicSamples.GiantSlayer()));
        Assert.Contains(_rules.Check(RuleMechanicSamples.GiantSlayer() with { Chance = 2 }), problem => problem.StartsWith("chance: ", StringComparison.Ordinal));
        Assert.Contains(_rules.Check(RuleMechanicSamples.GiantSlayer() with { EverySeconds = 5 }), problem => problem.StartsWith("everySeconds: ", StringComparison.Ordinal));
        Assert.Equal(revision, _store.Current.Revision);
    }

    [Fact]
    public void SetStatus_Live_IsForAnyAdmin_OneVersionUp_AndLogged()
    {
        _rules.Save(RuleMechanicSamples.GiantSlayer(), Admin);

        var result = _rules.SetStatus("giant-slayer", RuleMechanicStatus.Live, Admin);

        Assert.Equal(RuleMechanicOutcome.Done, result.Outcome);
        Assert.Equal((RuleMechanicStatus.Live, 2), (result.Rule!.Status, result.Rule.Version));
        Assert.Equal(RuleMechanicStatus.Live, _rules.Get("giant-slayer")!.Status);
        Assert.Equal(RuleMechanicsAdmin.StatusTool, Log()[0].Tool);
        Assert.StartsWith("Rule 'giant-slayer': status from Trial to Live.", Log()[0].Summary);
        Assert.Equal(RuleMechanicOutcome.NotFound, _rules.SetStatus("nope", RuleMechanicStatus.Off, Admin).Outcome);
    }

    [Fact]
    public void Delete_RemovesIt_AndLogsIt()
    {
        _rules.Save(RuleMechanicSamples.GiantSlayer(), Admin);
        _rules.Save(RuleMechanicSamples.ZoneTax(), Admin);

        Assert.Equal(RuleMechanicOutcome.Done, _rules.Delete("giant-slayer", Admin).Outcome);

        Assert.Equal("zone-tax", Assert.Single(_store.Current.Config.RuleMechanics).Id);
        Assert.Equal(RuleMechanicsAdmin.DeleteTool, Log()[0].Tool);
        Assert.Equal(RuleMechanicOutcome.NotFound, _rules.Delete("giant-slayer", Admin).Outcome);
    }

    [Fact]
    public void AChange_OnARevisionThatMovedOn_IsRefused_AndNothingChanges()
    {
        var seen = _store.Current.Revision;
        _store.Update(_store.Current.Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 3 } });

        var result = _rules.Save(RuleMechanicSamples.GiantSlayer(), Admin, expectedRevision: seen);

        Assert.Equal(RuleMechanicOutcome.RevisionChanged, result.Outcome);
        Assert.Empty(_store.Current.Config.RuleMechanics);
    }

    [Fact]
    public void TheList_KeepsTheOrderTheyWereMadeIn()
    {
        _rules.Save(RuleMechanicSamples.ZoneTax(), Admin);
        _rules.Save(RuleMechanicSamples.GiantSlayer(), Admin);

        Assert.Equal(["zone-tax", "giant-slayer"], _rules.List().Select(rule => rule.Id));
    }
}
