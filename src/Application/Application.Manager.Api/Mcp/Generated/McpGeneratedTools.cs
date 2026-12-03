using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Generated;

/// <summary>
/// Serves the generated tools of every <see cref="IMcpGeneratedToolSource"/> next to the attribute tools (docs/MCP.md, "Generated tools"): the server's
/// <c>tools/list</c> handler adds the ones the caller may see (<see cref="McpToolGate.MaySee"/>: read keys the read tools, admin keys the writes too, owner-only
/// ones the owner's admin keys only) and its <c>tools/call</c> handler answers them, the SDK serving the attribute tools first. A name that is not valid for MCP
/// (more than 64 characters, or other than <c>[a-zA-Z0-9_-]</c>) or that an attribute tool or an earlier source already has is left out. When a source
/// changes, the server's tool collection says so (<see cref="McpToolCollection.NotifyChanged"/>), on which the SDK tells the sessions it keeps (none: the
/// server is stateless), and <see cref="Changed"/> fires, on which every open <c>subscriptions/listen</c> stream tells its key when its own list changed
/// (<see cref="McpToolListListener"/>).
/// </summary>
public sealed partial class McpGeneratedTools : IDisposable
{
    public const int MaxNameLength = 64;

    private readonly IReadOnlyList<IMcpGeneratedToolSource> _sources;
    private readonly McpToolCollection? _collection;
    private readonly ILogger<McpGeneratedTools>? _logger;

    public McpGeneratedTools(IEnumerable<IMcpGeneratedToolSource> sources, McpToolCollection? collection = null, ILogger<McpGeneratedTools>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _sources = sources.ToList();
        _collection = collection;
        _logger = logger;
        foreach (var source in _sources) source.Changed += OnSourceChanged;
    }

    /// <summary>Raised when a source says its tools may have changed, after the server's tool collection was told.</summary>
    public event EventHandler? Changed;

    /// <summary>Whether <paramref name="name"/> may name an MCP tool: 1 to 64 characters of <c>[a-zA-Z0-9_-]</c>.</summary>
    public static bool IsValidName(string? name) => name is not null && ValidName().IsMatch(name);

    /// <summary>The generated tools <paramref name="caller"/> may see, each with the source that answers it.</summary>
    public IReadOnlyList<(IMcpGeneratedToolSource Source, McpGeneratedTool Tool)> Visible(McpAccess? caller)
    {
        if (caller is null) return [];
        return Entries(McpToolGate.IsOwner(caller)).Where(entry => McpToolGate.MaySee(caller, entry.Tool.Write, entry.Tool.OwnerOnly)).ToList();
    }

    /// <summary>The generated tools as the admin page lists them (<see cref="McpToolCatalog"/>): what any admin-level key that is not the owner's is offered.</summary>
    public IReadOnlyList<McpGeneratedTool> Catalog() => Entries(isOwner: false).Where(entry => !entry.Tool.OwnerOnly).Select(entry => entry.Tool).ToList();

    /// <summary>The server's <c>tools/list</c> handler: the generated tools the caller may see, after the attribute tools the SDK lists itself.</summary>
    public static ValueTask<ListToolsResult> ListHandler(RequestContext<ListToolsRequestParams> context, CancellationToken cancellationToken)
    {
        var registry = context.Services?.GetService<McpGeneratedTools>();
        var tools = registry?.Visible(McpCaller.Of(context.Services)).Select(entry => ProtocolToolOf(entry.Tool)).ToList() ?? [];
        return ValueTask.FromResult(new ListToolsResult { Tools = tools });
    }

    /// <summary>
    /// The server's <c>tools/call</c> handler, reached for a name the attribute tools do not have. A generated tool the caller may not see answers as a name that
    /// does not exist, so nothing tells it exists, except that a read key calling a write tool any admin key sees is told it needs the admin key, as for the
    /// attribute write tools.
    /// </summary>
    public static async ValueTask<CallToolResult> CallHandler(RequestContext<CallToolRequestParams> context, CancellationToken cancellationToken)
    {
        var name = context.Params?.Name ?? "";
        var caller = McpCaller.Of(context.Services);
        if (caller is null) return McpResults.Error("No MCP key came with the request.");
        var registry = context.Services?.GetService<McpGeneratedTools>();
        if (registry is null) throw UnknownTool(name);
        var visible = registry.Visible(caller).FirstOrDefault(entry => entry.Tool.Name == name);
        if (visible.Tool is null)
        {
            var anyAdmin = registry.Entries(isOwner: false).Any(entry => entry.Tool.Name == name && entry.Tool.Write && !entry.Tool.OwnerOnly);
            if (anyAdmin && !caller.IsAdmin) return McpResults.Error(McpResults.NeedsAdmin);
            throw UnknownTool(name);
        }
        var arguments = context.Params?.Arguments is { } given
            ? given.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
            : new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        return await visible.Source.CallAsync(new McpGeneratedCall(name, arguments, caller, McpToolGate.IsOwner(caller)), cancellationToken);
    }

    /// <summary>What the SDK answers for a tool it does not know, so an owner-only tool and a made-up name answer the same.</summary>
    public static McpProtocolException UnknownTool(string name) => new($"Unknown tool: '{name}'", McpErrorCode.InvalidParams);

    /// <summary>The protocol form of a generated tool, with the same hints as the attribute tools of its kind.</summary>
    public static Tool ProtocolToolOf(McpGeneratedTool tool) => new()
    {
        Name = tool.Name,
        Description = tool.Description,
        InputSchema = tool.InputSchema,
        Annotations = new ToolAnnotations
        {
            ReadOnlyHint = !tool.Write, IdempotentHint = !tool.Write, DestructiveHint = false, OpenWorldHint = false,
        },
    };

    public void Dispose()
    {
        foreach (var source in _sources) source.Changed -= OnSourceChanged;
    }

    /// <summary>
    /// Every source's tools in the view asked for: valid names only, never an attribute tool's name, the first source to use a name keeping it. The tools of a
    /// pair (<see cref="McpGeneratedTool.Pair"/>) are kept together or left out together, so a read tool is never served without its change tool, nor the other way.
    /// </summary>
    private IEnumerable<(IMcpGeneratedToolSource Source, McpGeneratedTool Tool)> Entries(bool isOwner)
    {
        var taken = new HashSet<string>(McpToolGate.AllToolNames, StringComparer.Ordinal);
        foreach (var source in _sources)
        {
            // A tool on its own is a group of one; the order the source lists its tools in is kept.
            var listed = source.Tools(isOwner).Select((tool, index) => (Tool: tool, Group: tool.Pair ?? $"\0{index}")).ToList();
            var kept = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in listed.GroupBy(entry => entry.Group, StringComparer.Ordinal))
            {
                var names = group.Select(entry => entry.Tool.Name).ToList();
                if (!names.All(IsValidName) || names.Any(taken.Contains) || names.Distinct(StringComparer.Ordinal).Count() != names.Count)
                {
                    _logger?.LogWarning("The generated MCP tools {Tools} are left out: a name is not valid for MCP or is already taken", string.Join(", ", names));
                    continue;
                }
                taken.UnionWith(names);
                kept.Add(group.Key);
            }
            foreach (var entry in listed.Where(entry => kept.Contains(entry.Group))) yield return (source, entry.Tool);
        }
    }

    private void OnSourceChanged(object? sender, EventArgs e)
    {
        try
        {
            _collection?.NotifyChanged();
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            _logger?.LogWarning(exception, "Telling MCP clients that the tools changed failed");
        }
    }

    [GeneratedRegex("^[a-zA-Z0-9_-]{1,64}$")]
    private static partial Regex ValidName();
}
