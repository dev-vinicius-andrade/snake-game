using System.Reflection;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp;

/// <summary>One input of a tool, from the tool's own schema.</summary>
public sealed record McpToolInput(string Name, string Type, string? Description, bool Required);

/// <summary>
/// One tool the MCP server offers, for the admin page: <see cref="Kind"/> is <c>read</c> or <c>write</c>, <see cref="Level"/> the key level it needs
/// (<c>read</c> or <c>admin</c>) and <see cref="TwoCalls"/> whether it takes a confirm token (a write that only checks, like <c>check_custom_event</c>, does not).
/// </summary>
public sealed record McpToolInfo(string Name, string? Description, string Kind, string Level, bool TwoCalls, IReadOnlyList<McpToolInput> Inputs);

/// <summary>
/// The tools of the MCP server as the admin page lists them. It reads them from the server's own tools: the same classes (<see cref="McpToolGate.ToolTypes"/>),
/// made into tools by the SDK's own <see cref="McpServerTool"/> factory
/// with the same serializer options, the way <c>WithTools</c> makes them for <c>tools/list</c>, and the same <see cref="McpToolGate.WriteToolNames"/> that decides who sees a tool.
/// So the list cannot drift from what is offered, and it exists while the server is off. Nothing is called: the tools are only described.
/// </summary>
public static class McpToolCatalog
{
    /// <summary>The attribute tools only.</summary>
    public static IReadOnlyList<McpToolInfo> Tools { get; } = Build();

    /// <summary>
    /// The attribute tools and the generated ones (<see cref="Generated.McpGeneratedTools.Catalog"/>: what an admin-level key that is not the owner's is offered),
    /// in the same order: by kind, then name. The generated ones are described from the very definitions <c>tools/list</c> serves.
    /// </summary>
    public static IReadOnlyList<McpToolInfo> With(Generated.McpGeneratedTools? generated)
    {
        if (generated is null) return Tools;
        var made = generated.Catalog().Select(tool =>
        {
            var inputs = InputsOf(tool.InputSchema);
            return new McpToolInfo(tool.Name, tool.Description, tool.Write ? "write" : "read", tool.Write ? "admin" : "read", tool.TwoCalls, inputs);
        });
        return Tools.Concat(made).OrderBy(tool => tool.Kind, StringComparer.Ordinal).ThenBy(tool => tool.Name, StringComparer.Ordinal).ToList();
    }

    private static List<McpToolInfo> Build()
    {
        var options = new McpServerToolCreateOptions { SerializerOptions = McpResults.Json };
        var tools = new List<McpToolInfo>();
        foreach (var type in McpToolGate.ToolTypes)
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
        {
            if (method.GetCustomAttribute<McpServerToolAttribute>() is null) continue;
            var tool = McpServerTool.Create(method, _ => throw new InvalidOperationException("Described only, never called."), options);
            var protocol = tool.ProtocolTool;
            var write = McpToolGate.WriteToolNames.Contains(protocol.Name);
            var inputs = InputsOf(protocol.InputSchema);
            tools.Add(new McpToolInfo(protocol.Name, protocol.Description, write ? "write" : "read", write ? "admin" : "read",
                inputs.Any(input => input.Name == "confirm"), inputs));
        }
        return tools.OrderBy(tool => tool.Kind, StringComparer.Ordinal).ThenBy(tool => tool.Name, StringComparer.Ordinal).ToList();
    }

    private static List<McpToolInput> InputsOf(JsonElement schema)
    {
        var inputs = new List<McpToolInput>();
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object) return inputs;
        var required = schema.TryGetProperty("required", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(item => item.GetString()).OfType<string>().ToHashSet(StringComparer.Ordinal)
            : [];
        foreach (var property in properties.EnumerateObject())
        {
            var description = property.Value.ValueKind == JsonValueKind.Object && property.Value.TryGetProperty("description", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString()
                : null;
            inputs.Add(new McpToolInput(property.Name, TypeOf(property.Value), description, required.Contains(property.Name)));
        }
        return inputs;
    }

    /// <summary>The type from a JSON schema: <c>string</c>, <c>integer</c>, <c>object</c>..., a nullable one without its <c>null</c>; <c>any</c> when the schema says none.</summary>
    private static string TypeOf(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("type", out var type)) return "any";
        var names = type.ValueKind switch
        {
            JsonValueKind.String => [type.GetString()],
            JsonValueKind.Array => type.EnumerateArray().Select(item => item.GetString()).ToList(),
            _ => new List<string?>(),
        };
        var plain = names.OfType<string>().Where(name => name != "null").ToList();
        return plain.Count == 0 ? "any" : string.Join(" or ", plain);
    }
}
