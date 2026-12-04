using System.Reflection;
using Application.Manager.Api.Mcp.Tools;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// The tools of the MCP server, and who may use which: a read key sees and calls the read tools only; the MCP admin key all of them. The write tools are
/// the ones in the classes marked <see cref="McpWriteToolsAttribute"/>; each of them also checks the level itself.
/// </summary>
public static class McpToolGate
{
    /// <summary>Every class of tools the server offers. A class added here is offered; mark it <see cref="McpWriteToolsAttribute"/> when it changes anything.</summary>
    public static IReadOnlyList<Type> ToolTypes { get; } =
    [
        typeof(LiveTools),
        typeof(PlayerTools),
        typeof(GameplayReadTools),
        typeof(CustomEventReadTools),
        typeof(SurvivalReadTools),
        typeof(McpHistoryTools),
        typeof(IconReadTools),
        typeof(ControlPreferenceReadTools),
        typeof(KeptLifeReadTools),
        typeof(CosmeticReadTools),
        typeof(RoleReadTools),
        typeof(GameSettingsReadTools),
        typeof(GamePresetReadTools),
        typeof(GameStyleReadTools),
        typeof(RuleMechanicReadTools),
        typeof(RuleRewardReadTools),
        typeof(WorldEventWriteTools),
        typeof(PerkWriteTools),
        typeof(RewardWriteTools),
        typeof(GameplaySwitchWriteTools),
        typeof(CustomEventWriteTools),
        typeof(AchievementWriteTools),
        typeof(CosmeticWriteTools),
        typeof(GameSettingsWriteTools),
        typeof(GamePresetWriteTools),
        typeof(GameStyleWriteTools),
        typeof(RuleMechanicWriteTools),
    ];

    public static IReadOnlySet<string> WriteToolNames { get; } = NamesOf(ToolTypes.Where(type => type.GetCustomAttribute<McpWriteToolsAttribute>() is not null));

    public static IReadOnlySet<string> AllToolNames { get; } = NamesOf(ToolTypes);

    /// <summary>
    /// Whether the caller is the owner: an admin-level key that speaks for the owner (<see cref="McpAccess.IsOwner"/>: one the owner made on the admin page with
    /// write rights). Everything owner only through MCP asks this: the game settings tools, their presets and history, and the generated tools.
    /// </summary>
    public static bool IsOwner(McpAccess? caller) => caller is { IsAdmin: true, IsOwner: true };

    /// <summary>
    /// Who sees a generated tool (<see cref="Generated.McpGeneratedTools"/>), by the same rule as the attribute tools: a read tool any key, a write tool the admin
    /// level only, and an owner-only one the owner's admin keys only.
    /// </summary>
    public static bool MaySee(McpAccess? caller, bool write, bool ownerOnly)
        => caller is not null && (!write || caller.IsAdmin) && (!ownerOnly || IsOwner(caller));

    public static McpRequestHandler<ListToolsRequestParams, ListToolsResult> ListFilter(McpRequestHandler<ListToolsRequestParams, ListToolsResult> next)
        => async (context, cancellationToken) =>
        {
            var result = await next(context, cancellationToken);
            if (McpCaller.Of(context.Services) is { IsAdmin: true }) return result;
            result.Tools = result.Tools.Where(tool => !WriteToolNames.Contains(tool.Name)).ToList();
            return result;
        };

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> CallFilter(McpRequestHandler<CallToolRequestParams, CallToolResult> next)
        => (context, cancellationToken) =>
        {
            var caller = McpCaller.Of(context.Services);
            if (caller is null) return ValueTask.FromResult(McpResults.Error("No MCP key came with the request."));
            if (WriteToolNames.Contains(context.Params?.Name ?? "") && !caller.IsAdmin) return ValueTask.FromResult(McpResults.Error(McpResults.NeedsAdmin));
            return next(context, cancellationToken);
        };

    private static IReadOnlySet<string> NamesOf(IEnumerable<Type> types)
        => types.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
}
