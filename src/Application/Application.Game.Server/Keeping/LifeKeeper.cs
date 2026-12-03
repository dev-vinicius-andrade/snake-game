using System.Net;
using System.Text.Json;
using Domain.Game.Keeping;
using Domain.Game.Stats;
using Library.Commons.Api.Contants;
using Library.Commons.Entities.Configurations;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Keeping;

/// <summary>The report a kept life sends for its account if it never comes back (the shape of a stats report).</summary>
public sealed class KeptLifeReportBody
{
    public Guid ReportId { get; set; }
    public Dictionary<string, long> Counters { get; set; } = [];
    public Dictionary<string, long> Maxima { get; set; } = [];

    /// <summary>Coins the rule mechanics gave in the life (docs/RULE_MECHANICS.md); left out when none, as in a stats report.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? RuleCoins { get; set; }

    /// <summary>Experience the rule mechanics gave in the life; left out when none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? RuleXp { get; set; }

    public static KeptLifeReportBody? Of(LifeStatsReport? report) => report is null
        ? null
        : new KeptLifeReportBody
        {
            ReportId = report.ReportId, Counters = new(report.Counters), Maxima = new(report.Maxima),
            RuleCoins = report.RuleCoins > 0 ? report.RuleCoins : null, RuleXp = report.RuleXp > 0 ? report.RuleXp : null,
        };
}

/// <summary>The body of <c>POST /kept-lives</c> at the manager.</summary>
public sealed record KeptLifeBody(string Owner, string Origin, string Kind, string Document, Guid? AccountId, KeptLifeReportBody? AbandonReport);

/// <summary>Where kept lives are held: the manager (docs/GAME_DESIGN.md, 5c). It must outlive this server, so memory here is not enough.</summary>
public interface IKeptLivesClient
{
    /// <summary>True when the manager kept it.</summary>
    Task<bool> KeepAsync(KeptLifeBody body, CancellationToken cancellationToken = default);

    /// <summary>The owner's kept life that may come back here, taken once; null when there is none or the manager cannot answer.</summary>
    Task<string?> TakeAsync(string owner, string origin, CancellationToken cancellationToken = default);

    /// <summary>Whether the owner has a life waiting; false when there is none or the manager cannot answer.</summary>
    Task<bool> WaitingAsync(string owner, CancellationToken cancellationToken = default);
}

/// <summary>Speaks to the manager with the address and api key the game server already uses toward it.</summary>
public sealed class ManagerKeptLivesClient(IHttpClientFactory clients) : IKeptLivesClient
{
    public const string HttpClientName = "manager-kept-lives";

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private sealed record TakeAnswer(string? Document);

    public async Task<bool> KeepAsync(KeptLifeBody body, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await clients.CreateClient(HttpClientName).PostAsJsonAsync("kept-lives", body, WebJson, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public async Task<string?> TakeAsync(string owner, string origin, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await clients.CreateClient(HttpClientName).PostAsJsonAsync("kept-lives/take", new { owner, origin }, WebJson, cancellationToken);
            if (response.StatusCode != HttpStatusCode.OK) return null;
            return (await response.Content.ReadFromJsonAsync<TakeAnswer>(WebJson, cancellationToken))?.Document;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private sealed record PeekAnswer(bool Waiting);

    public async Task<bool> WaitingAsync(string owner, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await clients.CreateClient(HttpClientName).PostAsJsonAsync("kept-lives/peek", new { owner }, WebJson, cancellationToken);
            if (!response.IsSuccessStatusCode) return false;
            return (await response.Content.ReadFromJsonAsync<PeekAnswer>(WebJson, cancellationToken))?.Waiting == true;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public static IServiceCollection Register(IServiceCollection services, ApiIntegrationConfiguration manager)
    {
        services.AddHttpClient(HttpClientName, client =>
        {
            client.BaseAddress = new Uri(manager.BaseUrl);
            client.DefaultRequestHeaders.Add(AuthConstants.ApiKeyHeaderName, manager.ApiKey);
            client.Timeout = TimeSpan.FromSeconds(3);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            ClientCertificateOptions = ClientCertificateOption.Manual,
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
        });
        services.AddSingleton<IKeptLivesClient, ManagerKeptLivesClient>();
        return services;
    }
}

/// <summary>
/// Puts lives into keeping at the manager and takes them back (docs/GAME_DESIGN.md, 5c). A life the manager could not keep (it is down, its database
/// has no table) ends as a life that left always did: its report is sent with the stats, so nothing is earned twice and nothing is lost.
/// </summary>
public sealed class LifeKeeper(IKeptLivesClient client, TimeProvider time, IStatsReporter? stats = null, ILogger<LifeKeeper>? logger = null)
{
    public static string KindOf(KeepReason reason) => reason switch
    {
        KeepReason.Restart => "restart",
        KeepReason.Paused => "paused",
        _ => "dropped",
    };

    /// <summary>Hands the life to the manager, trying again until <paramref name="giveUpAfter"/> has passed. True when it was kept.</summary>
    public async Task<bool> DepositAsync(Departure departure, TimeSpan? giveUpAfter = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departure);
        var body = new KeptLifeBody(departure.Owner, departure.Origin, KindOf(departure.Reason), KeptLifeCodec.Write(departure.Life), departure.AccountId,
            departure.AccountId is null ? null : KeptLifeReportBody.Of(departure.AbandonReport));
        var deadline = time.GetUtcNow() + (giveUpAfter ?? TimeSpan.Zero);
        while (true)
        {
            if (await client.KeepAsync(body, cancellationToken)) return true;
            if (time.GetUtcNow() >= deadline || cancellationToken.IsCancellationRequested) break;
            await Task.Delay(TimeSpan.FromSeconds(1), time, cancellationToken).ContinueWith(_ => { }, TaskScheduler.Default);
        }
        EndAsALifeThatLeft(departure.AccountId, departure.AbandonReport);
        return false;
    }

    /// <summary>The kept life of <paramref name="owner"/> that may come back here; null when none, or it cannot be read (it is then dropped whole).</summary>
    public async Task<KeptLife?> TakeAsync(string owner, string origin, CancellationToken cancellationToken = default)
    {
        var document = await client.TakeAsync(owner, origin, cancellationToken);
        if (document is null) return null;
        var life = KeptLifeCodec.TryRead(document);
        if (life is null) logger?.LogWarning("A kept life could not be read by this build and was dropped; the player starts fresh");
        return life;
    }

    /// <summary>Whether the owner already has a life waiting, which a step away would replace.</summary>
    public Task<bool> WaitingAsync(string owner, CancellationToken cancellationToken = default) => client.WaitingAsync(owner, cancellationToken);

    /// <summary>A life taken for a join that then failed goes back into keeping as it was.</summary>
    public async Task PutBackAsync(string owner, string origin, KeptLife life, Guid? accountId, CancellationToken cancellationToken = default)
    {
        var report = accountId is not null && life.Stats is { } state ? LifeStats.Resume(state, time.GetUtcNow()).Finish(time.GetUtcNow(), Guid.NewGuid()) : null;
        var body = new KeptLifeBody(owner, origin, KindOf(KeepReason.Dropped), KeptLifeCodec.Write(life), accountId, KeptLifeReportBody.Of(report));
        if (!await client.KeepAsync(body, cancellationToken)) EndAsALifeThatLeft(accountId, report);
    }

    private void EndAsALifeThatLeft(Guid? accountId, LifeStatsReport? report)
    {
        logger?.LogWarning("A life could not be kept; it ended as a snake that left");
        if (accountId is Guid account && report is not null) stats?.Report(account, report);
    }
}
