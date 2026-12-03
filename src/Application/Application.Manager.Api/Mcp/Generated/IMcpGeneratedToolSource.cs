using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Mcp.Generated;

/// <summary>
/// One tool made from data rather than from a method (docs/MCP.md, "Generated tools"): its name (at most 64 characters of <c>[a-zA-Z0-9_-]</c>), what it
/// does, the JSON schema of its arguments (an object), whether it changes anything (<see cref="Write"/>: the admin level only) and whether only the owner
/// may see it (<see cref="OwnerOnly"/>). A write takes two calls when its schema has a <c>confirm</c> argument.
/// </summary>
public sealed record McpGeneratedTool(string Name, string Description, JsonElement InputSchema, bool Write, bool OwnerOnly = false)
{
    public bool TwoCalls => Write && InputSchema.ValueKind == JsonValueKind.Object && InputSchema.TryGetProperty("properties", out var properties)
                            && properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty("confirm", out _);
}

/// <summary>A call of a generated tool: its name, the arguments as given, who calls, and whether that caller is the owner (<see cref="McpToolGate.IsOwner"/>).</summary>
public sealed record McpGeneratedCall(string Name, IReadOnlyDictionary<string, JsonElement> Arguments, McpAccess Caller, bool IsOwner);

/// <summary>
/// A source of generated tools, served next to the attribute tools by <see cref="McpGeneratedTools"/>. A source lists its tools as a caller sees them (a
/// non-owner's list never names anything owner only) and answers their calls; the gate (<see cref="McpToolGate.MaySee"/>) has already decided the caller may
/// see the tool when <see cref="CallAsync"/> runs. <see cref="Changed"/> says the tools may have changed (the config revision moved), so connected clients are
/// told to list them again.
/// </summary>
public interface IMcpGeneratedToolSource
{
    /// <summary>The tools as a caller sees them: the owner's view when <paramref name="isOwner"/>, else one with nothing owner only in it.</summary>
    IReadOnlyList<McpGeneratedTool> Tools(bool isOwner);

    /// <summary>Answers a call of one of the tools <see cref="Tools"/> lists for <see cref="McpGeneratedCall.IsOwner"/>.</summary>
    ValueTask<CallToolResult> CallAsync(McpGeneratedCall call, CancellationToken cancellationToken);

    /// <summary>Raised when the tools may have changed.</summary>
    event EventHandler? Changed;
}
