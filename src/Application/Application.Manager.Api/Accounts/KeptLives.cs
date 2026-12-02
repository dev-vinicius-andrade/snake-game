using System.Text.Json;
using Domain.Game.Keeping;

namespace Application.Manager.Api.Accounts;

/// <summary>How long the manager keeps a life (docs/GAME_DESIGN.md, 5c and 5d), from <c>KeptLives:KeepMinutes</c> and <c>KeptLives:PausedHours</c>.</summary>
public sealed record KeptLifeOptions
{
    public const string SectionName = "KeptLives";

    /// <summary>Minutes a life lost to a dropped connection or a restart of the server is kept (10; 1 to 120).</summary>
    public int KeepMinutes { get; init; } = 10;

    /// <summary>Hours a life the player put away on purpose is kept (24; 1 to 168).</summary>
    public int PausedHours { get; init; } = 24;

    public TimeSpan KeepFor(string kind) => kind == KeptLifeKinds.Paused
        ? TimeSpan.FromHours(Math.Clamp(PausedHours, 1, 168))
        : TimeSpan.FromMinutes(Math.Clamp(KeepMinutes, 1, 120));
}

/// <summary>Why a life is in keeping, as the manager stores it.</summary>
public static class KeptLifeKinds
{
    public const string Dropped = "dropped";
    public const string Restart = "restart";
    public const string Paused = "paused";

    public static readonly IReadOnlyList<string> All = [Dropped, Restart, Paused];
}

/// <summary>What became of a kept life. Only <see cref="Kept"/> can still be taken.</summary>
public enum KeptOutcome
{
    Kept = 0,
    Taken = 1,
    Expired = 2,
    Replaced = 3,
    Discarded = 4,
}

/// <summary>One kept life as the store has it. <see cref="Document"/> is the kept life as the game server wrote it; nobody else ever reads it whole.</summary>
public sealed record KeptLifeRecord(
    Guid Id, string Owner, string Origin, string Kind, string Document, Guid? AccountId, string? AbandonReport, DateTimeOffset KeptAt, DateTimeOffset ExpiresAt);

/// <summary>A life waiting for its owner, as the lobby shows it. <see cref="Room"/> is the private room it can only come back into, or null for any open room.</summary>
public sealed record WaitingLife(long Score, int Perks, string Kind, DateTimeOffset KeptUntil, Guid? Room);

/// <summary>Counts for the MCP tool: no names, no owners.</summary>
public sealed record KeptLifeCounts(IReadOnlyDictionary<string, int> InKeeping, int GivenBack, int Expired);

/// <summary>Where kept lives are held: the database, or memory without one.</summary>
public interface IKeptLifeStore
{
    void Add(KeptLifeRecord record);

    /// <summary>The lives of the owner still in keeping (not taken, not ended), newest first. Expired ones are in it until they are ended.</summary>
    IReadOnlyList<KeptLifeRecord> Open(string owner);

    /// <summary>Ends a life still in keeping with <paramref name="outcome"/>. False when it had already ended (taken by somebody else a moment ago): one end only.</summary>
    bool End(Guid id, KeptOutcome outcome, DateTimeOffset at);

    /// <summary>Lives in keeping whose time is up, oldest first, at most <paramref name="max"/>.</summary>
    IReadOnlyList<KeptLifeRecord> Due(DateTimeOffset now, int max);

    /// <summary>Lives in keeping now by kind, and how many were taken and how many expired since <paramref name="since"/>.</summary>
    KeptLifeCounts Count(DateTimeOffset now, DateTimeOffset since);

    /// <summary>Forgets lives that ended before <paramref name="before"/>. Answers how many.</summary>
    int Prune(DateTimeOffset before);
}

/// <summary>Kept lives in memory, gone when the manager restarts: what a manager without a database has.</summary>
public sealed class MemoryKeptLifeStore : IKeptLifeStore
{
    private sealed record Entry(KeptLifeRecord Record, KeptOutcome Outcome, DateTimeOffset? EndedAt);

    private readonly List<Entry> _entries = [];
    private readonly object _lock = new();

    public void Add(KeptLifeRecord record)
    {
        lock (_lock) _entries.Add(new Entry(record, KeptOutcome.Kept, null));
    }

    public IReadOnlyList<KeptLifeRecord> Open(string owner)
    {
        lock (_lock) return _entries.Where(entry => entry.Outcome == KeptOutcome.Kept && entry.Record.Owner == owner).Select(entry => entry.Record).OrderByDescending(record => record.KeptAt).ToList();
    }

    public bool End(Guid id, KeptOutcome outcome, DateTimeOffset at)
    {
        lock (_lock)
        {
            var index = _entries.FindIndex(entry => entry.Record.Id == id);
            if (index < 0 || _entries[index].Outcome != KeptOutcome.Kept) return false;
            _entries[index] = _entries[index] with { Outcome = outcome, EndedAt = at };
            return true;
        }
    }

