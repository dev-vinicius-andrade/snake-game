using Application.Manager.Api.Accounts;
using Application.Manager.Api.Rooms;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public sealed class AchievementTextRequest
{
    public string? Name { get; set; }
    public string? Description { get; set; }
}

public sealed class AchievementConditionRequest
{
    public string? Stat { get; set; }
    public long Threshold { get; set; }
}

public sealed class AchievementRequest
{
    /// <summary>
    /// Everything it asks for, all of which must hold, at most 4. When given, it replaces <see cref="Stat"/> and <see cref="Threshold"/>: the first of them is the
    /// achievement's own stat and threshold (what every older client reads). Left out, the achievement asks for <see cref="Stat"/> at <see cref="Threshold"/> alone.
    /// </summary>
    public List<AchievementConditionRequest>? Conditions { get; set; }

    /// <summary><c>lifetime</c> (the totals of the account; the default) or <c>oneLife</c> (every condition in one single life).</summary>
    public string? Scope { get; set; }

    /// <summary>A game-icons.net name such as <c>game-icons:snake</c>.</summary>
    public string? Icon { get; set; }

    /// <summary>The key of the number that unlocks it (<see cref="StatKeys"/>).</summary>
    public string? Stat { get; set; }

    /// <summary>Unlocked when the stat is at least this.</summary>
    public long Threshold { get; set; }

    /// <summary>Off: nobody can unlock it and it is not listed. What was unlocked stays.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The name and description by language (<c>en</c>, <c>pt</c>). A language left out shows the site's own text, if it has one.</summary>
    public Dictionary<string, AchievementTextRequest>? Texts { get; set; }

    /// <summary>How hard it is (<see cref="AchievementTiers"/>). Left out: the tier the game has for this id, or common.</summary>
    public string? Tier { get; set; }

    /// <summary>For the unique tier, on a maximum: it belongs to whoever has the record, and passes on when that is beaten.</summary>
    public bool Title { get; set; }
}

/// <summary>The achievements of the game, changed from the admin page (docs/ACHIEVEMENTS.md). For administrators only.</summary>
[Route("admin/achievements")]
[ApiController]
[AdminAuth]
[Produces("application/json")]
public sealed class AdminAchievementsController(IAchievementCatalog catalog) : Controller
{
    /// <summary>Every achievement (the switched off ones too), the stats that can unlock one, and whether they can be changed at all.</summary>
    [HttpGet]
    public IActionResult List() => Ok(new
    {
        achievements = catalog.All().Select(entry => new
        {
            id = entry.Id,
            icon = entry.Icon,
            stat = entry.Stat,
            threshold = entry.Threshold,
            scope = entry.Scope,
            conditions = entry.Conditions.Select(condition => new { stat = condition.Stat, threshold = condition.Threshold }),
            enabled = entry.Enabled,
            tier = entry.EffectiveTier,
            title = entry.Title,
            texts = (entry.Texts ?? new Dictionary<string, AchievementText>()).ToDictionary(text => text.Key, text => new { name = text.Value.Name, description = text.Value.Description }),
        }),
        stats = StatKeys.Counters.Concat(StatKeys.Maxima),
        perLifeStats = StatKeys.PerLife,
        scopes = AchievementScopes.All,
        maxConditions = AchievementDefinition.MaxConditions,
        tiers = AchievementTiers.All,
        titleStats = StatKeys.Maxima,
        writable = catalog.IsWritable,
    });

    /// <summary>Adds the achievement, or changes the one with this id.</summary>
    [HttpPut("{id}")]
    public IActionResult Put(string id, [FromBody] AchievementRequest request)
    {
        var entry = AchievementAdmin.ToEntry(new AchievementEdit(id, request.Icon, request.Stat, request.Threshold, request.Enabled,
            request.Texts?.ToDictionary(text => text.Key, text => new AchievementText(text.Value?.Name ?? "", text.Value?.Description ?? "")),
            request.Tier, request.Title, request.Scope,
            request.Conditions?.Select(condition => new AchievementCondition(condition?.Stat ?? "", condition?.Threshold ?? 0)).ToList()));
        var saved = AchievementAdmin.Save(catalog, entry);
        return saved.Error switch
        {
            null => Ok(new { id = entry.Id }),
            AchievementErrors.ReadOnly or AchievementErrors.NeedsMigration => StatusCode(StatusCodes.Status409Conflict, Refusal(saved.Error)),
            _ => StatusCode(StatusCodes.Status400BadRequest, Refusal(saved.Error)),
        };
    }

    /// <summary>The code of what was refused and the same in plain words, for the page to show.</summary>
    private static object Refusal(string error) => new { error, message = AchievementRules.Explain(error) };

    /// <summary>Removes it. One that somebody unlocked cannot be removed (switch it off instead).</summary>
    [HttpDelete("{id}")]
    public IActionResult Delete(string id) => catalog.Delete(id) switch
    {
        AchievementChange.Deleted => NoContent(),
        AchievementChange.NotFound => StatusCode(StatusCodes.Status404NotFound, new { error = AchievementErrors.NotFound }),
        AchievementChange.InUse => StatusCode(StatusCodes.Status409Conflict, new { error = AchievementErrors.InUse }),
        _ => StatusCode(StatusCodes.Status409Conflict, new { error = AchievementErrors.ReadOnly }),
    };
}
