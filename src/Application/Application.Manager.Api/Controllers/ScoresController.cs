using Application.Manager.Api.Accounts;
using Library.Commons.Api.Attributes.Filters;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public sealed class ReportedScoreRequest
{
    public string? Name { get; set; }

    /// <summary>The account the snake played on; left out for a snake without one.</summary>
    public Guid? AccountId { get; set; }

    public long Score { get; set; }

    public static explicit operator ReportedScore(ReportedScoreRequest request) => new(request.Name ?? "", request.AccountId, request.Score);
}

public sealed class ScoresRequest
{
    public List<ReportedScoreRequest?>? Scores { get; set; }
}

/// <summary>Where a game server tells the best score of the lives that ended, for the score boards of the lobby (docs/ACHIEVEMENTS.md). API key.</summary>
[Route("scores")]
[ApiController]
public sealed class ScoresController(ScoreIntake intake) : Controller
{
    [HttpPost]
    [ApiKeyAuth]
    public IActionResult Report([FromBody] ScoresRequest request)
    {
        var scores = (request?.Scores ?? []).Where(score => score is not null).Select(score => (ReportedScore)score!).ToList();
        return Json(new { taken = intake.Take(scores) });
    }
}
