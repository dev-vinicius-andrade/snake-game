using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Settings;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// The game settings key by key (docs/GAME_SETTINGS.md, docs/research/CONFIG_ENGINE.md 3a): the schema, the values in force, all-or-nothing changes against
/// the revision they were made on, checks that save nothing (with samples of the formulas changed), formulas worked out on request (3b), and resets to the defaults. Same auth as <c>/admin/gameplay</c>; settings marked owner only are
/// shown to and changed by the owner alone (the site admin key, or an account with the owner role).
/// </summary>
[Route("admin/gameplay")]
[ApiController]
[AdminAuth]
public class AdminGameSettingsController(IGameSettingsService settings) : Controller
{
    public sealed record ChangeItem(string? Key, JsonElement Value);

    public sealed record ChangeBody(JsonElement? ExpectedRevision, List<ChangeItem>? Changes);

    public sealed record CheckBody(List<ChangeItem>? Changes);

    public sealed record EvaluateBody(string? Key, string? Expression, Dictionary<string, JsonElement>? Inputs, FormulaSweepInput? Sweep);

    public sealed record ResetBody(JsonElement? ExpectedRevision, List<string>? Keys, string? Category, bool? All);

    /// <summary><c>{ categories, settings }</c>; <c>min</c>, <c>max</c> and <c>step</c> left out when not set.</summary>
    [HttpGet("schema")]
    public IActionResult Schema()
    {
        var view = settings.Schema(IsOwner);
        return Ok(new { categories = view.Categories, settings = view.Settings.Select(Describe) });
    }

    /// <summary><c>{ revision, values, defaults }</c>.</summary>
    [HttpGet("settings")]
    public IActionResult Current() => Ok(StateBody(settings.Current(IsOwner)));

    /// <summary>200 as GET; 400 <c>{ errors: [{ key, message }] }</c>; 409 <c>{ error: "revisionChanged", revision }</c>.</summary>
    [HttpPatch("settings")]
    public IActionResult Change([FromBody] ChangeBody? body)
    {
        if (body is null) return Invalid("", "Send { expectedRevision, changes: [{ key, value }] }.");
        return Answer(settings.Change(ChangesOf(body.Changes), RevisionOf(body.ExpectedRevision), Actor, IsOwner));
    }

    /// <summary>
    /// 200 <c>{ errors: [{ key, message, position? }], samples: [{ key, points: [{ inputs, output }] }] }</c>: the errors, empty when the changes would be saved,
    /// and a few points of every formula among them that parses. Saves nothing.
    /// </summary>
    [HttpPost("settings/check")]
    public IActionResult Check([FromBody] CheckBody? body)
    {
        var changes = ChangesOf(body?.Changes);
        return Ok(new
        {
            errors = settings.Check(changes, IsOwner).Select(ErrorBody),
            samples = FormulaEvaluationInput.SamplesOf(settings.Samples(changes, IsOwner)),
        });
    }

    /// <summary>
    /// 200 <c>{ errors: [{ key, message, position? }], outputs: [{ inputs, output }] }</c>: a formula (the saved one, or <c>expression</c>) at the given inputs,
    /// or along a sweep of one input. What is wrong with the request is among the errors. Changes nothing.
    /// </summary>
    [HttpPost("settings/evaluate")]
    public IActionResult Evaluate([FromBody] EvaluateBody? body)
    {
        if (body is null) return Ok(new { errors = new[] { ErrorBody(new SettingError("", "Send { key, expression?, inputs, sweep? }.")) }, outputs = Array.Empty<object>() });
        if (FormulaEvaluationInput.SizeError(body.Key, body.Expression, body.Inputs) is { } tooBig) return Ok(FormulaEvaluationInput.Refused(tooBig));
        var request = FormulaEvaluationInput.RequestOf(body.Key, body.Expression, body.Inputs, body.Sweep);
        return Ok(FormulaEvaluationInput.AnswerOf(settings.Evaluate(request, IsOwner)));
    }

