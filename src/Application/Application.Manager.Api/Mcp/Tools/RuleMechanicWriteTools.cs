using System.ComponentModel;
using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// Makes, changes, sets the status of and deletes rule mechanics (docs/RULE_MECHANICS.md). Everything goes through <see cref="RuleMechanicsAdmin"/>, the one
/// service behind the admin page, in two calls (<see cref="McpRuleMechanicWrites"/>). Any admin key may put a rule Live (decision 7).
/// </summary>
[McpServerToolType]
[McpWriteTools]
public sealed class RuleMechanicWriteTools(McpRuleMechanicWrites writes, IHttpContextAccessor http)
{
    public const string SaveTool = RuleMechanicsAdmin.SaveTool;
    public const string StatusTool = RuleMechanicsAdmin.StatusTool;
    public const string DeleteTool = RuleMechanicsAdmin.DeleteTool;

    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = SaveTool, Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Makes a rule mechanic, or replaces the one with the same id (the whole rule is sent, as rule_mechanics gives it). Check it with check_rule_mechanic first. "
                 + "To replace a rule, send its stored version (a stale one is refused) or leave version out. The summary of the first call says what the rule is (status, "
                 + "trigger, condition, pace, each effect) or, for a change, each changed field from old to new. Any admin key may save a rule Live. "
                 + McpDescriptions.TwoCalls + " The rule holds names and texts: " + McpDescriptions.Data)]
    public CallToolResult SaveRuleMechanic(
        [Description(RuleMechanicReadTools.RuleParameter)] Dictionary<string, JsonElement> rule,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var read = RuleMechanicParts.Parse(rule);
        if (read.Rule is not { } parsed) return McpResults.Error(read.Error! + " Nothing was changed.");
        return writes.Run(Caller, SaveTool, new { rule = RuleMechanicParts.Canonical(parsed), versionGiven = read.HasVersion }, confirm,
            admin => PlanSave(admin, parsed, read.HasVersion, SaveTool));
    }

    /// <summary>
    /// The plan of a save: refused when it does not hold up or (with <paramref name="hasVersion"/>) its version is not the stored one; else the lines
    /// that say it and the save on the summary's revision, at the stored version. The generated <c>change_rule_&lt;id&gt;</c> plans its change the same way.
    /// </summary>
    internal static RuleMechanicPlan PlanSave(RuleMechanicsAdmin admin, RuleMechanicDefinition rule, bool hasVersion, string tool)
    {
        var existing = admin.Get(rule.Id);
        if (existing is not null && hasVersion && existing.Version != rule.Version)
            return RuleMechanicPlan.Refused(RuleMechanicsAdmin.StaleProblem(existing, rule.Version));
        var next = rule with { Id = existing?.Id ?? rule.Id, Version = existing?.Version ?? RuleMechanicDefinition.CurrentVersion };
        var problems = admin.Check(next);
        if (problems.Count > 0) return RuleMechanicPlan.Refused($"The rule was refused: {string.Join(" ", problems)}");
        var lines = existing is null ? RuleMechanicWords.DescribeNew(next) : RuleMechanicWords.Differences(existing, next);
        if (lines.Count == 0) return RuleMechanicPlan.Nothing;
        return new RuleMechanicPlan(lines, (revision, actor) => admin.Save(next, actor, tool, revision));
    }

    [McpServerTool(Name = StatusTool, Destructive = false, Idempotent = true, ReadOnly = false, OpenWorld = false)]
    [Description("Sets a rule mechanic Off (a draft, runs nowhere), Trial (runs only in rooms where it is switched on as rule:<id>) or Live (runs in every room unless a room "
                 + "switches it off). Any admin key may put a rule Live. " + McpDescriptions.TwoCalls)]
    public CallToolResult SetRuleMechanicStatus(
        [Description("The id of the rule, as rule_mechanics lists it.")] string id,
        [Description("off, trial or live.")] string status,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        if (!Enum.TryParse<RuleMechanicStatus>(status?.Trim(), ignoreCase: true, out var wanted) || !Enum.IsDefined(wanted) || int.TryParse(status, out _))
            return McpResults.Error("The status is off, trial or live. Nothing was changed.");
        return writes.Run(Caller, StatusTool, new { id = (id ?? "").Trim().ToLowerInvariant(), status = wanted.ToString() }, confirm, admin =>
        {
            if (admin.Get(id ?? "") is not { } found) return RuleMechanicPlan.Refused(Missing(admin, id));
            if (found.Status == wanted) return RuleMechanicPlan.Nothing;
            return new RuleMechanicPlan(RuleMechanicWords.StatusChange(found, wanted), (revision, actor) => admin.SetStatus(found.Id, wanted, actor, StatusTool, revision));
        });
    }

    [McpServerTool(Name = DeleteTool, Destructive = true, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Deletes a rule mechanic for good: it stops where it runs and its tools rule_<id> and change_rule_<id> go away. It cannot be undone (the rule would have to be "
                 + "saved again). " + McpDescriptions.TwoCalls)]
    public CallToolResult DeleteRuleMechanic(
        [Description("The id of the rule, as rule_mechanics lists it.")] string id,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
        => writes.Run(Caller, DeleteTool, new { id = (id ?? "").Trim().ToLowerInvariant() }, confirm, admin =>
        {
            if (admin.Get(id ?? "") is not { } found) return RuleMechanicPlan.Refused(Missing(admin, id));
            return new RuleMechanicPlan(RuleMechanicWords.Deletion(found), (revision, actor) => admin.Delete(found.Id, actor, DeleteTool, revision));
        });

    internal static string Missing(RuleMechanicsAdmin admin, string? id)
        => $"There is no rule mechanic '{RuleMechanicParts.Shorten(id)}'. They are: {string.Join(", ", admin.List().Select(rule => rule.Id).DefaultIfEmpty("none made yet"))}.";
}
