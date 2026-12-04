using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;

namespace Application.Manager.Api.Tests.Styles;

/// <summary>Style files and a GitHub that answers from memory, for the game style tests: no test ever calls the real GitHub.</summary>
internal static class GameStyleTestFiles
{
    /// <summary>A style file's text: the given settings and rules, the rest of the fields as a valid style has them.</summary>
    public static string Style(string id, IDictionary<string, object>? settings = null, IEnumerable<RuleMechanicDefinition>? rules = null,
        string nameEn = "Name", string namePt = "Nome", Action<JsonObject>? edit = null)
    {
        var values = new JsonObject();
        foreach (var (key, value) in settings ?? new Dictionary<string, object>()) values[key] = JsonSerializer.SerializeToNode(value);
        var list = new JsonArray();
        foreach (var rule in rules ?? []) list.Add(JsonSerializer.SerializeToNode(rule, GameplayConfig.Json));
        var document = new JsonObject
        {
            ["format"] = GameStyleFiles.Format, ["version"] = GameStyleFiles.Version, ["id"] = id,
            ["name"] = new JsonObject { ["en"] = nameEn, ["pt"] = namePt },
            ["description"] = new JsonObject { ["en"] = "A style for the tests.", ["pt"] = "Um estilo dos testes." },
            ["settings"] = values, ["ruleMechanics"] = list,
        };
        edit?.Invoke(document);
        return document.ToJsonString();
    }

    public static GameStyleEntry Entry(string id, IDictionary<string, object>? settings = null, IEnumerable<RuleMechanicDefinition>? rules = null, string? sha = null)
        => GameStyleFiles.Read(id + ".json", Style(id, settings, rules), sha ?? "sha-" + id);
}

/// <summary>Styles kept in memory: what a test sets is what the service reads.</summary>
internal sealed class MemoryGameStylesSource : IGameStylesSource
{
    public List<GameStyleEntry> Entries { get; } = [];

    public bool Stale { get; set; }

    public int Refreshes { get; private set; }

    public MemoryGameStylesSource Add(GameStyleEntry entry)
    {
        Entries.RemoveAll(other => other.Id == entry.Id);
        Entries.Add(entry);
        return this;
    }

    private GameStylesSnapshot Snapshot()
        => new(Entries.ToList(), new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero), Stale, Stale ? "GitHub could not be reached." : null, "owner/repo@main:game-styles");

    public Task<GameStylesSnapshot> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Snapshot());

    public Task<GameStylesSnapshot> RefreshAsync(CancellationToken cancellationToken)
    {
        Refreshes++;
        return Task.FromResult(Snapshot());
    }
}

/// <summary>
/// GitHub as the source asks it, in memory: the contents API's list of a folder and the raw files, each answer set by the test (a status, a body, a delay that
/// a timeout cuts), every request counted.
/// </summary>
internal sealed class FakeGitHub : HttpMessageHandler
{
    public const string ListUrl = "https://api.github.com/repos/owner/repo/contents/game-styles?ref=main";

    public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();

    /// <summary>The files of the folder: name to (sha, text); a README is listed with them by the tests that want one.</summary>
    public Dictionary<string, (string Sha, string Text)> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>When set, every request is answered with this status.</summary>
    public HttpStatusCode? Failing { get; set; }

    /// <summary>When set, every request waits this long first (a timeout ends it).</summary>
    public TimeSpan? Delay { get; set; }

    /// <summary>The size the list says a file has, when it is not its real size.</summary>
    public Dictionary<string, long> ListedSizes { get; } = new(StringComparer.Ordinal);

    /// <summary>Extra entries of the list, as the contents API writes them.</summary>
    public List<JsonObject> ExtraListed { get; } = [];

    public static string RawUrl(string name) => $"https://raw.githubusercontent.com/owner/repo/main/game-styles/{name}";

    public int Count(string url) => Requests.Count(request => request.RequestUri!.AbsoluteUri == url);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        if (Delay is { } delay) await Task.Delay(delay, cancellationToken);
        if (Failing is { } failing) return new HttpResponseMessage(failing) { Content = new StringContent("{\"message\":\"no\"}") };
        var url = request.RequestUri!.AbsoluteUri;
        if (url == ListUrl)
        {
            var list = new JsonArray();
            foreach (var (name, file) in Files)
                list.Add(new JsonObject
                {
                    ["name"] = name, ["path"] = "game-styles/" + name, ["sha"] = file.Sha, ["size"] = ListedSizes.TryGetValue(name, out var size) ? size : Encoding.UTF8.GetByteCount(file.Text), ["type"] = "file",
                    ["download_url"] = RawUrl(name),
                });
            foreach (var extra in ExtraListed) list.Add(extra.DeepClone());
            return Json(list.ToJsonString());
        }
        foreach (var (name, file) in Files)
            if (url == RawUrl(name)) return Json(file.Text);
        return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}") };
    }

    private static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
}
