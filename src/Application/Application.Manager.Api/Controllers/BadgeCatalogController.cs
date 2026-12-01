using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using Application.Manager.Api.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public sealed class BadgeResponse
{
    public string Id { get; set; } = null!;

    /// <summary>A game-icons.net name such as game-icons:snake.</summary>
    public string Icon { get; set; } = null!;

    /// <summary>The stat key that unlocks it.</summary>
    public string Stat { get; set; } = null!;

    /// <summary>Unlocked when the stat is at least this.</summary>
    public long Threshold { get; set; }

    /// <summary>The texts an administrator gave it, by language. Empty for a built-in one: the site has those.</summary>
    public IReadOnlyDictionary<string, AchievementTextResponse> Texts { get; set; } = new Dictionary<string, AchievementTextResponse>();

    /// <summary>How hard it is, by design: <c>common</c> up to <c>legendary</c>, or <c>unique</c> (one holder). The colour of the badge.</summary>
    public string Tier { get; set; } = null!;

    /// <summary>For a unique one: true when it belongs to whoever has the record and passes on.</summary>
    public bool Title { get; set; }

    /// <summary><c>oneLife</c> when every condition must be met in one single life; left out for an achievement over all lives.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Scope { get; set; }

    /// <summary>Everything it asks for, all of which must hold, the first one first (which is also <see cref="Stat"/> and <see cref="Threshold"/>); left out when it is that one thing alone.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<AchievementConditionResponse>? Conditions { get; set; }

    /// <summary>How many players hold it.</summary>
    public int Holders { get; set; }

    /// <summary>When the caller unlocked it; left out when the caller does not hold it, or is not signed in.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? UnlockedAt { get; set; }

    public static implicit operator BadgeResponse(ListedBadge badge)
    {
        AchievementResponse achievement = badge.Entry;
        return new BadgeResponse
        {
            Id = achievement.Id,
            Icon = achievement.Icon,
            Stat = achievement.Stat,
            Threshold = achievement.Threshold,
            Scope = achievement.Scope,
            Conditions = achievement.Conditions,
            Texts = achievement.Texts,
            Tier = achievement.Tier,
            Title = achievement.Title,
            Holders = badge.Holders,
            UnlockedAt = badge.UnlockedAt,
        };
    }
}

public sealed class BadgesResponse
{
    /// <summary>How many players there are: what <see cref="BadgeResponse.Holders"/> is a share of.</summary>
    public int Players { get; set; }

    /// <summary>True when the call came with the token of an account: only then can a badge be held.</summary>
    public bool SignedIn { get; set; }

    /// <summary>The id of the badge the caller wears; left out when it has none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Worn { get; set; }

    /// <summary>Every badge, in the order of the game.</summary>
    public List<BadgeResponse> Badges { get; set; } = [];
}

/// <summary>
/// Every badge of the game, for anyone to look at (docs/ACHIEVEMENTS.md), with how many players hold each. With the bearer token of an
/// account, also which ones that account holds. A token that is not one is no error: the answer is the one a guest gets.
/// </summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
public sealed class BadgeCatalogController(BadgeCatalog catalog, AccountService accounts) : Controller
{
    private const string BearerScheme = "Bearer";

    [HttpGet("badges")]
    [ProducesResponseType(typeof(BadgesResponse), StatusCodes.Status200OK)]
    public IActionResult List()
    {
        var account = accounts.Authenticate(BearerToken());
        var list = catalog.For(account?.Id);
        return Ok(new BadgesResponse
        {
            Players = list.Players,
            SignedIn = account is not null,
            Worn = list.Worn,
            Badges = list.Badges.Select(badge => (BadgeResponse)badge).ToList(),
        });
    }

    private string? BearerToken()
    {
        var header = Request.Headers.Authorization.ToString();
        return AuthenticationHeaderValue.TryParse(header, out var value) && string.Equals(value.Scheme, BearerScheme, StringComparison.OrdinalIgnoreCase)
            ? value.Parameter
            : null;
    }
}
