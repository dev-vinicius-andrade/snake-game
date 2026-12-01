using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// The custom events of the admin page (docs/CUSTOM_EVENTS.md): every call goes through <see cref="CustomEventsAdmin"/>. Any administrator makes
/// and tries events; only the owner (a request with the admin key) puts one Live or changes a Live one.
/// </summary>
[Route("admin/custom-events")]
[ApiController]
[AdminAuth]
public class AdminCustomEventsController(CustomEventsAdmin events) : Controller
{
    /// <summary>The recipes with their cost, and what the editor offers: the limits, sounds, power-up effects, places, blocks and looks.</summary>
    [HttpGet]
    public IActionResult List() => Json(new
    {
        events = events.List().Select(listing => new { @event = listing.Event, cost = listing.Cost }),
        isOwner = IsOwner,
        options = new
        {
            sounds = CustomEventRules.Sounds,
            placeholders = CustomEventRules.Placeholders,
            effects = PerkReward.PowerUpKinds,
            statuses = Enum.GetNames<CustomEventStatus>(),
            places = Enum.GetNames<CustomEventPlace>(),
            blocks = Enum.GetNames<CustomEventBlock>(),
            looks = Enum.GetNames<WorldStrikeKind>(),
            limits = new
            {
                CustomEventLimits.MaxNameLength, CustomEventLimits.MaxTextLength, CustomEventLimits.MinDurationSeconds, CustomEventLimits.MaxDurationSeconds,
                CustomEventLimits.MinIntervalSeconds, CustomEventLimits.MaxIntervalSeconds, CustomEventLimits.MaxWarningSeconds, CustomEventLimits.MaxEffects,
                CustomEventLimits.MinAreaRadius, CustomEventLimits.MaxAreaRadius, CustomEventLimits.MinStrikeRadius, CustomEventLimits.MaxStrikeRadius,
                CustomEventLimits.MinStrikeWarningMilliseconds, CustomEventLimits.MaxStrikeWarningMilliseconds, CustomEventLimits.MaxStrikesPerEvent,
                CustomEventLimits.MinFoodPerSecond, CustomEventLimits.MaxFoodPerSecond, CustomEventLimits.MaxFoodValue, CustomEventLimits.MaxTintAlpha,
                CustomEventLimits.MaxMinPlayers,
            },
        },
    });

    [HttpGet("{id}")]
    public IActionResult Get(string id) => events.Get(id) is { } found ? Json(found) : NotFound();

    /// <summary>Whether the recipe would be accepted, with every reason in plain words. Nothing is saved.</summary>
    [HttpPost("check")]
    public IActionResult Check([FromBody] JsonElement body)
        => Read(body) is { } definition
            ? Json(new { problems = events.Check(definition), cost = CustomEventRules.CostOf(definition) })
            : BadRequest(new { error = "That is not a custom event." });

    /// <summary>Creates the recipe, or replaces the one with this id.</summary>
    [HttpPut("{id}")]
    public IActionResult Put(string id, [FromBody] JsonElement body)
    {
        if (Read(body) is not { } definition) return BadRequest(new { error = "That is not a custom event." });
        return Answer(events.Save(definition with { Id = id }, Actor));
    }

    public sealed record StatusBody(CustomEventStatus Status);

    [HttpPut("{id}/status")]
    public IActionResult SetStatus(string id, [FromBody] JsonElement body)
    {
        StatusBody? status;
        try
        {
            status = body.Deserialize<StatusBody>(GameplayConfig.Json);
        }
        catch (JsonException)
        {
            status = null;
        }
        return status is null || !Enum.IsDefined(status.Status)
            ? BadRequest(new { error = "The status is off, trial or live." })
            : Answer(events.SetStatus(id, status.Status, Actor));
    }

    [HttpDelete("{id}")]
    public IActionResult Delete(string id) => Answer(events.Delete(id));

    /// <summary>Starts the event now in the room, for trying it ("Start now"). 204; 404; 409 not now; 502.</summary>
    [HttpPost("{id}/start/{roomId:guid}")]
    public async Task<IActionResult> StartNow(string id, Guid roomId, CancellationToken cancellationToken = default)
        => Answer(await events.StartNowAsync(id, roomId, cancellationToken));

    /// <summary>The owner is the holder of the admin key: a request let in by a signed-in admin's role carries the account.</summary>
    private bool IsOwner => !HttpContext.Items.ContainsKey(AdminAuth.AccountItem);

    private CustomEventActor Actor => new(IsOwner);

    private static CustomEventDefinition? Read(JsonElement body)
    {
        try
        {
            return body.ValueKind == JsonValueKind.Object ? body.Deserialize<CustomEventDefinition>(GameplayConfig.Json) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private IActionResult Answer(CustomEventResult result) => result.Outcome switch
    {
        CustomEventOutcome.Done when result.Event is { } saved => Json(saved),
        CustomEventOutcome.Done => NoContent(),
        CustomEventOutcome.NotFound => NotFound(),
        CustomEventOutcome.Invalid => BadRequest(new { error = string.Join(" ", result.Reasons), problems = result.Reasons }),
        CustomEventOutcome.OwnerOnly => StatusCode(StatusCodes.Status403Forbidden,
            new { error = "ownerOnly", message = "Only the owner (with the admin key) can put an event Live or change a Live one." }),
        CustomEventOutcome.NotNow => Conflict(new { error = "notNow" }),
        _ => StatusCode(StatusCodes.Status502BadGateway, new { error = "serverUnreachable" }),
    };

    private new JsonResult Json(object value) => new(value, GameplayConfig.Json);
}
