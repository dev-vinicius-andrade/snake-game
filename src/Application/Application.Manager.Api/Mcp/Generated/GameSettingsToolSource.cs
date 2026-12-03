using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Mcp.Tools;
using Domain.Game.Settings;
using Domain.Game.Settings.Formulas;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Mcp.Generated;

/// <summary>
/// One pair of tools per category of the game settings schema (docs/research/CONFIG_ENGINE.md, 2.5, decision 6): <c>rules_&lt;category&gt;</c> reads the
/// category (values, defaults, ranges, units, when a change applies, formulas with their inputs) and <c>change_rules_&lt;category&gt;</c> changes it in two
/// calls, one optional typed argument per setting, named as the key's property (<c>shotCostMass</c>). The category is in snake case (<c>rules_kept_lives</c>).
/// Both go through <see cref="IGameSettingsService"/> and <see cref="McpGameSettingsWrites"/> exactly as <c>game_settings</c> and <c>change_game_settings</c>
/// do: a typed front, never a second path. A setting added to a settings record shows up here with no tool code. A category whose settings are all owner only
/// has owner-only tools; a non-owner's tools never name an owner-only setting.
/// </summary>
public sealed class GameSettingsToolSource : IMcpGeneratedToolSource, IDisposable
{
    public const string ReadPrefix = "rules_";
    public const string WritePrefix = "change_rules_";
    public const string Confirm = "confirm";

    private readonly IGameSettingsService _settings;
    private readonly McpGameSettingsWrites _writes;
    private readonly McpConfigRevisionWatcher? _watcher;
    private readonly ConcurrentDictionary<bool, Built> _built = new();

    public GameSettingsToolSource(IGameSettingsService settings, McpGameSettingsWrites writes, McpConfigRevisionWatcher? watcher = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _writes = writes ?? throw new ArgumentNullException(nameof(writes));
        _watcher = watcher;
        if (_watcher is not null) _watcher.RevisionChanged += OnRevisionChanged;
    }

    public event EventHandler? Changed;

    /// <summary>A category's pair and how its arguments map to keys.</summary>
    private sealed record CategoryTools(string Category, string ReadName, string WriteName, IReadOnlyDictionary<string, string> KeyOfArgument);

    private sealed record Built(IReadOnlyList<McpGeneratedTool> Tools, IReadOnlyDictionary<string, CategoryTools> ByName);

    public IReadOnlyList<McpGeneratedTool> Tools(bool isOwner) => BuiltFor(isOwner).Tools;

