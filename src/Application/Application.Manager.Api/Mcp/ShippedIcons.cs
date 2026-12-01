using System.Text.Json;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// The names of the icons the client ships, by set (<c>game-icons</c>, <c>pixelarticons</c>, <c>ph</c>), for the <c>icons</c> tool. They live in the client, which the manager cannot
/// read at run time, so <c>npm run icons</c> (src/Application/Application.Ui/scripts/build-game-icons.mjs) writes them to <c>Mcp/ShippedIcons.json</c> next to the icon bodies,
/// and this project embeds that file. A test (McpIconTests) and a spec of the client (extraIcons.spec.ts) both fail when the file and the client's lists differ.
/// </summary>
public static class ShippedIcons
{
    private const string Resource = "Application.Manager.Api.Mcp.ShippedIcons.json";

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> BySet = Load();

    /// <summary>The sets, in the order the client lists them.</summary>
    public static IReadOnlyList<string> Sets { get; } = BySet.Keys.ToList();

    /// <summary>The names of one set without its prefix, alphabetical; empty for a set that does not exist.</summary>
    public static IReadOnlyList<string> Names(string set) => BySet.TryGetValue(set, out var names) ? names : [];

    /// <summary>Whether a full name such as <c>ph:crown-fill</c> is an icon the client ships.</summary>
    public static bool Contains(string? icon)
    {
        if (icon is null) return false;
        var colon = icon.IndexOf(':');
        return colon > 0 && BySet.TryGetValue(icon[..colon], out var names) && names.Contains(icon[(colon + 1)..], StringComparer.Ordinal);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Load()
    {
        using var stream = typeof(ShippedIcons).Assembly.GetManifestResourceStream(Resource)
                           ?? throw new InvalidOperationException($"The embedded list of shipped icons ({Resource}) is missing.");
        var sets = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(stream) ?? [];
        return sets.ToDictionary(set => set.Key, set => (IReadOnlyList<string>)set.Value.AsReadOnly());
    }
}
