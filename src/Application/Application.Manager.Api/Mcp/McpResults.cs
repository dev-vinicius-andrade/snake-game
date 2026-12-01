using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Mcp;

/// <summary>How the tools answer: compact JSON text, camel case, nulls left out; an error is a short sentence in plain words.</summary>
public static class McpResults
{
    public const string NeedsAdmin = "This tool changes the game and needs the MCP admin key; this key may only read. Nothing was changed.";

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    };

    public static CallToolResult Ok(object value)
        => new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(value, value.GetType(), Json) }] };

    public static CallToolResult Error(string message)
        => new() { IsError = true, Content = [new TextContentBlock { Text = message }] };

    /// <summary>Changes in a fixed order, each value written the same way, so the same changes always bind a confirm token the same.</summary>
    public static SortedDictionary<string, string> Canonical(IReadOnlyDictionary<string, JsonElement>? changes)
    {
        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (changes is null) return sorted;
        foreach (var (key, value) in changes) sorted[key] = JsonSerializer.Serialize(value);
        return sorted;
    }
}
