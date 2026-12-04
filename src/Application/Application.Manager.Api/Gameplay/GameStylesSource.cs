using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Application.Manager.Api.Gameplay;

/// <summary>
/// Where the manager reads the game styles (docs/GAME_STYLES.md): a folder of a GitHub repository, read live, so a style merged to the branch is there
/// without a deploy. Section <see cref="SectionName"/> of the settings (<c>GameStylesConfiguration__Branch</c> and so on as variables).
/// </summary>
public sealed class GameStylesOptions
{
    public const string SectionName = "GameStylesConfiguration";

    public string Owner { get; set; } = "dev-vinicius-andrade";
    public string Repo { get; set; } = "snake-game";
    public string Branch { get; set; } = "main";
    public string Path { get; set; } = "game-styles";

    /// <summary>How long the list and the files are kept before GitHub is asked again. 300 (five minutes).</summary>
    public int CacheSeconds { get; set; } = 300;

    /// <summary>How long one read of the folder (the list and the files it needs) may take before it is given up. 10.</summary>
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>A GitHub token, sent only to GitHub, for a private repository or a higher rate limit later. None: the repository is public.</summary>
    public string? Token { get; set; }

    public TimeSpan Cache => TimeSpan.FromSeconds(Math.Clamp(CacheSeconds, 0, 86400));

    public TimeSpan Timeout => TimeSpan.FromSeconds(Math.Clamp(TimeoutSeconds, 1, 120));

    /// <summary>The contents API's address of the folder on the branch.</summary>
    public Uri ListUri()
    {
        var path = string.Join('/', (Path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString));
        return new Uri($"https://api.github.com/repos/{Uri.EscapeDataString(Owner ?? "")}/{Uri.EscapeDataString(Repo ?? "")}/contents/{path}?ref={Uri.EscapeDataString(Branch ?? "")}");
    }

    /// <summary>Where the folder is, for the admin page and the tools: <c>owner/repo@branch:path</c>.</summary>
    public string Describe() => $"{Owner}/{Repo}@{Branch}:{Path}";
}

/// <summary>
/// The styles as last read: every file's entry (valid or not, with its errors), when they were last read well, whether that read is older than a failure
/// since (<see cref="Stale"/>: GitHub did not answer, the last good list is kept), and a note (why it is stale, or that files were left out).
/// </summary>
public sealed record GameStylesSnapshot(IReadOnlyList<GameStyleEntry> Styles, DateTimeOffset? FetchedAt, bool Stale, string? Note, string Source)
{
    public GameStyleEntry? Find(string? id) => Styles.FirstOrDefault(style => string.Equals(style.Id, id, StringComparison.Ordinal));
}

/// <summary>The game styles of the repository (docs/GAME_STYLES.md), cached.</summary>
public interface IGameStylesSource
{
    /// <summary>The styles, read again when the cache is older than its time; never throws for GitHub: a failure answers the last good list as stale.</summary>
    Task<GameStylesSnapshot> GetAsync(CancellationToken cancellationToken);

