using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// The game styles (docs/GAME_STYLES.md): named configurations of the whole game kept as files in the repository, read live from GitHub, listed, compared with
/// the config in force, applied and exported. Same auth as <c>/admin/gameplay</c>. Applying goes through the settings service as a preset does (one change, on
/// <c>expectedRevision</c>, 409 when it moved on, logged as <c>apply_game_style</c>); settings marked owner only are never shown to anyone but the owner, nor
/// changed by anyone else's apply. GitHub is only asked by these routes, never by any other: when it does not answer, the last styles read are answered as stale.
/// </summary>
[Route("admin/gameplay/styles")]
[ApiController]
[AdminAuth]
public class AdminGameStylesController(GameStyles styles) : Controller
{
    public sealed record ApplyStyleBody(JsonElement? ExpectedRevision, string? Sha);

    /// <summary><c>{ source, fetchedAt, stale, note, styles: [{ id, name: { en, pt }, description: { en, pt }, valid, errors, sha }] }</c>.</summary>
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) => Ok(ListBody(await styles.ListAsync(IsOwner, cancellationToken)));

    /// <summary>Drops the cache and reads the folder again: answers as the list.</summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken) => Ok(ListBody(await styles.RefreshAsync(IsOwner, cancellationToken)));

    /// <summary>
    /// The config in force as a style file to commit to <c>game-styles/&lt;id&gt;.json</c>: every setting the caller sees (owner-only ones for the owner
    /// alone) and the rule mechanics. 400 <c>{ errors }</c> for a bad id, name or description.
    /// </summary>
    [HttpGet("export")]
    public IActionResult Export([FromQuery] string? id, [FromQuery] string? nameEn, [FromQuery] string? namePt, [FromQuery] string? descriptionEn,
        [FromQuery] string? descriptionPt)
    {
        var (text, errors) = styles.Export(IsOwner, id, nameEn, namePt, descriptionEn, descriptionPt);
        return text is null ? BadRequest(new { errors = errors.Select(AdminGameSettingsController.ErrorBody) }) : Content(text, "application/json");
    }

    /// <summary>The style with what applying it would change (<c>diff</c>); 404 <c>{ error: "unknownStyle" }</c>.</summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken)
        => await styles.GetAsync(id, IsOwner, cancellationToken) is { } view ? Ok(ViewBody(view)) : NotFound(new { error = "unknownStyle" });

    /// <summary>
    /// Applies the style as one change on <c>expectedRevision</c>: 200 as PATCH plus <c>ruleMechanics</c> (what happened to them, one line per rule); 400
    /// <c>{ errors }</c> when the style does not hold up or the change is refused; 404 <c>{ error: "unknownStyle" }</c>; 409
    /// <c>{ error: "revisionChanged", revision }</c>, or <c>{ error: "styleChanged", sha }</c> when <c>sha</c> was sent and the file changed since.
    /// </summary>
    [HttpPost("{id}/apply")]
    public async Task<IActionResult> Apply(string id, [FromBody] ApplyStyleBody? body, CancellationToken cancellationToken)
    {
        var applied = await styles.ApplyAsync(id, AdminGameSettingsController.RevisionOf(body?.ExpectedRevision), body?.Sha, Actor, IsOwner, cancellationToken);
        if (applied.Status == GameStyleApplyStatus.NotFound) return NotFound(new { error = "unknownStyle" });
        if (applied.Status == GameStyleApplyStatus.StyleChanged) return Conflict(new { error = "styleChanged", sha = applied.Sha });
        if (applied.Outcome is not { } outcome) return BadRequest(new { errors = applied.Plan!.Errors.Select(AdminGameSettingsController.ErrorBody) });
        return outcome.Status switch
        {
            GameSettingsStatus.Saved => Ok(new
            {
                revision = outcome.State!.Revision, values = outcome.State.Values, defaults = outcome.State.Defaults, skipped = Array.Empty<object>(),
                ruleMechanics = outcome.RuleLines,
            }),
            GameSettingsStatus.RevisionChanged => Conflict(new { error = "revisionChanged", revision = outcome.Revision }),
            _ => BadRequest(new { errors = styles.Hide(outcome.Errors, IsOwner).Select(AdminGameSettingsController.ErrorBody) }),
        };
    }

    internal static object ListBody(GameStylesList list) => new
    {
        source = list.Source, fetchedAt = list.FetchedAt, stale = list.Stale, note = list.Note,
        styles = list.Styles.Select(SummaryBody),
    };

    internal static object SummaryBody(GameStyleSummary style) => new
    {
        id = style.Id, name = TextBody(style.Name), description = TextBody(style.Description), valid = style.Valid,
        errors = style.Errors.Select(AdminGameSettingsController.ErrorBody), sha = style.Sha,
    };

    internal static object ViewBody(GameStyleView view) => new
    {
        style = SummaryBody(view.Summary),
        settings = view.Settings,
        ruleMechanics = view.RuleMechanics is null ? (JsonElement?)null : JsonSerializer.SerializeToElement(view.RuleMechanics, GameplayConfig.Json),
        diff = view.Diff is { } diff ? DiffBody(diff) : null,
        stale = view.Stale, fetchedAt = view.FetchedAt,
    };

    internal static object DiffBody(GameStyleDiff diff) => new
    {
        revision = diff.Revision, settingsChanged = diff.SettingsChanged,
        settings = diff.Settings.Select(change => new { key = change.Key, old = change.Old, @new = change.New }),
        rulesAdded = diff.RulesAdded, rulesRemoved = diff.RulesRemoved, rulesChanged = diff.RulesChanged,
        errors = diff.Errors.Select(AdminGameSettingsController.ErrorBody), ownerOnlyKept = diff.OwnerOnlyKept,
    };

    private static object TextBody(GameStyleText text) => new { en = text.En, pt = text.Pt };

    private bool IsOwner => AdminAuth.IsOwner(HttpContext);

    private GameSettingsActor Actor => new(GameSettingsChannels.Admin, IsOwner ? "owner" : "admin");
}
