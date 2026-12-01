using System.ComponentModel;
using Library.Commons.Game.Domain.Entities;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>The icons the client ships, so an achievement, perk or event can be given an icon that is drawn. Read only (docs/MCP.md).</summary>
[McpServerToolType]
public sealed class IconReadTools
{
    /// <summary>The most names one answer gives.</summary>
    public const int MaxPage = 200;

    /// <summary>The page when none is asked for.</summary>
    public const int DefaultPage = 100;

    [McpServerTool(Name = "icons", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The icons the game's client ships, which an achievement, perk or custom event may be given by name: three sets, Game Icons (game-icons:name), Pixelarticons (pixelarticons:name, "
                 + "true pixel art) and Phosphor (ph:name, mostly -fill and -bold). Any Material Design Icons name (mdi-name) is also accepted and drawn from the client's font, but it is "
                 + "not listed here. A name in a known set that is not on this list is accepted when saved but drawn as a star. Names are small letters, digits and single dashes. "
                 + "Paged, in set order: skip and take; narrow it with set and filter (a piece of a name, any case).")]
    public CallToolResult Icons(
        [Description("Only this set: game-icons, pixelarticons or ph. Default: all three.")] string? set = null,
        [Description("Only names that hold this text, such as trophy or skull.")] string? filter = null,
        [Description("How many names to skip. Default 0.")] int skip = 0,
        [Description("How many names to give, 1 to 200. Default 100.")] int take = DefaultPage)
    {
        var wanted = set?.Trim().TrimEnd(':').ToLowerInvariant();
        if (!string.IsNullOrEmpty(wanted) && !ShippedIcons.Sets.Contains(wanted))
            return McpResults.Error($"There is no icon set '{Shorten(set)}'. They are: {string.Join(", ", ShippedIcons.Sets)}.");
        var text = filter?.Trim().ToLowerInvariant();
        var all = ShippedIcons.Sets
            .Where(name => string.IsNullOrEmpty(wanted) || name == wanted)
            .SelectMany(name => ShippedIcons.Names(name).Select(icon => $"{name}:{icon}"))
            .Where(icon => string.IsNullOrEmpty(text) || icon.Contains(text, StringComparison.Ordinal))
            .ToList();
        skip = Math.Max(0, skip);
        return McpResults.Ok(new
        {
            rule = $"A name is {IconNames.Rule}. Only the three sets below ship with the client; mdi- names are drawn from its font and are not listed.",
            sets = ShippedIcons.Sets.Select(name => new { set = name, prefix = name + ":", count = ShippedIcons.Names(name).Count }),
            matching = all.Count,
            skip,
            icons = all.Skip(skip).Take(Math.Clamp(take, 1, MaxPage)),
        });
    }

    private static string Shorten(string? text) => text is null ? "" : text.Length > 32 ? text[..32] + "..." : text;
}
