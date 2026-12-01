using System.Net.Http.Headers;
using Application.Manager.Api.Accounts;
using Domain.Game.Rules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>One skill of the tree, as a client draws it (docs/PROGRESSION.md).</summary>
public sealed class SkillResponse
{
    public string Id { get; set; } = null!;

    /// <summary>The branch it is drawn in: <c>shooting</c>, <c>body</c> or <c>harvest</c>.</summary>
    public string Branch { get; set; } = null!;

    /// <summary>What it changes, by name: <c>Precision</c>, <c>FasterReload</c>, <c>ShotRange</c>, <c>Armor</c>, <c>Regeneration</c>, <c>EventResistance</c>, <c>Magnet</c>, <c>EfficientBoost</c>, <c>Plunder</c>.</summary>
    public string Effect { get; set; } = null!;

    /// <summary>What each rank adds in a room that counts skills in full: a share for the shares, world units for the magnet, points for regeneration.</summary>
    public double PerRank { get; set; }

    public int MaxRanks { get; set; }

    /// <summary>The skill that needs <see cref="RequiresRank"/> ranks first. Left out for one that needs nothing.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Requires { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? RequiresRank { get; set; }

    public static implicit operator SkillResponse(SkillDefinition skill) => new()
    {
        Id = skill.Id,
        Branch = skill.Branch,
        Effect = skill.Effect.ToString(),
        PerRank = skill.PerRank,
        MaxRanks = skill.MaxRanks,
        Requires = skill.Requires,
        RequiresRank = skill.Requires is null ? null : skill.RequiresRank,
    };
}

/// <summary>The tree as anyone sees it: its skills, and the points a level gives.</summary>
public class SkillTreeResponse
{
    /// <summary>Points for each level past the first.</summary>
    public int PointsPerLevel { get; set; }

    public List<SkillResponse> Skills { get; set; } = [];
}

/// <summary>The tree with where the signed-in account stands in it.</summary>
public sealed class SkillSheetResponse : SkillTreeResponse
{
    public int Level { get; set; }

    /// <summary>All the points the level gives.</summary>
    public int Points { get; set; }

    public int Spent { get; set; }

    /// <summary>Points left to spend.</summary>
    public int Free { get; set; }

    /// <summary>The ranks of the skills the account put points in, by id; a skill with none is left out.</summary>
    public Dictionary<string, int> Ranks { get; set; } = [];
}

/// <summary>
/// The skill tree (docs/PROGRESSION.md): anyone reads it; a signed-in player (bearer device token) reads where it stands, spends a point and
/// takes them all back. Nobody is ever told the skills of another account.
/// </summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
public sealed class SkillsController(SkillService skills, AccountService accounts) : Controller
{
    private const string BearerScheme = "Bearer";

    [HttpGet("skills")]
    [ProducesResponseType(typeof(SkillTreeResponse), StatusCodes.Status200OK)]
    public IActionResult Tree() => Ok(new SkillTreeResponse { PointsPerLevel = skills.Tree.PointsPerLevel, Skills = SkillsOfTree() });

    [HttpGet("accounts/me/skills")]
    [ProducesResponseType(typeof(SkillSheetResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status401Unauthorized)]
    public IActionResult Sheet()
        => Account() is { } account ? Ok(Response(skills.SheetOf(account.Id))) : Refusal(AccountErrors.InvalidToken);

    [HttpPost("accounts/me/skills/{id}/spend")]
    [ProducesResponseType(typeof(SkillSheetResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status409Conflict)]
    public IActionResult Spend(string id)
    {
        if (Account() is not { } account) return Refusal(AccountErrors.InvalidToken);
        var result = skills.Spend(account.Id, id);
        return result.Succeeded ? Ok(Response(result.Value)) : Refusal(result.Error);
    }

    [HttpPost("accounts/me/skills/reset")]
    [ProducesResponseType(typeof(SkillSheetResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status401Unauthorized)]
    public IActionResult Reset()
        => Account() is { } account ? Ok(Response(skills.Reset(account.Id))) : Refusal(AccountErrors.InvalidToken);

    private List<SkillResponse> SkillsOfTree() => skills.Tree.Skills.Select(skill => (SkillResponse)skill).ToList();

    private SkillSheetResponse Response(SkillSheet sheet) => new()
    {
        PointsPerLevel = skills.Tree.PointsPerLevel,
        Skills = SkillsOfTree(),
        Level = sheet.Standing.Level,
        Points = sheet.Points,
        Spent = sheet.Spent,
        Free = sheet.Free,
        Ranks = sheet.Ranks.Where(pair => pair.Value > 0).ToDictionary(pair => pair.Key, pair => pair.Value),
    };

    private ObjectResult Refusal(string error) => StatusCode(error switch
    {
        AccountErrors.InvalidToken => StatusCodes.Status401Unauthorized,
        SkillErrors.UnknownSkill => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status409Conflict,
    }, new AccountErrorResponse { Error = error });

    private Account? Account()
    {
        var header = Request.Headers.Authorization.ToString();
        var token = AuthenticationHeaderValue.TryParse(header, out var value) && string.Equals(value.Scheme, BearerScheme, StringComparison.OrdinalIgnoreCase)
            ? value.Parameter
            : null;
        return accounts.Authenticate(token);
    }
}
