using Application.Manager.Api.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public sealed class LeaderboardEntryResponse
{
    /// <summary>1 for the highest score; players with the same score have the same rank.</summary>
    public int Rank { get; set; }

    /// <summary>The name other players see. Never the tag.</summary>
    public string Name { get; set; } = null!;

    public long Score { get; set; }

    /// <summary>The icon of the badge of the player (docs/ACHIEVEMENTS.md); left out without one.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Badge { get; set; }

    /// <summary>The id of the achievement the badge is, which the site names it by; left out without a badge.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BadgeId { get; set; }

    /// <summary>What <c>GET /players/{key}</c> is asked with to look at the player; left out for a snake without an account.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Player { get; set; }

    /// <summary>The level of the player (docs/PROGRESSION.md); left out for a snake without an account.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Level { get; set; }

    public static implicit operator LeaderboardEntryResponse(LeaderboardEntry entry) => new()
    {
        Rank = entry.Rank,
        Name = entry.Name,
        Score = entry.Score,
        Badge = entry.Badge,
        BadgeId = entry.BadgeId,
        Player = entry.Player,
        Level = entry.Level,
    };
}

public sealed class LeaderboardResponse
{
    /// <summary>Highest score first, at most <see cref="LeaderboardService.Size"/>.</summary>
    public List<LeaderboardEntryResponse> Entries { get; set; } = [];

    /// <summary>The same for today (UTC): highest first, at most <see cref="LeaderboardService.Size"/>.</summary>
    public List<LeaderboardEntryResponse> Today { get; set; } = [];
}

/// <summary>The highest scores of all time and of today, for the lobby (docs/ACHIEVEMENTS.md). Anyone may read it; nothing can be written through it.</summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
public sealed class LeaderboardController(LeaderboardService leaderboard) : Controller
{
    [HttpGet("leaderboard")]
    [ProducesResponseType(typeof(LeaderboardResponse), StatusCodes.Status200OK)]
    public IActionResult Top() => Ok(new LeaderboardResponse
    {
        Entries = leaderboard.Top().Select(entry => (LeaderboardEntryResponse)entry).ToList(),
        Today = leaderboard.Today().Select(entry => (LeaderboardEntryResponse)entry).ToList(),
    });
}
