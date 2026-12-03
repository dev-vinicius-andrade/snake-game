using System.Net;
using System.Text.Json;
using Library.Commons.Game.Domain.Entities;

namespace Application.Game.Server.Stats;

/// <summary>The body of <c>POST /accounts/{id}/stats</c> (docs/ACHIEVEMENTS.md).</summary>
public sealed class StatsReportBody
{
    public Guid ReportId { get; set; }
    public Dictionary<string, long> Counters { get; set; } = [];
    public Dictionary<string, long> Maxima { get; set; } = [];

    /// <summary>Coins the rule mechanics gave in the life (docs/RULE_MECHANICS.md); left out when none. A manager that does not know them ignores them.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? RuleCoins { get; set; }

    /// <summary>Experience the rule mechanics gave in the life; left out when none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? RuleXp { get; set; }

    public static implicit operator StatsReportBody(LifeStatsReport report) => new()
    {
        ReportId = report.ReportId,
        Counters = new Dictionary<string, long>(report.Counters),
        Maxima = new Dictionary<string, long>(report.Maxima),
        RuleCoins = report.RuleCoins > 0 ? report.RuleCoins : null,
        RuleXp = report.RuleXp > 0 ? report.RuleXp : null,
    };
}

/// <summary>The answer of <c>POST /accounts/{id}/stats</c>.</summary>
public sealed class StatsAnswerBody
{
    public List<string>? Unlocked { get; set; }

    /// <summary>The coins the report gave (docs/COSMETICS.md). A manager that does not know coins leaves it out.</summary>
    public CoinsAnswerBody? Coins { get; set; }

    /// <summary>The experience the report gave (docs/PROGRESSION.md). A manager that does not know experience leaves it out.</summary>
    public XpAnswerBody? Xp { get; set; }
}

public sealed class XpAnswerBody
{
    public long Earned { get; set; }
    public long Total { get; set; }
    public int Level { get; set; }
    public long IntoLevel { get; set; }
    public long ForNext { get; set; }
    public bool LeveledUp { get; set; }

    /// <summary>The part of <see cref="Earned"/> rule mechanics gave (docs/RULE_MECHANICS.md); 0 from a manager that does not say.</summary>
    public long Rules { get; set; }
}

public sealed class CoinsAnswerBody
{
    public long Earned { get; set; }
    public long Balance { get; set; }
    public long Life { get; set; }
    public long Achievements { get; set; }
    public long Daily { get; set; }

    /// <summary>The part of <see cref="Earned"/> rule mechanics gave (docs/RULE_MECHANICS.md); 0 from a manager that does not say.</summary>
    public long Rules { get; set; }
}

/// <summary>
/// Posts reports to the manager with the named <see cref="HttpClientName"/> client: the manager's address and the api key the game server
/// already uses toward it. 2xx: accepted, with what it unlocked. 404 and other 4xx (not 408 or 429): refused for good. The rest: failed.
/// </summary>
public sealed class ManagerAccountStatsClient(IHttpClientFactory clients) : IAccountStatsClient
{
    public const string HttpClientName = "manager-account-stats";

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public async Task<StatsDelivery> SendAsync(Guid accountId, LifeStatsReport report, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        try
        {
            using var response = await clients.CreateClient(HttpClientName)
                .PostAsJsonAsync($"accounts/{accountId}/stats", (StatsReportBody)report, WebJson, cancellationToken);
            return await ReadAsync(response, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return StatsDelivery.Failed;
        }
    }

    private static async Task<StatsDelivery> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return await AcceptedAsync(response, cancellationToken);
        return IsRefusedForGood(response.StatusCode) ? StatsDelivery.Refused : StatsDelivery.Failed;
    }

    private static async Task<StatsDelivery> AcceptedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var answer = await response.Content.ReadFromJsonAsync<StatsAnswerBody>(WebJson, cancellationToken);
            return StatsDelivery.Accepted(
                answer?.Unlocked?.Where(id => !string.IsNullOrWhiteSpace(id)).ToList() ?? [],
                answer?.Coins is { } coins ? new CoinsGiven(coins.Earned, coins.Balance, coins.Life, coins.Achievements, coins.Daily, coins.Rules) : null,
                answer?.Xp is { Level: >= 1 } xp ? new XpGiven(xp.Earned, xp.Total, xp.Level, xp.IntoLevel, xp.ForNext, xp.LeveledUp, xp.Rules) : null);
        }
        catch (JsonException)
        {
            return StatsDelivery.Accepted([]);
        }
    }

    private static bool IsRefusedForGood(HttpStatusCode status)
        => (int)status is >= 400 and < 500 && status is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests);
}
