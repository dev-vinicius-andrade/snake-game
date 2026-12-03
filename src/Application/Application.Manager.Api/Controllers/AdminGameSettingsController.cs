using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Settings;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// The game settings key by key (docs/GAME_SETTINGS.md, docs/research/CONFIG_ENGINE.md 3a): the schema, the values in force, all-or-nothing changes against
/// the revision they were made on, checks that save nothing, and resets to the defaults. Same auth as <c>/admin/gameplay</c>; settings marked owner only are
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

    /// <summary>200 <c>{ errors: [{ key, message }] }</c>, empty when the changes would be saved. Saves nothing.</summary>
    [HttpPost("settings/check")]
    public IActionResult Check([FromBody] CheckBody? body)
        => Ok(new { errors = settings.Check(ChangesOf(body?.Changes), IsOwner).Select(ErrorBody) });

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

    private BadRequestObjectResult Invalid(string key, string message) => BadRequest(new { errors = new[] { new { key, message } } });

    private static object StateBody(GameSettingsState state) => new { revision = state.Revision, values = state.Values, defaults = state.Defaults };

    private static object ErrorBody(SettingError error) => new { key = error.Key, message = error.Message };

    private static List<SettingChange> ChangesOf(List<ChangeItem>? items)
        => (items ?? []).Select(item => new SettingChange(item?.Key ?? "", item?.Value.ValueKind is null or JsonValueKind.Undefined ? null : item.Value.Clone())).ToList();

    /// <summary>The revision as sent: a string, or a number written as one.</summary>
    private static string? RevisionOf(JsonElement? revision) => revision?.ValueKind switch
    {
        JsonValueKind.String => revision.Value.GetString(),
        JsonValueKind.Number => revision.Value.GetRawText(),
        _ => null,
    };

    /// <summary>One setting of the schema in the shape of the contract: camel case, <c>min</c>/<c>max</c>/<c>step</c> only when set.</summary>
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