    /// <summary>Puts keys, a category or everything back to the defaults. Answers as PATCH.</summary>
    [HttpPost("settings/reset")]
    public IActionResult Reset([FromBody] ResetBody? body)
    {
        if (body is null) return Invalid("", "Send { expectedRevision, keys } or { expectedRevision, category } or { expectedRevision, all: true }.");
        return Answer(settings.Reset(new GameSettingsReset(body.Keys, body.Category, body.All ?? false), RevisionOf(body.ExpectedRevision), Actor, IsOwner));
    }

    private bool IsOwner => AdminAuth.IsOwner(HttpContext);

    /// <summary>The admin page: the owner or an admin, never an account id (the change log is read through the MCP server too).</summary>
    private GameSettingsActor Actor => new(GameSettingsChannels.Admin, IsOwner ? "owner" : "admin");

    private IActionResult Answer(GameSettingsOutcome outcome) => outcome.Status switch
    {
        GameSettingsStatus.Saved => Ok(StateBody(outcome.State!)),
        GameSettingsStatus.RevisionChanged => Conflict(new { error = "revisionChanged", revision = outcome.Revision }),
        _ => BadRequest(new { errors = outcome.Errors.Select(ErrorBody) }),
    };

    private BadRequestObjectResult Invalid(string key, string message) => BadRequest(new { errors = new[] { ErrorBody(new SettingError(key, message)) } });

    internal static object StateBody(GameSettingsState state) => new { revision = state.Revision, values = state.Values, defaults = state.Defaults };

    internal static Dictionary<string, object?> ErrorBody(SettingError error) => FormulaEvaluationInput.ErrorOf(error);

    private static List<SettingChange> ChangesOf(List<ChangeItem>? items)
        => (items ?? []).Select(item => new SettingChange(item?.Key ?? "", item?.Value.ValueKind is null or JsonValueKind.Undefined ? null : item.Value.Clone())).ToList();

    /// <summary>The revision as sent: a string, or a number written as one.</summary>
    internal static string? RevisionOf(JsonElement? revision) => revision?.ValueKind switch
    {
        JsonValueKind.String => revision.Value.GetString(),
        JsonValueKind.Number => revision.Value.GetRawText(),
        _ => null,
    };

    /// <summary>
    /// One setting of the schema in the shape of the contract: camel case, <c>min</c>/<c>max</c>/<c>step</c> only when set; a formula also has
    /// <c>inputs</c>, <c>names</c> and <c>integer</c>, its <c>min</c>/<c>max</c> being the output range and its <c>default</c> the default text. An owner-only
    /// setting (only ever described to the owner) also has <c>labelPt</c> and <c>descriptionPt</c>: the site's locale files cannot hold its texts.
    /// </summary>
    internal static Dictionary<string, object?> Describe(SettingDescriptor setting)
    {
        var described = new Dictionary<string, object?>
        {
            ["key"] = setting.Key,
            ["category"] = setting.Category,
            ["label"] = setting.Label,
            ["description"] = setting.Description,
            ["type"] = setting.Type,
        };
        if (setting.Min is { } min) described["min"] = min;
        if (setting.Max is { } max) described["max"] = max;
        if (setting.Step is { } step) described["step"] = step;
        described["unit"] = setting.Unit;
        described["applies"] = AppliesName(setting.Applies);
        described["default"] = setting.Default;
        described["advanced"] = setting.Advanced;
        if (setting.OwnerOnly && OwnerSettingTexts.Portuguese.TryGetValue(setting.Key, out var portuguese))
        {
            described["labelPt"] = portuguese.Label;
            described["descriptionPt"] = portuguese.Description;
        }
        if (setting.Type != SettingTypes.Formula) return described;
        described["inputs"] = setting.Inputs.Select(input => new { name = input.Name, label = input.Label, min = input.Min, max = input.Max, example = input.Example }).ToList();
        described["names"] = setting.Names;
        described["integer"] = setting.Integer;
        return described;
    }

    internal static string AppliesName(SettingApplies applies) => applies switch
    {
        SettingApplies.Live => "live",
        SettingApplies.NextLife => "nextLife",
        SettingApplies.NewRooms => "newRooms",
        _ => "restart",
    };
}
