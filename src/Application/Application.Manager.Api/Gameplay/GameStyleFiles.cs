using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Domain.Game.Rules;
using Domain.Game.Settings;
using McpGameplayWrites = Application.Manager.Api.Mcp.McpGameplayWrites;
using RuleMechanicParts = Application.Manager.Api.Mcp.RuleMechanicParts;

namespace Application.Manager.Api.Gameplay;

/// <summary>A text of a style in the two languages of the site.</summary>
public sealed record GameStyleText(string En, string Pt);

/// <summary>
/// A game style that holds up (docs/GAME_STYLES.md): its id (the file's name), names and descriptions, the settings it gives by key (as the schema spells
/// them; every other setting goes back to its default when it is applied) and the rule mechanics that replace the ones in force (versions not read).
/// </summary>
public sealed record GameStyle(string Id, GameStyleText Name, GameStyleText Description, IReadOnlyDictionary<string, JsonElement> Settings,
    IReadOnlyList<RuleMechanicDefinition> RuleMechanics);

/// <summary>
/// One file of the styles folder as the manager read it: its id (the file name without <c>.json</c>), the name and description it could read (the id and
/// nothing when it could not), the style when the file holds up, and every reason it does not. <see cref="Sha"/> is the file's blob sha on GitHub.
/// </summary>
public sealed record GameStyleEntry(string Id, string FileName, string? Sha, GameStyleText Name, GameStyleText Description, GameStyle? Style,
    IReadOnlyList<SettingError> Errors)
{
    public bool Valid => Style is not null && Errors.Count == 0;
}

/// <summary>
/// The file of a game style (docs/GAME_STYLES.md): <c>{ format: "snake-game-style", version: 1, id, name: { en, pt }, description?: { en, pt },
/// settings: { key: value }, ruleMechanics?: [rule] }</c>. <see cref="Read"/> checks a file exactly as the manager does before it lists a style as one that
/// can be applied (the same checks as an import of the settings and a save of the rule mechanics, against the defaults of the rest of the config), and the
/// test <c>GameStyleFilesTests</c> runs it on every file of the repository's <c>game-styles/</c>; <see cref="Write"/> writes one as the export does.
/// </summary>
public static partial class GameStyleFiles
{
    public const string Format = "snake-game-style";
    public const int Version = 1;

    /// <summary>The largest file read: 512 KB.</summary>
    public const int MaxBytes = 512 * 1024;

    /// <summary>The most files of the folder read; the others are left out and a note says so.</summary>
    public const int MaxFiles = 100;

    public const int MinIdLength = 2;
    public const int MaxIdLength = 64;
    public const int MaxNameLength = 64;
    public const int MaxDescriptionLength = 500;
    public const string Extension = ".json";

    /// <summary>The fields of a style file, in the order <see cref="Write"/> writes them.</summary>
    public static IReadOnlyList<string> Fields { get; } = ["format", "version", "id", "name", "description", "settings", "ruleMechanics"];

    /// <summary>Ids a style cannot have: the routes under <c>/admin/gameplay/styles</c> that are not a style.</summary>
    public static IReadOnlySet<string> ReservedIds { get; } = new HashSet<string>(StringComparer.Ordinal) { "export", "refresh" };

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex IdRegex();

