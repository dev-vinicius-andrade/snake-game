using System.Text.Json.Serialization;
using System.Net.Http.Headers;
using Application.Manager.Api.Accounts;
using Library.Commons.Api.Attributes.Filters;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>What a game server saw in one life of a signed-in player. Keys the manager does not know are ignored.</summary>
public sealed class StatsReportRequest
{
    /// <summary>A new guid per report: a report already applied is acknowledged without being applied again.</summary>
    public Guid? ReportId { get; set; }

    /// <summary>How much the life added, by <see cref="StatKeys"/> counter key; 0 to 1 000 000 each.</summary>
    public Dictionary<string, long>? Counters { get; set; }

    /// <summary>The best of the life, by <see cref="StatKeys"/> maximum key; 0 to 10 000 000 each.</summary>
    public Dictionary<string, long>? Maxima { get; set; }

    /// <summary>Coins rule mechanics gave in the life (docs/RULE_MECHANICS.md); left out when none. Paid within their caps whatever it says.</summary>
    public long? RuleCoins { get; set; }

    /// <summary>Experience rule mechanics gave in the life; left out when none. Paid within their caps whatever it says.</summary>
    public long? RuleXp { get; set; }
}

public sealed class StatsReportResponse
{
    /// <summary>The ids of the achievements the report unlocked.</summary>
    public List<string> Unlocked { get; set; } = [];

    /// <summary>The coins the report gave and what the account now has (docs/COSMETICS.md); null when it gave none to tell of.</summary>
    public CoinsEarnedResponse? Coins { get; set; }

    /// <summary>The experience the report gave and where the account now stands (docs/PROGRESSION.md); null when it gave none to tell of.</summary>
    public XpEarnedResponse? Xp { get; set; }

    public static implicit operator StatsReportResponse(UnlockedAchievements unlocked) => new()
    {
        Unlocked = [.. unlocked.Ids],
        Coins = unlocked.Coins is { } coins
            ? new CoinsEarnedResponse { Earned = coins.Earned, Balance = coins.Balance, Life = coins.Life, Achievements = coins.Achievements, Daily = coins.Daily, Rules = coins.Rules }
            : null,
        Xp = unlocked.Xp is { } xp
            ? new XpEarnedResponse
            {
                Earned = xp.Earned, Total = xp.Standing.Xp, Level = xp.Standing.Level, IntoLevel = xp.Standing.IntoLevel, ForNext = xp.Standing.ForNext,
                LeveledUp = xp.LeveledUp, Rules = xp.Rules,
            }
            : null,
    };
}

/// <summary>Where an account stands (docs/PROGRESSION.md). At the highest level <see cref="IntoLevel"/> and <see cref="ForNext"/> are 0.</summary>
public class ProgressResponse
{
    /// <summary>All the experience the account ever earned.</summary>
    public long Total { get; set; }

    public int Level { get; set; }

    /// <summary>Experience earned since the level was reached.</summary>
    public long IntoLevel { get; set; }

    /// <summary>Experience the level takes, from reaching it to the next.</summary>
    public long ForNext { get; set; }

    public static implicit operator ProgressResponse(Standing standing) => new()
    {
        Total = standing.Xp, Level = standing.Level, IntoLevel = standing.IntoLevel, ForNext = standing.ForNext,
    };
}

public sealed class XpEarnedResponse : ProgressResponse
{
    public long Earned { get; set; }

    /// <summary>Whether the report took the account to a new level.</summary>
    public bool LeveledUp { get; set; }

    /// <summary>The part of <see cref="Earned"/> that rule mechanics gave (docs/RULE_MECHANICS.md).</summary>
    public long Rules { get; set; }
}

public sealed class CoinsEarnedResponse
{
    public long Earned { get; set; }
    public long Balance { get; set; }

    /// <summary>What <see cref="Earned"/> is made of: the life itself, the achievements it unlocked, the first life of the day, the rule mechanics.</summary>
    public long Life { get; set; }
    public long Achievements { get; set; }
    public long Daily { get; set; }
    public long Rules { get; set; }
}

public sealed class UnlockedAchievementResponse
{
    public string Id { get; set; } = null!;
    public DateTimeOffset UnlockedAt { get; set; }

    public static implicit operator UnlockedAchievementResponse(UnlockedAchievement unlocked) => new()
    {
        Id = unlocked.Id,
        UnlockedAt = unlocked.UnlockedAt,
    };
}

public sealed class ProfileResponse
{
    public AccountResponse Account { get; set; } = null!;
    /// <summary>Every <see cref="StatKeys"/> key, 0 when never reported.</summary>
    public Dictionary<string, long> Stats { get; set; } = [];
    /// <summary>Earliest unlocked first.</summary>
    public List<UnlockedAchievementResponse> Achievements { get; set; } = [];

    /// <summary>The level of the account and how far it is into it (docs/PROGRESSION.md).</summary>
    public ProgressResponse Progress { get; set; } = new() { Level = 1, ForNext = XpRules.XpToReach(2) };

    public static implicit operator ProfileResponse(AccountProfile profile) => new()
    {
        Account = profile.Account,
        Stats = new Dictionary<string, long>(profile.Stats),
        Achievements = profile.Achievements.Select(unlocked => (UnlockedAchievementResponse)unlocked).ToList(),
    };
}

public sealed class AchievementTextResponse
{
    public string Name { get; set; } = null!;
    public string Description { get; set; } = null!;
}

