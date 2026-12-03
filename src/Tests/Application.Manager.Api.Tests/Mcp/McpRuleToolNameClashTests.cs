using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Mcp.Generated;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// A rule mechanic's pair of tools (<c>rule_&lt;id&gt;</c>, <c>change_rule_&lt;id&gt;</c>) never clashes with an attribute tool: the ids whose names an attribute
/// tool has are refused on save, and a pair that clashes anyway is served whole or not at all (docs/MCP.md, generated tools).
/// </summary>
public sealed class McpRuleToolNameClashTests
{
    /// <summary>The ids whose read or change tool would be an attribute tool's name, worked out from the tools the server registers.</summary>
    private static IReadOnlyList<string> ClashingIds()
        => McpToolGate.AllToolNames
            .Select(name => name.StartsWith(RuleMechanicToolSource.WritePrefix, StringComparison.Ordinal) ? name[RuleMechanicToolSource.WritePrefix.Length..]
                : name.StartsWith(RuleMechanicToolSource.ReadPrefix, StringComparison.Ordinal) ? name[RuleMechanicToolSource.ReadPrefix.Length..] : null)
            .OfType<string>()
            .Select(part => part.Replace('_', '-'))
            .Where(id => RuleMechanicRules.Errors(RuleMechanicSamples.GiantSlayer() with { Id = id }).All(error => error.Field != "id" || RuleMechanicRules.ReservedIds.Contains(id)))
            .Distinct()
            .ToList();

    [Fact]
    public void EveryIdWhoseToolNameAnAttributeToolHas_IsReserved()
    {
        var clashing = ClashingIds();

        Assert.Contains("mechanics", clashing);
        Assert.Contains("mechanic-options", clashing);
        Assert.Contains("rewards", clashing);
        Assert.All(clashing, id => Assert.Contains(id, RuleMechanicRules.ReservedIds));
    }

    [Theory]
    [InlineData("mechanics")]
    [InlineData("mechanic-options")]
    [InlineData("rewards")]
    public void SavingARuleWithAReservedId_IsRefused(string id)
    {
        var store = new GameplayConfigStore();
        var rules = new RuleMechanicsAdmin(store);

        var result = rules.Save(RuleMechanicSamples.GiantSlayer() with { Id = id }, new GameSettingsActor(GameSettingsChannels.Admin, "admin"));

        Assert.Equal(RuleMechanicOutcome.Invalid, result.Outcome);
        Assert.Contains(result.Reasons, reason => reason.StartsWith("id: ", StringComparison.Ordinal));
        Assert.Empty(store.Current.Config.RuleMechanics);
    }

    /// <summary>A source that offers fixed tools, each pair named.</summary>
    private sealed class FixedSource(params McpGeneratedTool[] tools) : IMcpGeneratedToolSource
    {
        public event EventHandler? Changed { add { } remove { } }

        public IReadOnlyList<McpGeneratedTool> Tools(bool isOwner) => tools;

        public ValueTask<CallToolResult> CallAsync(McpGeneratedCall call, CancellationToken cancellationToken) => ValueTask.FromResult(McpResults.Ok(new { call.Name }));
    }

    private static McpGeneratedTool Tool(string name, bool write, string? pair)
        => new(name, "A tool made by the test.", JsonSerializer.SerializeToElement(new { type = "object" }), write) { Pair = pair };

    [Fact]
    public void APairWhoseReadNameAnAttributeToolHas_IsLeftOutWhole_NeverHalfServed()
    {
        var source = new FixedSource(
            Tool("rule_mechanics", write: false, pair: "rule:mechanics"), Tool("change_rule_mechanics", write: true, pair: "rule:mechanics"),
            Tool("rule_fine", write: false, pair: "rule:fine"), Tool("change_rule_fine", write: true, pair: "rule:fine"));
        using var tools = new McpGeneratedTools([source]);

        var names = tools.Catalog().Select(tool => tool.Name).ToList();

        Assert.Equal(["rule_fine", "change_rule_fine"], names);
    }

    [Fact]
    public void APairWhoseChangeNameIsInvalidOrTakenByAnEarlierSource_IsLeftOutWhole()
    {
        var first = new FixedSource(Tool("change_rule_taken", write: true, pair: null));
        var second = new FixedSource(
            Tool("rule_taken", write: false, pair: "rule:taken"), Tool("change_rule_taken", write: true, pair: "rule:taken"),
            Tool("rule_bad", write: false, pair: "rule:bad"), Tool("change rule bad", write: true, pair: "rule:bad"));
        using var tools = new McpGeneratedTools([first, second]);

        Assert.Equal(["change_rule_taken"], tools.Catalog().Select(tool => tool.Name));
    }
}
