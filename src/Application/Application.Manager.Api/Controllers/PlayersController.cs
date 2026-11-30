using System.Text.Json.Serialization;
using Application.Manager.Api.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public class PlayerSummaryResponse
{
    /// <summary>What <c>GET /players/{key}</c> is asked with.</summary>
    public string Key { get; set; } = null!;

    /// <summary>1 for the highest best score; players with the same score have the same rank.</summary>
    public int Rank { get; set; }

    public string Name { get; set; } = null!;

    public long Score { get; set; }

    /// <summary>How many achievements the player unlocked.</summary>
    public int Achievements { get; set; }

    /// <summary>The level of the player (docs/PROGRESSION.md), from 1.</summary>
    public int Level { get; set; } = 1;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Badge { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BadgeId { get; set; }

    protected void Fill(PlayerSummary summary)
    {
        Key = summary.Key;
        Rank = summary.Rank;
        Name = summary.Name;
        Score = summary.Score;
        Achievements = summary.Achievements;
        Level = summary.Level;
        Badge = summary.Badge?.Icon;
        BadgeId = summary.Badge?.Id;
    }

    public static implicit operator PlayerSummaryResponse(PlayerSummary summary)
    {
        var response = new PlayerSummaryResponse();
        response.Fill(summary);
        return response;
    }
}

public sealed class PlayersResponse
{
    /// <summary>How many players there are (with the text looked for in their name, when one was given).</summary>
    public int Total { get; set; }

    public int Page { get; set; }

    public int PageSize { get; set; }

    public List<PlayerSummaryResponse> Players { get; set; } = [];

    public static implicit operator PlayersResponse(PlayerPage page) => new()
    {
        Total = page.Total,
        Page = page.Page,
        PageSize = page.PageSize,
        Players = page.Players.Select(player => (PlayerSummaryResponse)player).ToList(),
    };
}

public sealed class PlayerResponse : PlayerSummaryResponse
{
    /// <summary>When the player first played with an account.</summary>
    public DateTimeOffset Since { get; set; }

    public Dictionary<string, long> Stats { get; set; } = [];

    /// <summary>What the player unlocked, and when.</summary>
    public List<UnlockedAchievementResponse> Unlocked { get; set; } = [];

    public static implicit operator PlayerResponse(PlayerDetail detail)
    {
        var response = new PlayerResponse
        {
            Since = detail.Since,
            Stats = detail.Stats.ToDictionary(stat => stat.Key, stat => stat.Value),
            Unlocked = detail.Achievements.Select(unlocked => (UnlockedAchievementResponse)unlocked).ToList(),
        };
        response.Fill(detail.Summary);
        return response;
    }
}

/// <summary>
/// The players of the game and what each did, for anyone to look at (docs/ACHIEVEMENTS.md). Read only. Nothing in the answers is an account
/// id, a tag or anything to sign in with.
/// </summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
public sealed class PlayersController(PlayerDirectory players) : Controller
{
    [HttpGet("players")]
    [ProducesResponseType(typeof(PlayersResponse), StatusCodes.Status200OK)]
    public IActionResult List([FromQuery] int page = 1, [FromQuery] int pageSize = PlayerDirectory.DefaultPageSize, [FromQuery] string? q = null)
        => Ok((PlayersResponse)players.Page(page, pageSize, q));

    [HttpGet("players/{key}")]
    [ProducesResponseType(typeof(PlayerResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult One(string key)
        => players.Find(key) is { } player ? Ok((PlayerResponse)player) : NotFound();
}