    public IReadOnlyList<KeptLifeRecord> Due(DateTimeOffset now, int max)
    {
        lock (_lock) return _entries.Where(entry => entry.Outcome == KeptOutcome.Kept && entry.Record.ExpiresAt <= now).Select(entry => entry.Record).OrderBy(record => record.ExpiresAt).Take(max).ToList();
    }

    public KeptLifeCounts Count(DateTimeOffset now, DateTimeOffset since)
    {
        lock (_lock)
        {
            var inKeeping = KeptLifeKinds.All.ToDictionary(kind => kind,
                kind => _entries.Count(entry => entry.Outcome == KeptOutcome.Kept && entry.Record.Kind == kind && entry.Record.ExpiresAt > now));
            return new KeptLifeCounts(inKeeping,
                _entries.Count(entry => entry.Outcome == KeptOutcome.Taken && entry.EndedAt >= since),
                _entries.Count(entry => entry.Outcome == KeptOutcome.Expired && entry.EndedAt >= since));
        }
    }

    public int Prune(DateTimeOffset before)
    {
        lock (_lock) return _entries.RemoveAll(entry => entry.Outcome != KeptOutcome.Kept && entry.EndedAt < before);
    }
}

/// <summary>What a game server hands in when a life goes into keeping.</summary>
public sealed record KeptLifeDeposit(string? Owner, string? Origin, string? Kind, string? Document, Guid? AccountId, KeptLifeReport? AbandonReport);

/// <summary>The report a life sends for its account if it never comes back: the same shape a game server reports a life with.</summary>
public sealed class KeptLifeReport
{
    public Guid ReportId { get; set; }
    public Dictionary<string, long> Counters { get; set; } = [];
    public Dictionary<string, long> Maxima { get; set; } = [];
}

public static class KeptLifeErrors
{
    public const string Invalid = "invalidKeptLife";
    public const string TooLarge = "keptLifeTooLarge";
    public const string Unavailable = "keptLivesUnavailable";
}

/// <summary>
/// Lives in keeping (docs/GAME_DESIGN.md, 5c): a game server puts one in, the owner's next join takes it once, and one never taken expires. One owner
/// has at most one: a newer one ends the one before (whose report, if it has one, is then applied, so no life's stats are lost). A life that expires or
/// is replaced sends the report of its account it carries; one that is taken never does (the life goes on and is reported when it really ends), so a
/// life is counted once. A store that cannot answer (a database without the table) never throws out of here: nothing is kept, nothing is given.
/// </summary>
public sealed class KeptLifeService
{
    /// <summary>The most a stored document or report may take.</summary>
    public const int MaxDocument = KeptLifeCodec.MaxBytes;

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly IKeptLifeStore _store;
    private readonly AchievementService? _achievements;
    private readonly KeptLifeOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<KeptLifeService>? _logger;

    public KeptLifeService(IKeptLifeStore store, KeptLifeOptions? options = null, AchievementService? achievements = null, TimeProvider? time = null,
        ILogger<KeptLifeService>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _achievements = achievements;
        _options = options ?? new KeptLifeOptions();
        _time = time ?? TimeProvider.System;
        _logger = logger;
    }

    public KeptLifeOptions Options => _options;

    /// <summary>Keeps a life. Null when kept, else one of <see cref="KeptLifeErrors"/>.</summary>
    public string? Keep(KeptLifeDeposit deposit)
    {
        ArgumentNullException.ThrowIfNull(deposit);
        if (deposit.Document is { } text && text.Length > MaxDocument) return KeptLifeErrors.TooLarge;
        if (!IsValid(deposit)) return KeptLifeErrors.Invalid;
        var report = deposit.AbandonReport is null ? null : JsonSerializer.Serialize(deposit.AbandonReport, WebJson);
        if (report is { Length: > MaxDocument }) return KeptLifeErrors.TooLarge;
        var now = _time.GetUtcNow();
        try
        {
            foreach (var older in _store.Open(deposit.Owner!)) EndWithReport(older, KeptOutcome.Replaced, now);
            _store.Add(new KeptLifeRecord(Guid.NewGuid(), deposit.Owner!, deposit.Origin!, deposit.Kind!, deposit.Document!, deposit.AccountId, report, now,
                now + _options.KeepFor(deposit.Kind!)));
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(exception, "A life could not be kept; the player starts fresh when it comes back");
            return KeptLifeErrors.Unavailable;
        }
    }

