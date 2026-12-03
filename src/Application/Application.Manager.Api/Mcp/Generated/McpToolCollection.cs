using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Generated;

/// <summary>
/// The server's tool collection (<see cref="McpServerOptions.ToolCollection"/>), holding the attribute tools as the SDK's own would, and able to say that the
/// list changed without a tool being added or removed: the SDK sends <c>notifications/tools/list_changed</c> to its sessions when this collection's
/// <c>Changed</c> fires, so <see cref="NotifyChanged"/> is how a change of the generated tools reaches connected clients.
/// </summary>
public sealed class McpToolCollection : McpServerPrimitiveCollection<McpServerTool>
{
    /// <summary>Raises <c>Changed</c>, as adding or removing a tool would.</summary>
    public void NotifyChanged() => RaiseChanged();
}