/// <summary>One thing an achievement asks for: a stat that reaches a threshold.</summary>
public sealed class AchievementConditionResponse
{
    public string Stat { get; set; } = null!;
    public long Threshold { get; set; }

    public static implicit operator AchievementConditionResponse(AchievementCondition condition) => new() { Stat = condition.Stat, Threshold = condition.Threshold };

    /// <summary>Every condition of the entry, the first first; the one every client already reads as <c>stat</c> and <c>threshold</c> is the first.</summary>
    public static List<AchievementConditionResponse> Of(AchievementEntry entry) => entry.Conditions.Select(condition => (AchievementConditionResponse)condition).ToList();
}

public sealed class AchievementResponse
{
    public string Id { get; set; } = null!;
    /// <summary>A game-icons.net name such as game-icons:snake.</summary>
    public string Icon { get; set; } = null!;
    /// <summary>The <see cref="StatKeys"/> key that unlocks it.</summary>
    public string Stat { get; set; } = null!;
    /// <summary>Unlocked when the stat is at least this.</summary>
    public long Threshold { get; set; }
    /// <summary>The texts an administrator gave it, by language (<c>en</c>, <c>pt</c>). Empty for a built-in one: the site has those.</summary>
    public IReadOnlyDictionary<string, AchievementTextResponse> Texts { get; set; } = new Dictionary<string, AchievementTextResponse>();

    /// <summary>How hard it is, by design: <c>common</c>, <c>uncommon</c>, <c>rare</c>, <c>epic</c>, <c>legendary</c> or <c>unique</c> (one holder).</summary>
    public string Tier { get; set; } = null!;

    /// <summary>For a unique one: true when it belongs to whoever has the record and passes on, false when the first to get there keeps it.</summary>
    public bool Title { get; set; }

    /// <summary>
    /// Where the conditions are checked: <c>oneLife</c> (all of them in one single life). Left out for an achievement over all lives, which is every one that is not
    /// of one life: a client that does not know the field reads them as it always did.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Scope { get; set; }

    /// <summary>
    /// Everything it asks for, all of which must hold, the first one first (which is also <see cref="Stat"/> and <see cref="Threshold"/>). Left out when it asks
    /// for that one thing alone over all lives.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<AchievementConditionResponse>? Conditions { get; set; }

    public static implicit operator AchievementResponse(AchievementEntry entry) => new()
    {
        Tier = entry.EffectiveTier,
        Scope = entry.NeedsConditionsTable ? entry.Scope : null,
        Conditions = entry.NeedsConditionsTable ? AchievementConditionResponse.Of(entry) : null,
        Title = entry.Title && entry.IsUnique,
        Id = entry.Id,
        Icon = entry.Icon,
        Stat = entry.Stat,
        Threshold = entry.Threshold,
        Texts = (entry.Texts ?? new Dictionary<string, AchievementText>()).ToDictionary(text => text.Key, text => new AchievementTextResponse { Name = text.Value.Name, Description = text.Value.Description }),
    };
}

/// <summary>
/// Stats and achievements of signed-in players (docs/ACHIEVEMENTS.md): a game server reports a life (api key), a player reads its profile
/// (bearer device token), anyone lists the achievements.
/// </summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
public sealed class AccountStatsController(AchievementService achievements, AccountService accounts, ProgressionService? progression = null) : Controller
{
    private const string BearerScheme = "Bearer";

    [HttpPost("accounts/{id:guid}/stats")]
    [ApiKeyAuth]
    [ProducesResponseType(typeof(StatsReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status404NotFound)]
    public IActionResult Report(Guid id, [FromBody] StatsReportRequest request)
    {
        var result = achievements.Report(id, request.ReportId, request.Counters, request.Maxima, request.RuleCoins ?? 0, request.RuleXp ?? 0);
        return result.Succeeded ? Ok((StatsReportResponse)result.Value) : Refusal(result.Error);
    }

    [HttpGet("accounts/me/profile")]
    [ProducesResponseType(typeof(ProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status401Unauthorized)]
    public IActionResult Profile()
    {
        var account = accounts.Authenticate(BearerToken());
        var profile = account is null ? null : achievements.Profile(account.Id);
        if (profile is null) return Refusal(AccountErrors.InvalidToken);
        ProfileResponse response = profile;
        if (progression is not null) response.Progress = progression.StandingOf(profile.Account.Id);
        return Ok(response);
    }

    [HttpGet("achievements")]
    [ProducesResponseType(typeof(List<AchievementResponse>), StatusCodes.Status200OK)]
    public IActionResult ListAchievements() => Ok(achievements.Entries().Select(entry => (AchievementResponse)entry).ToList());

    private ObjectResult Refusal(string error) => StatusCode(StatusFor(error), new AccountErrorResponse { Error = error });

    private static int StatusFor(string error) => error switch
    {
        StatsErrors.UnknownAccount => StatusCodes.Status404NotFound,
        AccountErrors.InvalidToken => StatusCodes.Status401Unauthorized,
        _ => StatusCodes.Status400BadRequest,
    };

    private string? BearerToken()
    {
        var header = Request.Headers.Authorization.ToString();
        return AuthenticationHeaderValue.TryParse(header, out var value) && string.Equals(value.Scheme, BearerScheme, StringComparison.OrdinalIgnoreCase)
            ? value.Parameter
            : null;
    }
}
