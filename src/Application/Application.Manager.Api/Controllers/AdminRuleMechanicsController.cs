using System.Text.Json;
using System.Threading.RateLimiting;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Rules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// The rule mechanics of the admin page's Mechanics tab (docs/RULE_MECHANICS.md): every call goes through <see cref="RuleMechanicsAdmin"/>. Any administrator
/// makes, changes, tries and puts rules Live (docs/research/CONFIG_ENGINE.md, decision 7); every change is in the change log with who made it. A refusal is
/// <c>{ problems: ["path: message", ...] }</c>: 400 when the rule does not hold up, 409 when its <c>version</c> is not the stored one.
/// </summary>
[Route("admin/rule-mechanics")]
[ApiController]
[AdminAuth]
public class AdminRuleMechanicsController(RuleMechanicsAdmin rules) : Controller
{
    /// <summary>The rules in the order they were made, and what the editor offers.</summary>
    [HttpGet]
    public IActionResult List() => Json(new { rules = rules.List(), options = RuleMechanicOptions.View });

    [HttpGet("options")]
    public IActionResult Options() => Json(RuleMechanicOptions.View);

    [HttpGet("{id}")]
    public IActionResult Get(string id) => rules.Get(id) is { } found ? Json(found) : NotFound();

    /// <summary>Why the rule would be refused, every reason as <c>path: message</c>; empty when it would be accepted. Nothing is saved.</summary>
    [HttpPost("check")]
    [EnableRateLimiting("RuleCheck")]
    public IActionResult Check([FromBody] JsonElement body)
        => Read(body, out var problem) is { } rule ? Json(new { problems = rules.Check(rule) }) : BadRequest(new { problems = new[] { problem } });

    /// <summary>
    /// The value of one expression (the calculator): <c>{ trigger, expression, inputs: { name: number } }</c> to 200 <c>{ value }</c>, or 400
    /// <c>{ problems }</c>. An input left out is at its example; every input is kept in its range, as at run time. Nothing is saved.
    /// </summary>
    [HttpPost("evaluate")]
    [EnableRateLimiting("RuleCheck")]
    public IActionResult Evaluate([FromBody] JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) return BadRequest(new { problems = new[] { "Send { trigger, expression, inputs }." } });
        var trigger = body.TryGetProperty("trigger", out var triggerValue) && triggerValue.ValueKind == JsonValueKind.String ? triggerValue.GetString() : null;
        if (body.TryGetProperty("expression", out var expressionValue) && expressionValue.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
            return BadRequest(new { problems = new[] { "expression: It is a text." } });
        var expression = expressionValue.ValueKind == JsonValueKind.String ? expressionValue.GetString() : null;
        IEnumerable<KeyValuePair<string, JsonElement>>? inputs = null;
        if (body.TryGetProperty("inputs", out var inputsValue) && inputsValue.ValueKind != JsonValueKind.Null)
        {
            if (inputsValue.ValueKind != JsonValueKind.Object) return BadRequest(new { problems = new[] { "inputs: It is an object of input name to number." } });
            inputs = inputsValue.EnumerateObject().Select(property => new KeyValuePair<string, JsonElement>(property.Name, property.Value)).ToList();
        }
        var (value, problems) = rules.Evaluate(trigger, expression, inputs);
        return value is { } number && problems.Count == 0 ? Json(new { value = number }) : BadRequest(new { problems });
    }

    /// <summary>Creates the rule (version 1), or replaces the one with this id when the body carries its version (then one more).</summary>
    [HttpPut("{id}")]
    public IActionResult Put(string id, [FromBody] JsonElement body)
        => Read(body, out var problem) is { } rule ? Answer(rules.Save(rule with { Id = id }, Actor)) : BadRequest(new { problems = new[] { problem } });

    public sealed record StatusBody(RuleMechanicStatus Status);

    [HttpPut("{id}/status")]
    public IActionResult SetStatus(string id, [FromBody] JsonElement body)
    {
        StatusBody? status;
        try
        {
            status = body.ValueKind == JsonValueKind.Object ? body.Deserialize<StatusBody>(GameplayConfig.Json) : null;
        }
        catch (JsonException)
        {
            status = null;
        }
        return status is null || !Enum.IsDefined(status.Status)
            ? BadRequest(new { problems = new[] { "status: The status is Off, Trial or Live." } })
            : Answer(rules.SetStatus(id, status.Status, Actor));
    }

    [HttpDelete("{id}")]
    public IActionResult Delete(string id) => Answer(rules.Delete(id, Actor));

    /// <summary>Who changes: the owner (the site admin key, or an account with the owner role) or an admin, as the Rules tab names them in the change log.</summary>
    private GameSettingsActor Actor => new(GameSettingsChannels.Admin, AdminAuth.IsOwner(HttpContext) ? "owner" : "admin");

    private static RuleMechanicDefinition? Read(JsonElement body, out string problem)
    {
        problem = "That is not a rule mechanic.";
        try
        {
            return body.ValueKind == JsonValueKind.Object ? body.Deserialize<RuleMechanicDefinition>(GameplayConfig.Json) : null;
        }
        catch (JsonException exception)
        {
            var path = exception.Path is { Length: > 2 } at && at.StartsWith("$.", StringComparison.Ordinal) ? at[2..] : null;
            problem = path is null ? "That is not a rule mechanic: a field has a value of the wrong kind." : $"{path}: The value is of the wrong kind.";
            return null;
        }
    }

    private IActionResult Answer(RuleMechanicResult result) => result.Outcome switch
    {
        RuleMechanicOutcome.Done when result.Rule is { } saved => Json(new { rule = saved }),
        RuleMechanicOutcome.Done => NoContent(),
        RuleMechanicOutcome.NotFound => NotFound(),
        RuleMechanicOutcome.Invalid => BadRequest(new { problems = result.Reasons }),
        RuleMechanicOutcome.Stale => Conflict(new { problems = result.Reasons }),
        _ => Conflict(new { problems = new[] { "The rules changed while this was being saved. Read them again and try once more." } }),
    };

    private new JsonResult Json(object value) => new(value, GameplayConfig.Json);
}