    public ValueTask<CallToolResult> CallAsync(McpGeneratedCall call, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);
        if (!BuiltFor(call.IsOwner).ByName.TryGetValue(call.Name, out var category)) throw McpGeneratedTools.UnknownTool(call.Name);
        var result = call.Name == category.ReadName ? Read(category, call) : Change(category, call);
        return ValueTask.FromResult(result);
    }

    /// <summary>A category's name as tool names use it: lower case, every run of other characters one underscore (<c>Kept lives</c> to <c>kept_lives</c>).</summary>
    public static string SnakeCase(string category)
    {
        var text = new StringBuilder();
        foreach (var character in (category ?? "").Trim().ToLowerInvariant())
        {
            if (character is (>= 'a' and <= 'z') or (>= '0' and <= '9')) text.Append(character);
            else if (text.Length > 0 && text[^1] != '_') text.Append('_');
        }
        return text.ToString().TrimEnd('_');
    }

    /// <summary>
    /// The argument of each setting of a category: the key's property (<c>snakeRules.shotCostMass</c> to <c>shotCostMass</c>); when two settings of the
    /// category share it, or it is <c>confirm</c>, the group in front (<c>snakeRulesShotCostMass</c>).
    /// </summary>
    public static IReadOnlyDictionary<string, string> ArgumentsOf(IEnumerable<SettingDescriptor> settings)
    {
        var list = settings.ToList();
        var shared = list.GroupBy(setting => PropertyOf(setting.Key), StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        return list.ToDictionary(setting => setting.Key, setting =>
        {
            var property = PropertyOf(setting.Key);
            if (!shared.Contains(property) && property != Confirm) return property;
            var group = setting.Key.Contains('.') ? setting.Key[..setting.Key.IndexOf('.')] : "";
            return group + char.ToUpperInvariant(property[0]) + property[1..];
        }, StringComparer.Ordinal);
    }

    public void Dispose()
    {
        if (_watcher is not null) _watcher.RevisionChanged -= OnRevisionChanged;
    }

    private void OnRevisionChanged(object? sender, string revision)
    {
        _built.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private Built BuiltFor(bool isOwner) => _built.GetOrAdd(isOwner, Build);

    private Built Build(bool isOwner)
    {
        var view = _settings.Schema(isOwner);
        var everyone = isOwner ? _settings.Schema(isOwner: false).Categories.ToHashSet(StringComparer.Ordinal) : null;
        var tools = new List<McpGeneratedTool>();
        var byName = new Dictionary<string, CategoryTools>(StringComparer.Ordinal);
        foreach (var category in view.Categories)
        {
            var settings = view.Settings.Where(setting => setting.Category == category).ToList();
            var snake = SnakeCase(category);
            if (settings.Count == 0 || snake.Length == 0) continue;
            var arguments = ArgumentsOf(settings);
            var pair = new CategoryTools(category, ReadPrefix + snake, WritePrefix + snake,
                arguments.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal));
            var ownerOnly = everyone is not null && !everyone.Contains(category);
            tools.Add(new McpGeneratedTool(pair.ReadName, ReadDescription(category, pair.WriteName, settings, arguments), ReadSchema(), Write: false, ownerOnly) { Pair = pair.ReadName });
            tools.Add(new McpGeneratedTool(pair.WriteName, WriteDescription(category, pair.ReadName), WriteSchema(settings, arguments), Write: true, ownerOnly) { Pair = pair.ReadName });
            byName[pair.ReadName] = pair;
            byName[pair.WriteName] = pair;
        }
        return new Built(tools, byName);
    }

    private CallToolResult Read(CategoryTools category, McpGeneratedCall call)
    {
        if (call.Arguments.Count > 0) return UnknownArguments(category.ReadName, call.Arguments.Keys, []);
        var view = _settings.Schema(call.IsOwner);
        var state = _settings.Current(call.IsOwner);
        var argumentOf = category.KeyOfArgument.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
        var rows = view.Settings.Where(setting => setting.Category == category.Category && argumentOf.ContainsKey(setting.Key) && state.Values.ContainsKey(setting.Key))
            .Select(setting =>
            {
                var row = new Dictionary<string, object?> { ["argument"] = argumentOf[setting.Key] };
                foreach (var (name, value) in AdminGameSettingsController.Describe(setting)) row[name] = value;
                row["value"] = state.Values[setting.Key];
                row["changed"] = !Equals(state.Values[setting.Key], state.Defaults[setting.Key]);
                return row;
            })
            .ToList();
        return McpResults.Ok(new { category = category.Category, revision = state.Revision, changeWith = category.WriteName, settings = rows });
    }

    private CallToolResult Change(CategoryTools category, McpGeneratedCall call)
    {
        var unknown = call.Arguments.Keys.Where(name => name != Confirm && !category.KeyOfArgument.ContainsKey(name)).ToList();
        if (unknown.Count > 0) return UnknownArguments(category.WriteName, unknown, category.KeyOfArgument.Keys);
        string? confirm = null;
        if (call.Arguments.TryGetValue(Confirm, out var token) && token.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            if (token.ValueKind != JsonValueKind.String) return McpResults.Error("confirm is the confirmToken the first call gave, a text. Nothing was changed.");
            confirm = token.GetString();
        }
        // In the category's order, whatever order they came in, so the same change always binds the confirm token the same.
        var changes = category.KeyOfArgument
            .Where(pair => call.Arguments.TryGetValue(pair.Key, out var value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
            .Select(pair => new Domain.Game.Settings.SettingChange(pair.Value, call.Arguments[pair.Key].Clone()))
            .ToList();
        return _writes.Change(call.Caller, new { changes = GameSettingsWords.Canonical(changes) }, changes, confirm, category.WriteName);
    }

    private static CallToolResult UnknownArguments(string tool, IEnumerable<string> unknown, IEnumerable<string> known)
    {
        var names = known.ToList();
        var them = string.Join(", ", unknown.Select(name => $"'{Shorten(name)}'"));
        return McpResults.Error(names.Count == 0
            ? $"{tool} takes no arguments, so {them} was refused. Nothing was changed."
            : $"{tool} has no argument {them}. Its arguments are: {string.Join(", ", names)}, and confirm. Nothing was changed.");
    }

    private static string ReadDescription(string category, string writeName, IReadOnlyList<SettingDescriptor> settings, IReadOnlyDictionary<string, string> arguments)
        => $"The {category} rules of the game, as they are now: for each setting its argument (the name {writeName} takes), key, label, description, kind "
           + "(number, integer, boolean or formula), least and largest value, step, unit, when a change applies (live: next tick; nextLife; newRooms; restart), "
           + "default, value in force and whether it differs from the default; a formula also its inputs (name, label, least, largest, example), the names of the "
           + "settings it may use and whether its result is whole. The settings: "
           + string.Join("; ", settings.Select(setting => $"{arguments[setting.Key]} ({setting.Label})")) + ". Read only, takes no arguments.";

    private static string WriteDescription(string category, string readName)
        => $"Changes {category} rules of the game, the ones given and nothing else, all or none: one optional argument per setting, named and typed as {readName} "
           + "lists them (a formula's value is its text). Every value is checked exactly as change_game_settings checks it: its kind, its range, the rules its "
           + "group keeps, and a formula must parse and stay in its range on a grid of its inputs. A change applies as its setting says (most on the next tick of "
           + "every room). " + McpDescriptions.TwoCalls;

    private static JsonElement ReadSchema()
        => JsonSerializer.SerializeToElement(new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(), ["additionalProperties"] = false });

    private static JsonElement WriteSchema(IReadOnlyList<SettingDescriptor> settings, IReadOnlyDictionary<string, string> arguments)
    {
        var properties = new JsonObject();
        foreach (var setting in settings) properties[arguments[setting.Key]] = ArgumentSchema(setting);
        properties[Confirm] = new JsonObject { ["type"] = "string", ["description"] = McpDescriptions.Confirm };
        return JsonSerializer.SerializeToElement(new JsonObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false });
    }

    /// <summary>One argument: its JSON type from the setting's kind, its range, and a description that says the rest.</summary>
    private static JsonObject ArgumentSchema(SettingDescriptor setting)
    {
        var schema = new JsonObject
        {
            ["type"] = setting.Type switch
            {
                SettingTypes.Integer => "integer",
                SettingTypes.Boolean => "boolean",
                SettingTypes.Formula => "string",
                _ => "number",
            },
            ["description"] = ArgumentDescription(setting),
        };
        if (setting.Type == SettingTypes.Formula)
        {
            schema["maxLength"] = Formula.MaxLength;
            return schema;
        }
        if (setting.Type == SettingTypes.Boolean) return schema;
        if (setting.Min is { } min) schema["minimum"] = min;
        if (setting.Max is { } max) schema["maximum"] = max;
        return schema;
    }

    private static string ArgumentDescription(SettingDescriptor setting)
    {
        var text = new StringBuilder(setting.Label.TrimEnd('.')).Append('.');
        if (!string.IsNullOrWhiteSpace(setting.Description)) text.Append(' ').Append(setting.Description.Trim());
        if (setting.Type == SettingTypes.Formula)
        {
            text.Append(" A formula over its inputs ").Append(string.Join(", ", setting.Inputs.Select(input => input.Name)));
            if (setting.Names.Count > 0) text.Append(" and the settings ").Append(string.Join(", ", setting.Names));
            text.Append("; its result is kept from ").Append(Number(setting.Min)).Append(" to ").Append(Number(setting.Max));
            if (setting.Integer) text.Append(", whole");
            text.Append('.');
        }
        else if (setting.Min is not null || setting.Max is not null)
        {
            text.Append(" From ").Append(Number(setting.Min)).Append(" to ").Append(Number(setting.Max));
            if (!string.IsNullOrEmpty(setting.Unit)) text.Append(' ').Append(setting.Unit);
            text.Append('.');
        }
        text.Append(" Applies: ").Append(AdminGameSettingsController.AppliesName(setting.Applies)).Append('.');
        text.Append(" Default: ").Append(GameSettingsService.Text(setting.Default)).Append('.');
        text.Append(" Key: ").Append(setting.Key).Append('.');
        return text.ToString();
    }

    private static string Number(double? value) => value is { } number ? number.ToString(CultureInfo.InvariantCulture) : "any";

    private static string PropertyOf(string key) => key.Contains('.') ? key[(key.LastIndexOf('.') + 1)..] : key;

    private static string Shorten(string text) => text.Length <= 64 ? text : text[..64] + "…";
}
