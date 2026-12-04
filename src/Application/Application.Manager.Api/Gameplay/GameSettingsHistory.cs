using System.Text.RegularExpressions;
using Application.Manager.Api.Mcp;

namespace Application.Manager.Api.Gameplay;

/// <summary>One value a change of the game settings changed, as the change log wrote it.</summary>
public sealed record GameSettingsLoggedValue(string Key, string Old, string New);

/// <summary>
/// One change of the game settings in the change log: when, through which channel (<c>admin</c>, <c>mcp</c>), who (<c>owner</c>, <c>admin</c> or an MCP key's
/// label, never an account), the tool, whether it was applied, and each key with its old and new value.
/// </summary>
public sealed record GameSettingsLogEntry(long Id, DateTimeOffset At, string Channel, string Who, string Tool, string Outcome, string? Reason,
    string? RevisionBefore, string? RevisionAfter, IReadOnlyList<GameSettingsLoggedValue> Changes);

/// <summary>A page of the changes of the game settings, newest first; <see cref="Stored"/> is false when no log is kept, with <see cref="Note"/> saying why.</summary>
public sealed record GameSettingsLogPage(bool Stored, int Total, int Skip, int Take, IReadOnlyList<GameSettingsLogEntry> Items, string? Note);

/// <summary>
/// The change log (<see cref="McpChangeLog"/>, the log of every channel) as it is read for the game settings (docs/GAME_SETTINGS.md): the changes of the settings
/// alone, by key, and for anyone but the owner without the settings only the owner sees. A line names a setting when it reads
/// <c>key: from old to new.</c> with a key of the schema; an entry is about the settings when one of its lines does, or its tool is one of <see cref="Tools"/>.
/// For a non-owner every line of such an entry that is not a setting it sees is taken out (a line the log cut short too), and an entry left with none is left out.
/// </summary>
public sealed partial class GameSettingsHistory(IGameSettingsService settings, McpChangeLog? log = null)
{
    /// <summary>The tools whose entries are changes of the game settings, whatever their lines.</summary>
    public static IReadOnlySet<string> Tools { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        GameSettingsService.ChangeTool, GameSettingsService.ResetTool, GameSettingsTransfer.ApplyPresetTool, GameSettingsTransfer.ImportTool, GameStyles.ApplyTool,
    };

    /// <summary>
    /// The lines of a settings entry that name no setting and are kept for every reader: what a game style applied says of itself and of the rule mechanics
    /// (<c>Game style 'classic' applied.</c>, <c>Rule mechanic 'giant-slayer' added.</c>). Ids are <c>[a-z0-9-]</c>, so such a line never holds a key; a
    /// line the log cut short does not match.
    /// </summary>
    [GeneratedRegex(@"^(Game style|Rule mechanic) '[a-z0-9-]+' (applied|added|changed|removed)\.$")]
    private static partial Regex PlainLineRegex();

    private const string NoLog = "No change log is kept here.";

    [GeneratedRegex(@"^(?<key>[A-Za-z][A-Za-z0-9]*\.[A-Za-z][A-Za-z0-9]*): from (?<old>.*?) to (?<new>.*)\.$", RegexOptions.Singleline)]
    private static partial Regex LineRegex();

    /// <summary>What a non-owner reads as the reason of an entry whose reason is about settings only the owner sees, and nothing else it may read.</summary>
    public const string HiddenReason = "Refused for settings only the owner sees.";

    [GeneratedRegex(@"(?<![A-Za-z0-9.])(?<key>[A-Za-z][A-Za-z0-9]*\.[A-Za-z][A-Za-z0-9]*): ")]
    private static partial Regex ReasonKeyRegex();

