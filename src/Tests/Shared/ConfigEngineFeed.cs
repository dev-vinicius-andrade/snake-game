using System.Text.Json;
using System.Text.Json.Nodes;
using Domain.Game.Rules;

namespace Tests.Shared;

/// <summary>
/// The seam of the config engine's end-to-end check (docs/research/CONFIG_ENGINE.md, section 3, the "done when" of phases 6 and 7), compiled into the
/// manager's tests and the game server's tests alike.
/// <para>
/// No test project references both apps (two web apps, each with its own <c>Program</c> and its own <c>Configurations/appsettings.json</c> in the output),
/// so the check is cut at the wire between them, <c>GET /gameplay</c>: the manager's tests change a setting or make a rule through MCP and assert that
/// <c>GET /gameplay</c> (what the game server's <c>GameplaySyncWorkerService</c> fetches) serves exactly <see cref="Feed"/> of a fixture; the game server's
/// tests hand that same <see cref="Feed"/> to <c>GameplayApplier.Apply</c>, the real deserialization, and prove the change in the game.
/// </para>
/// <para>
/// A fixture (<c>src/Tests/Shared/ConfigEngine/*.json</c>) holds only what the scenario changed, in the shape <c>GET /gameplay</c> serves it; the rest of
/// the feed is the defaults a manager without a database starts from, built the same way on both sides, so a new setting or a changed default never makes
/// the fixture stale.
/// </para>
/// </summary>
internal static class ConfigEngineFeed
{
    /// <summary>The shot cost changed through MCP (phase 6).</summary>
    public const string ShotCostFixture = "shot-cost.json";

    /// <summary>The example rule of docs/research/CONFIG_ENGINE.md 3c, made through MCP in Trial (phase 7).</summary>
    public const string GiantSlayerFixture = "giant-slayer.json";

    private static readonly JsonDocumentOptions WithComments = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>The text of a fixture, as copied next to the tests.</summary>
    public static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ConfigEngine", name));

    /// <summary>The <c>config</c> part of a fixture: what the scenario changed, nothing else.</summary>
    public static JsonObject ChangesOf(string fixture) => JsonNode.Parse(fixture, documentOptions: WithComments)!["config"]!.AsObject();

    /// <summary>
    /// The <c>GET /gameplay</c> document of a manager that started from the defaults and then took the fixture's changes: the defaults with the fixture's
    /// <c>config</c> laid over them (an object merged key by key, anything else replaced), at <paramref name="revision"/>.
    /// </summary>
    public static string Feed(string revision, string fixture)
    {
        var document = DefaultsNode(revision);
        Overlay(document["config"]!.AsObject(), ChangesOf(fixture));
        return document.ToJsonString(GameplayConfig.Json);
    }

    /// <summary>The <c>GET /gameplay</c> document of a manager at its defaults, as after every change was put back.</summary>
    public static string Defaults(string revision) => DefaultsNode(revision).ToJsonString(GameplayConfig.Json);

    /// <summary>
    /// The config of a feed as a game server reads it: deserialized with the options <c>GameplayApplier</c> reads with, and written again, so two feeds
    /// compare by what the game server gets from them (a group the manager leaves out reads as its default on both sides).
    /// </summary>
    public static string ConfigAsRead(string feed)
    {
        var document = JsonSerializer.Deserialize<GameplayDocument>(feed, GameplayConfig.Json)!;
        return JsonSerializer.Serialize(document.Config, GameplayConfig.Json);
    }

    private static JsonObject DefaultsNode(string revision)
        => JsonSerializer.SerializeToNode(new GameplayDocument(revision, GameplayConfig.Defaults), GameplayConfig.Json)!.AsObject();

    private static void Overlay(JsonObject target, JsonObject changes)
    {
        foreach (var (name, value) in changes)
        {
            if (value is JsonObject inner && target[name] is JsonObject existing) Overlay(existing, inner);
            else target[name] = value?.DeepClone();
        }
    }
}
