namespace Application.Manager.Api.Mcp;

/// <summary>
/// What the admin page's MCP tab may say about the keys: whether the server is on, how many keys of each level are accepted, and the notes about keys that
/// were left out (<see cref="McpKeyRing.Load"/>: they carry the key's label and the reason, never the key). Counts and words only: no key, hash, prefix or length.
/// It exists whether the server is on or off (the key ring itself only exists when it is on).
/// </summary>
public sealed record McpOverview(int ReadKeys, int AdminKeys, IReadOnlyList<string> Notes)
{
    public bool On => ReadKeys + AdminKeys > 0;

    public static McpOverview Of(McpKeyRing keys, IReadOnlyList<string> notes) => new(keys.CountOf(McpLevel.Read), keys.CountOf(McpLevel.Admin), notes);
}