    /// <summary>
    /// What a reader sees of <paramref name="entry"/>: as it is for the owner. For anyone else the reason never names a setting only the owner sees
    /// (<see cref="ReasonFor"/>, whatever the entry is about), and an entry about the settings keeps only the lines of the settings the reader sees.
    /// </summary>
    public McpChangeEntry? View(McpChangeEntry entry, bool isOwner)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (isOwner) return entry;
        var all = Keys(isOwner: true);
        var visible = Keys(isOwner: false);
        var shown = entry.Reason is null ? entry : entry with { Reason = ReasonFor(entry.Reason, all, visible) };
        var lines = entry.Summary.Split('\n');
        if (!Tools.Contains(entry.Tool) && !lines.Any(line => KeyOf(line) is { } key && all.Contains(key))) return shown;
        var kept = lines.Where(line => KeyOf(line) is { } key ? visible.Contains(key) : PlainLineRegex().IsMatch(line)).ToList();
        return kept.Count == 0 ? null : shown with { Summary = string.Join("\n", kept) };
    }

    /// <summary>
    /// The reason as a reader who sees only <paramref name="visible"/> of <paramref name="all"/> the settings may read it. A refusal is written as
    /// <c>key: message key: message</c>: each part about a setting the reader does not see is taken out. When what is left still names such a setting (or
    /// a group whose settings are all hidden, as <c>bots.</c>), or nothing is left, it reads <see cref="HiddenReason"/>.
    /// </summary>
    private static string ReasonFor(string reason, HashSet<string> all, HashSet<string> visible)
    {
        var hidden = all.Where(key => !visible.Contains(key)).ToList();
        if (hidden.Count == 0 || reason.Length == 0) return reason;
        var starts = ReasonKeyRegex().Matches(reason).Where(match => all.Contains(match.Groups["key"].Value)).ToList();
        var kept = reason;
        if (starts.Count > 0)
        {
            var parts = new List<string>();
            if (reason[..starts[0].Index].Trim() is { Length: > 0 } before) parts.Add(before);
            for (var index = 0; index < starts.Count; index++)
            {
                var end = index + 1 < starts.Count ? starts[index + 1].Index : reason.Length;
                if (visible.Contains(starts[index].Groups["key"].Value)) parts.Add(reason[starts[index].Index..end].Trim());
            }
            kept = string.Join(" ", parts);
        }
        var visibleGroups = visible.Select(GroupOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hiddenGroups = hidden.Select(GroupOf).Where(group => !visibleGroups.Contains(group)).Distinct(StringComparer.OrdinalIgnoreCase);
        var namesHidden = hidden.Any(key => kept.Contains(key, StringComparison.OrdinalIgnoreCase))
                          || hiddenGroups.Any(group => Regex.IsMatch(kept, $@"(?<![A-Za-z0-9]){Regex.Escape(group)}\.", RegexOptions.IgnoreCase));
        return kept.Length == 0 || namesHidden ? HiddenReason : kept;
    }

    private static string GroupOf(string key) => key[..Math.Max(0, key.IndexOf('.'))];

    /// <summary>The changes of the game settings, newest first, as the caller may see them.</summary>
    public GameSettingsLogPage Page(int skip, int take, bool isOwner)
    {
        if (log is null) return new GameSettingsLogPage(false, 0, Math.Max(0, skip), Math.Clamp(take, 1, McpChangeLog.MaxPage), [], NoLog);
        var all = Keys(isOwner: true);
        var page = log.Page(skip, take, withAdminPage: false, view: entry =>
        {
            var seen = View(entry, isOwner);
            return seen is not null && (Tools.Contains(seen.Tool) || seen.Summary.Split('\n').Any(line => KeyOf(line) is { } key && all.Contains(key))) ? seen : null;
        });
        var items = page.Items.Select(entry => new GameSettingsLogEntry(entry.Id, entry.At, entry.KeyLevel, entry.KeyLabel, entry.Tool, entry.Outcome, entry.Reason,
                entry.RevisionBefore, entry.RevisionAfter, entry.Summary.Split('\n').Select(Value).OfType<GameSettingsLoggedValue>().Where(value => all.Contains(value.Key)).ToList()))
            .ToList();
        return new GameSettingsLogPage(page.Stored, page.Total, page.Skip, page.Take, items, page.Note);
    }

    private HashSet<string> Keys(bool isOwner) => settings.Schema(isOwner).Settings.Select(setting => setting.Key).ToHashSet(StringComparer.Ordinal);

    private static string? KeyOf(string line) => LineRegex().Match(line) is { Success: true } match ? match.Groups["key"].Value : null;

    private static GameSettingsLoggedValue? Value(string line)
        => LineRegex().Match(line) is { Success: true } match ? new GameSettingsLoggedValue(match.Groups["key"].Value, match.Groups["old"].Value, match.Groups["new"].Value) : null;
}