    /// <summary>Drops the cache and reads the folder again now (a failure keeps the last good list, as stale).</summary>
    Task<GameStylesSnapshot> RefreshAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Reads the styles from GitHub (docs/GAME_STYLES.md): the folder's list from the contents API
/// (<c>https://api.github.com/repos/{owner}/{repo}/contents/{path}?ref={branch}</c>), then each <c>.json</c> file from its <c>download_url</c> on
/// <c>raw.githubusercontent.com</c> (no other host is followed), and checks each with <see cref="GameStyleFiles.Read"/>. No token is needed. The list is kept
/// <see cref="GameStylesOptions.CacheSeconds"/>, a file as long as its sha is the same, so a read of the folder asks GitHub once plus once per file that
/// changed. One read at a time, all within <see cref="GameStylesOptions.TimeoutSeconds"/>; when it fails (no answer, an error, a timeout) the last good
/// list is kept and said to be stale, and GitHub is not asked again for a while. Nothing else of the manager waits on it: only the style routes and tools.
/// </summary>
public sealed class GitHubGameStylesSource(GameStylesOptions options, Func<HttpClient> client, TimeProvider? time = null, ILogger<GitHubGameStylesSource>? logger = null)
    : IGameStylesSource
{
    /// <summary>The largest answer of the contents API read.</summary>
    public const int MaxListBytes = 2 * 1024 * 1024;

    private const string RawHost = "raw.githubusercontent.com";

    /// <summary>The most a failure keeps GitHub from being asked again (less when the cache time is shorter).</summary>
    private static readonly TimeSpan FailureWait = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private GameStylesSnapshot? _good;
    private DateTimeOffset _goodAt;
    private DateTimeOffset? _failedAt;
    private string? _failure;

    /// <summary>The entries read, by file name and sha, so a file that did not change is not fetched nor checked again.</summary>
    private Dictionary<(string Name, string Sha), GameStyleEntry> _files = [];

    private sealed class FetchFailure(string message) : Exception(message);

    private sealed record Listed(string Name, string Sha, long Size, string? DownloadUrl);

    public async Task<GameStylesSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        if (Kept() is { } kept) return kept;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return Kept() ?? await FetchAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<GameStylesSnapshot> RefreshAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await FetchAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>What is kept while it is fresh, or while a failure is recent; null when GitHub should be asked.</summary>
    private GameStylesSnapshot? Kept()
    {
        var now = _time.GetUtcNow();
        if (_failedAt is { } failed && now - failed < (options.Cache < FailureWait ? options.Cache : FailureWait)) return Stale();
        if (_failedAt is null && _good is not null && now - _goodAt < options.Cache) return _good;
        return null;
    }

    private GameStylesSnapshot Stale() => new(_good?.Styles ?? [], _good?.FetchedAt, true, _failure, options.Describe());

    private async Task<GameStylesSnapshot> FetchAsync(CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(options.Timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            using var http = client();
            var listed = await ListAsync(http, linked.Token);
            var files = listed.Where(file => file.Name.EndsWith(GameStyleFiles.Extension, StringComparison.OrdinalIgnoreCase))
                .OrderBy(file => file.Name, StringComparer.Ordinal).ToList();
            var note = files.Count > GameStyleFiles.MaxFiles
                ? $"The folder has {files.Count} style files; only the first {GameStyleFiles.MaxFiles} (by name) are read."
                : null;
            var entries = new List<GameStyleEntry>();
            var read = new Dictionary<(string, string), GameStyleEntry>();
            foreach (var file in files.Take(GameStyleFiles.MaxFiles))
            {
                var entry = _files.TryGetValue((file.Name, file.Sha), out var known) ? known : await ReadAsync(http, file, linked.Token);
                entries.Add(entry);
                read[(file.Name, file.Sha)] = entry;
            }
            var now = _time.GetUtcNow();
            _files = read;
            _good = new GameStylesSnapshot(entries, now, false, note, options.Describe());
            _goodAt = now;
            _failedAt = null;
            _failure = null;
            return _good;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or FetchFailure or IOException)
        {
            var reason = exception switch
            {
                OperationCanceledException => $"GitHub did not answer within {(int)options.Timeout.TotalSeconds} s.",
                FetchFailure failure => failure.Message,
                JsonException => "GitHub's answer could not be read.",
                _ => "GitHub could not be reached.",
            };
            _failedAt = _time.GetUtcNow();
            _failure = _good is null ? $"{reason} No styles were read yet." : $"{reason} The styles shown are the ones read last.";
            logger?.LogWarning("The game styles could not be read from {Source}: {Reason}", options.Describe(), reason);
            return Stale();
        }
    }

    private HttpRequestMessage Request(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("snake-game-manager", "1.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrWhiteSpace(options.Token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Token.Trim());
        return request;
    }

    private async Task<IReadOnlyList<Listed>> ListAsync(HttpClient http, CancellationToken cancellationToken)
    {
        using var request = Request(options.ListUri());
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) throw new FetchFailure($"The folder {options.Describe()} was not found on GitHub.");
        if (!response.IsSuccessStatusCode) throw new FetchFailure($"GitHub answered {(int)response.StatusCode} for the list of styles.");
        var text = await ReadLimitedAsync(response, MaxListBytes, cancellationToken) ?? throw new FetchFailure("GitHub's list of styles is too large.");
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Array) throw new FetchFailure($"{options.Describe()} is not a folder.");
        var listed = new List<Listed>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (!item.TryGetProperty("type", out var type) || type.GetString() != "file") continue;
            var name = item.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            if (string.IsNullOrEmpty(name)) continue;
            var sha = item.TryGetProperty("sha", out var shaElement) ? shaElement.GetString() ?? "" : "";
            var size = item.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var bytes) ? bytes : 0;
            var url = item.TryGetProperty("download_url", out var urlElement) && urlElement.ValueKind == JsonValueKind.String ? urlElement.GetString() : null;
            listed.Add(new Listed(name, sha, size, url));
        }
        return listed;
    }

    private async Task<GameStyleEntry> ReadAsync(HttpClient http, Listed file, CancellationToken cancellationToken)
    {
        if (file.Size > GameStyleFiles.MaxBytes) return GameStyleFiles.TooBig(file.Name, file.Sha);
        if (!Uri.TryCreate(file.DownloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, RawHost, StringComparison.OrdinalIgnoreCase))
            return GameStyleFiles.Unread(file.Name, file.Sha, $"The file has no download address on {RawHost}.");
        using var request = Request(uri);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) throw new FetchFailure($"GitHub answered {(int)response.StatusCode} for {file.Name}.");
        var text = await ReadLimitedAsync(response, GameStyleFiles.MaxBytes, cancellationToken);
        return text is null ? GameStyleFiles.TooBig(file.Name, file.Sha) : GameStyleFiles.Read(file.Name, text, file.Sha);
    }

    /// <summary>The body as text, or null when it is larger than <paramref name="most"/> bytes (read no further than that).</summary>
    private static async Task<string?> ReadLimitedAsync(HttpResponseMessage response, int most, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is { } length && length > most) return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[most + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken);
            if (count == 0) break;
            total += count;
        }
        return total > most ? null : Encoding.UTF8.GetString(buffer, 0, total).TrimStart('﻿');
    }
}