    /// <summary>
    /// Takes the owner's kept life that may come back where it joins (<paramref name="origin"/>), once: the document, or null when there is none (or it
    /// expired, or it may only come back elsewhere, in which case it stays kept).
    /// </summary>
    public string? Take(string? owner, string? origin)
    {
        if (!KeptLifeRules.IsOwner(owner) || !KeptLifeRules.IsOrigin(origin)) return null;
        var now = _time.GetUtcNow();
        try
        {
            foreach (var record in _store.Open(owner!))
            {
                if (record.ExpiresAt <= now)
                {
                    EndWithReport(record, KeptOutcome.Expired, now);
                    continue;
                }
                if (record.Origin == origin && _store.End(record.Id, KeptOutcome.Taken, now)) return record.Document;
            }
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(exception, "Kept lives could not be read; the player starts fresh");
            return null;
        }
    }

    /// <summary>Ends the lives whose time is up (sending their reports) and forgets lives that ended over two days ago. Answers how many expired.</summary>
    public int ExpireDue(int max = 500)
    {
        var now = _time.GetUtcNow();
        try
        {
            var expired = _store.Due(now, max).Count(record => EndWithReport(record, KeptOutcome.Expired, now));
            _store.Prune(now - TimeSpan.FromDays(2));
            return expired;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogDebug(exception, "Kept lives could not be expired now");
            return 0;
        }
    }

    /// <summary>
    /// The owner's life still waiting, as its owner may see it on the lobby (docs/GAME_DESIGN.md, 5d): the mass, how many perks, until when, and the
    /// private room it can only come back into. Null when there is none (or the store cannot answer). Never the life itself.
    /// </summary>
    public WaitingLife? Waiting(string? owner)
    {
        if (!KeptLifeRules.IsOwner(owner)) return null;
        var now = _time.GetUtcNow();
        try
        {
            var record = _store.Open(owner!).FirstOrDefault(kept => kept.ExpiresAt > now);
            if (record is null || KeptLifeCodec.TryRead(record.Document) is not { } life) return null;
            Guid? room = record.Origin.StartsWith("private:", StringComparison.Ordinal) && Guid.TryParseExact(record.Origin["private:".Length..], "N", out var id) ? id : null;
            return new WaitingLife(life.Score, life.PerkCount, record.Kind, record.ExpiresAt, room);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(exception, "Kept lives could not be read");
            return null;
        }
    }

    /// <summary>
    /// "Start fresh": the owner ends its waiting life for good. Its report is applied (the life is over and counts once). False when there was none.
    /// </summary>
    public bool Discard(string? owner)
    {
        if (!KeptLifeRules.IsOwner(owner)) return false;
        var now = _time.GetUtcNow();
        try
        {
            return _store.Open(owner!).Count(record => EndWithReport(record, record.ExpiresAt <= now ? KeptOutcome.Expired : KeptOutcome.Discarded, now)) > 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(exception, "A kept life could not be ended");
            return false;
        }
    }

    /// <summary>The counts for the MCP tool; null when the store cannot answer.</summary>
    public KeptLifeCounts? Counts()
    {
        var now = _time.GetUtcNow();
        try
        {
            return _store.Count(now, now - TimeSpan.FromDays(1));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(exception, "Kept lives could not be counted");
            return null;
        }
    }

    /// <summary>Ends a life still in keeping and, when this end was the one that counted, sends the report it carries for its account.</summary>
    private bool EndWithReport(KeptLifeRecord record, KeptOutcome outcome, DateTimeOffset now)
    {
        if (!_store.End(record.Id, outcome, now)) return false;
        if (record.AccountId is not Guid account || record.AbandonReport is null || _achievements is null) return true;
        try
        {
            var report = JsonSerializer.Deserialize<KeptLifeReport>(record.AbandonReport, WebJson);
            if (report is not null) _achievements.Report(account, report.ReportId, report.Counters, report.Maxima);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(exception, "The report of a kept life that did not come back could not be applied");
        }
        return true;
    }

    private static bool IsValid(KeptLifeDeposit deposit)
        => KeptLifeRules.IsOwner(deposit.Owner) && KeptLifeRules.IsOrigin(deposit.Origin) && deposit.Kind is not null && KeptLifeKinds.All.Contains(deposit.Kind)
           && KeptLifeCodec.TryRead(deposit.Document) is not null
           && (deposit.AbandonReport is null || deposit.AccountId is not null)
           && (deposit.AccountId is null || deposit.Owner == KeptLifeRules.OwnerOf(deposit.AccountId, null));
}

/// <summary>Once a minute: the kept lives whose time is up expire (their reports are applied) and old ended ones are forgotten.</summary>
public sealed class KeptLifeCleanupService(KeptLifeService kept, TimeProvider time) : BackgroundService
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, time);
        while (await timer.WaitForNextTickAsync(stoppingToken)) kept.ExpireDue();
    }
}