    private static readonly JsonSerializerOptions WriteOptions = new(GameplayConfig.Json) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true };

    /// <summary>The id a file of that name must have: its name without <c>.json</c>.</summary>
    public static string IdOf(string fileName)
        => fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? fileName[..^Extension.Length] : fileName;

    /// <summary>Why <paramref name="id"/> cannot be the id of a style; null when it can.</summary>
    public static string? IdError(string? id)
    {
        if (string.IsNullOrEmpty(id)) return "Give the style an id: lower-case letters, digits and dashes (classic, big-maps).";
        if (id.Length < MinIdLength || id.Length > MaxIdLength) return $"An id is {MinIdLength} to {MaxIdLength} characters long.";
        if (!IdRegex().IsMatch(id)) return "An id is lower-case letters and digits in words joined by single dashes (classic, big-maps).";
        if (ReservedIds.Contains(id)) return $"'{id}' cannot be the id of a style.";
        return null;
    }

    /// <summary>Why <paramref name="text"/> cannot be a name (at most <paramref name="most"/> characters) or a description of a style; null when it can.</summary>
    public static string? TextError(string text, int most)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > most) return $"It is at most {most} characters long.";
        return text.Any(character => char.IsControl(character) || character is '<' or '>') ? "It has no control characters and no < or >." : null;
    }

    /// <summary>The entry of a file that was not read because it is larger than <see cref="MaxBytes"/>.</summary>
    public static GameStyleEntry TooBig(string fileName, string? sha)
        => Unread(fileName, sha, $"The file is larger than {MaxBytes / 1024} KB.");

    /// <summary>The entry of a file that holds no style, with the reason.</summary>
    public static GameStyleEntry Unread(string fileName, string? sha, string message)
    {
        var id = IdOf(fileName);
        return new GameStyleEntry(id, fileName, sha, new GameStyleText(id, id), new GameStyleText("", ""), null, [new SettingError("", message)]);
    }

    /// <summary>
    /// Reads the file <paramref name="fileName"/> (<c>classic.json</c>) of text <paramref name="text"/> and checks it: the format, the version, the id (the
    /// file name without <c>.json</c>), the names, every setting (a key of the schema, owner-only ones included, and a value it takes, as an import checks it)
    /// and the rule mechanics (as a save checks them, with the settings at the style's values), then the whole config the style makes of the defaults.
    /// </summary>
    public static GameStyleEntry Read(string fileName, string text, string? sha = null)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(text);
        var id = IdOf(fileName);
        if (Encoding.UTF8.GetByteCount(text) > MaxBytes) return TooBig(fileName, sha);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 64 });
        }
        catch (JsonException exception)
        {
            return Unread(fileName, sha, $"The file is not JSON: {exception.Message}");
        }
        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Unread(fileName, sha, $"A style is a JSON object: {{ \"format\": \"{Format}\", \"version\": {Version}, ... }}.");
            var errors = new List<SettingError>();
            foreach (var property in root.EnumerateObject().Where(property => !Fields.Contains(property.Name, StringComparer.Ordinal)))
                errors.Add(new SettingError(property.Name, $"A style has no field '{Shorten(property.Name)}'. Its fields are: {string.Join(", ", Fields)}."));

            if (!root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String || format.GetString() != Format)
                errors.Add(new SettingError("format", $"The format of a style is \"{Format}\"."));
            if (!root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != Version)
                errors.Add(new SettingError("version", $"This manager reads styles of version {Version}."));

            // The id is the file name: a valid file name and the same id in the file make a valid id.
            var written = root.TryGetProperty("id", out var idElement) && idElement.ValueKind == JsonValueKind.String ? idElement.GetString() : null;
            if (IdError(id) is { } fileError) errors.Add(new SettingError("id", $"The file name does not make an id: {fileError}"));
            else if (written is null) errors.Add(new SettingError("id", $"Give the style its id, the file name without .json: \"{id}\"."));
            else if (written != id) errors.Add(new SettingError("id", $"The id must be the file name without .json: \"{id}\"."));

            var name = root.TryGetProperty("name", out var nameElement)
                ? ReadText(nameElement, "name", required: true, MaxNameLength, errors)
                : Missing(errors, "name", "Give the style a name in English and Portuguese: { \"en\": \"...\", \"pt\": \"...\" }.");
            var description = root.TryGetProperty("description", out var descriptionElement)
                ? ReadText(descriptionElement, "description", required: false, MaxDescriptionLength, errors)
                : new GameStyleText("", "");

            var settings = ReadSettings(root, errors);
            var rules = ReadRules(root, errors);
            var shownName = new GameStyleText(name.En.Length > 0 ? name.En : id, name.Pt.Length > 0 ? name.Pt : name.En.Length > 0 ? name.En : id);
            if (errors.Count == 0) errors.AddRange(Holds(settings, rules));
            var style = errors.Count == 0 ? new GameStyle(id, name, description, settings, rules) : null;
            return new GameStyleEntry(id, fileName, sha, shownName, description, style, errors);
        }
    }

    /// <summary>What the config a style makes of the defaults refuses: the values (as an import), the rules (as a save), then the config as a whole.</summary>
    private static IEnumerable<SettingError> Holds(IReadOnlyDictionary<string, JsonElement> settings, IReadOnlyList<RuleMechanicDefinition> rules)
    {
        var defaults = GameplayConfig.Defaults;
        var changes = settings.Select(pair => new SettingChange(pair.Key, pair.Value)).ToList();
        var settingErrors = GameSettings.Check(defaults, changes);
        if (settingErrors.Count > 0) return settingErrors;
        var config = GameSettings.Apply(defaults, changes) with { RuleMechanics = rules.ToList() };
        var ruleErrors = RuleMechanicRules.Errors(rules, config);
        if (ruleErrors.Count > 0)
            return RuleMechanicWords.Problems(ruleErrors, null).Select(problem => new SettingError(GameSettingsService.RuleMechanicsKey, problem));
        try
        {
            GameplayConfigStore.Prepare(config);
            return [];
        }
        catch (ArgumentException exception)
        {
            return [new SettingError("", McpGameplayWrites.Refusal(exception))];
        }
    }

    private static GameStyleText Missing(List<SettingError> errors, string field, string message)
    {
        errors.Add(new SettingError(field, message));
        return new GameStyleText("", "");
    }

    private static GameStyleText ReadText(JsonElement element, string field, bool required, int most, List<SettingError> errors)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return Missing(errors, field, $"The {field} of a style is {{ \"en\": \"...\", \"pt\": \"...\" }}.");
        foreach (var property in element.EnumerateObject().Where(property => property.Name is not ("en" or "pt")))
            errors.Add(new SettingError($"{field}.{Shorten(property.Name)}", $"The {field} has an English (en) and a Portuguese (pt) text only."));
        string Text(string language)
        {
            if (!element.TryGetProperty(language, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                if (required) errors.Add(new SettingError($"{field}.{language}", $"Give the {field} in {(language == "en" ? "English" : "Portuguese")}."));
                return "";
            }
            if (value.ValueKind != JsonValueKind.String)
            {
                errors.Add(new SettingError($"{field}.{language}", "It is a text."));
                return "";
            }
            var text = value.GetString()!.Trim();
            if (required && text.Length == 0) errors.Add(new SettingError($"{field}.{language}", $"Give the {field} in {(language == "en" ? "English" : "Portuguese")}."));
            if (TextError(text, most) is { } wrong) errors.Add(new SettingError($"{field}.{language}", wrong));
            return text;
        }
        return new GameStyleText(Text("en"), Text("pt"));
    }

    private static Dictionary<string, JsonElement> ReadSettings(JsonElement root, List<SettingError> errors)
    {
        var settings = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (!root.TryGetProperty("settings", out var element) || element.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new SettingError("settings", "A style has its settings as { \"key\": value } (game_settings_schema lists the keys); {} for every one at its default."));
            return settings;
        }
        var known = GameSettings.Schema.ToDictionary(setting => setting.Key, setting => setting.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var property in element.EnumerateObject())
        {
            if (!known.TryGetValue(property.Name, out var key)) errors.Add(new SettingError(Shorten(property.Name), GameSettingsService.UnknownSetting));
            else if (!settings.TryAdd(key, property.Value.Clone())) errors.Add(new SettingError(key, "The setting is given twice."));
        }
        return settings;
    }

    private static List<RuleMechanicDefinition> ReadRules(JsonElement root, List<SettingError> errors)
    {
        var rules = new List<RuleMechanicDefinition>();
        if (!root.TryGetProperty("ruleMechanics", out var element) || element.ValueKind == JsonValueKind.Null) return rules;
        if (element.ValueKind != JsonValueKind.Array)
        {
            errors.Add(new SettingError(GameSettingsService.RuleMechanicsKey, "The rule mechanics of a style are a list of rules ([] or left out for none)."));
            return rules;
        }
        // Refused for the size before any rule is read.
        if (element.GetArrayLength() > RuleMechanicLimits.MaxRules)
        {
            errors.Add(new SettingError(GameSettingsService.RuleMechanicsKey, $"There may be at most {RuleMechanicLimits.MaxRules} rule mechanics."));
            return rules;
        }
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            var path = $"{GameSettingsService.RuleMechanicsKey}[{index++}]";
            if (item.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new SettingError(path, "Each rule mechanic is an object, as rule_mechanics shows them."));
                continue;
            }
            var read = RuleMechanicParts.Parse(item.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone()));
            if (read.Rule is null) errors.Add(new SettingError(path, read.Error ?? "That is not a rule mechanic."));
            else rules.Add(read.Rule with { Version = RuleMechanicDefinition.CurrentVersion });
        }
        return rules;
    }

    /// <summary>
    /// A style file's text: the fields in the order of <see cref="Fields"/>, the settings in the order of the schema (values as the schema gives them: whole
    /// numbers, numbers, true/false, formulas as text), the rules without their version (the server keeps it), indented by two spaces, ending in a new line.
    /// </summary>
    public static string Write(string id, GameStyleText name, GameStyleText description, IReadOnlyDictionary<string, object> settings, IEnumerable<RuleMechanicDefinition> rules)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(rules);
        var values = new JsonObject();
        foreach (var setting in GameSettings.Schema.Where(setting => settings.ContainsKey(setting.Key)))
            values[setting.Key] = JsonSerializer.SerializeToNode(settings[setting.Key], settings[setting.Key].GetType(), WriteOptions);
        var list = new JsonArray();
        foreach (var rule in rules)
        {
            var node = (JsonObject)JsonSerializer.SerializeToNode(rule, WriteOptions)!;
            node.Remove("version");
            list.Add(node);
        }
        var document = new JsonObject
        {
            ["format"] = Format,
            ["version"] = Version,
            ["id"] = id,
            ["name"] = new JsonObject { ["en"] = name.En, ["pt"] = name.Pt },
            ["description"] = new JsonObject { ["en"] = description.En, ["pt"] = description.Pt },
            ["settings"] = values,
            ["ruleMechanics"] = list,
        };
        return document.ToJsonString(WriteOptions).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    private static string Shorten(string text) => text.Length <= 64 ? text : text[..64] + "…";
}
