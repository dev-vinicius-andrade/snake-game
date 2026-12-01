using System.Text.RegularExpressions;

namespace Library.Commons.Game.Domain.Entities;

/// <summary>
/// The names an icon may have wherever the server stores or checks one (an achievement, a perk, a custom event; docs/ACHIEVEMENTS.md, Icons). The client draws
/// three sets that ship with it, named by their Iconify prefix (<c>game-icons:snake</c>, <c>pixelarticons:trophy</c>, <c>ph:crown-fill</c>), and any Material Design
/// Icons name from its font (<c>mdi-trophy</c>). This is the one place the allowed prefixes are written; it checks the shape of a name, not that the client has it
/// (the manager's <c>icons</c> tool lists the ones it ships).
/// </summary>
public static partial class IconNames
{
    /// <summary>The prefixes of the icon sets the client ships, each with its colon.</summary>
    public static IReadOnlyList<string> SetPrefixes { get; } = ["game-icons:", "pixelarticons:", "ph:"];

    /// <summary>The prefix of a Material Design Icons name.</summary>
    public const string MaterialPrefix = "mdi-";

    [GeneratedRegex("^(game-icons:|pixelarticons:|ph:|mdi-)[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex Shape();

    /// <summary>Whether the text is a set prefix or <c>mdi-</c> followed by small letters and digits joined by single dashes.</summary>
    public static bool IsValid(string? icon) => icon is not null && Shape().IsMatch(icon);

    /// <summary>The rule in words, for a message.</summary>
    public static string Rule => "game-icons:name, pixelarticons:name, ph:name or mdi-name (small letters, digits and single dashes)";
}
