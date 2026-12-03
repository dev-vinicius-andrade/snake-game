using System.ComponentModel;
using System.Text.Json;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Gameplay;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using GameSettingChange = Domain.Game.Settings.SettingChange;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>One change of a game setting as the tools take it: the key and its new value (a number, or true / false).</summary>
public sealed record GameSettingChangeInput(string? Key, JsonElement Value);

/// <summary>The words the game settings tools share.</summary>
internal static class GameSettingsWords
{
    public const string What =
        "The game settings are the numbers of the game's own rules, by key (group.name, for example snakeRules.shotCostMass or massDamage.bodyShare): movement "
        + "(turn rate), size (mass per segment, widest, longest), boost (speed, cost, trail), shots (cost, cooldown, range), damage (shares of mass a hit takes, "
        + "least and most) and healing. Every value is checked against the schema (game_settings_schema): its kind (number, integer or true/false) and its range.";

    public const string Changes = "The changes, all saved or none: [{\"key\":\"snakeRules.shotCostMass\",\"value\":2},{\"key\":\"massDamage.bodyShare\",\"value\":0.1}].";

    /// <summary>The changes as the service takes them, the values copied out of the call's JSON so they outlive it.</summary>
    public static List<GameSettingChange> ChangesOf(IReadOnlyList<GameSettingChangeInput>? changes)
        => (changes ?? []).Select(change => new GameSettingChange((change?.Key ?? "").Trim(),
            change is null || change.Value.ValueKind == JsonValueKind.Undefined ? null : change.Value.Clone())).ToList();

    /// <summary>The changes in a fixed form, which the confirm token is bound to.</summary>
    public static object Canonical(IEnumerable<GameSettingChange> changes)
        => changes.Select(change => new { key = change.Key, value = change.Value is JsonElement element ? element.GetRawText() : change.Value?.ToString() }).ToList();
}

/// <summary>Reads the game settings and checks changes to them (docs/GAME_SETTINGS.md). Read only. Owner-only settings are never shown: an MCP key is not the owner.</summary>
[McpServerToolType]
public sealed class GameSettingsReadTools(IGameSettingsService settings)
{
    private const bool IsOwner = false;

    [McpServerTool(Name = "game_settings_schema", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The schema of the game settings: the categories, and for each setting its key, category, label, description, kind (number, integer or boolean), "
                 + "least and largest value, step, unit, when a change applies (live: next tick; nextLife; newRooms; restart) and default. "
                 + GameSettingsWords.What)]
    public CallToolResult GameSettingsSchema([Description("Only the settings of this category (for example Shots or Damage); left out, all of them.")] string? category = null)
    {
        var view = settings.Schema(IsOwner);
        var listed = view.Settings.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(category))
        {
            var wanted = view.Categories.FirstOrDefault(name => string.Equals(name, category.Trim(), StringComparison.OrdinalIgnoreCase));
            if (wanted is null) return McpResults.Error($"There is no category '{Shorten(category)}'. They are: {string.Join(", ", view.Categories)}.");
            listed = listed.Where(setting => setting.Category == wanted);
        }
        return McpResults.Ok(new { categories = view.Categories, settings = listed.Select(AdminGameSettingsController.Describe) });
    }

    [McpServerTool(Name = "game_settings", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The game settings in force: the revision, and for each setting its key, category, label, unit, value, default and whether it differs from the "
                 + "default. " + GameSettingsWords.What)]
    public CallToolResult GameSettings(
        [Description("Only this category (for example Shots); left out, every category.")] string? category = null,
        [Description("Only this key (for example snakeRules.shotCostMass).")] string? key = null,
        [Description("true for only the settings whose value is not the default.")] bool changedOnly = false)
    {
        var view = settings.Schema(IsOwner);
        var state = settings.Current(IsOwner);
        var listed = view.Settings.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(category))
        {
            var wanted = view.Categories.FirstOrDefault(name => string.Equals(name, category.Trim(), StringComparison.OrdinalIgnoreCase));
            if (wanted is null) return McpResults.Error($"There is no category '{Shorten(category)}'. They are: {string.Join(", ", view.Categories)}.");
            listed = listed.Where(setting => setting.Category == wanted);
        }
        if (!string.IsNullOrWhiteSpace(key))
        {
            var one = view.Settings.FirstOrDefault(setting => string.Equals(setting.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));
            if (one is null) return McpResults.Error($"There is no setting '{Shorten(key)}'. game_settings_schema lists the keys.");
            listed = listed.Where(setting => setting.Key == one.Key);
        }
        var rows = listed.Select(setting => new
            {
                key = setting.Key, category = setting.Category, label = setting.Label, unit = setting.Unit,
                value = state.Values[setting.Key], @default = state.Defaults[setting.Key], changed = !Equals(state.Values[setting.Key], state.Defaults[setting.Key]),
            })
            .Where(row => !changedOnly || row.changed)
            .ToList();
        return McpResults.Ok(new { revision = state.Revision, settings = rows });
    }

    [McpServerTool(Name = "check_game_settings", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Checks changes to the game settings against the schema and the rules each group keeps (for example the least of a hit not above the most) "
                 + "and says what is wrong, one error per key, or that they would be saved. Changes nothing. " + GameSettingsWords.What)]
    public CallToolResult CheckGameSettings([Description(GameSettingsWords.Changes)] IReadOnlyList<GameSettingChangeInput> changes)
    {
        var given = GameSettingsWords.ChangesOf(changes);
        if (given.Count == 0) return McpResults.Error("No changes were given.");
        var preview = settings.Preview(given, IsOwner);
        return McpResults.Ok(new
        {
            ok = preview.Errors.Count == 0,
            errors = preview.Errors.Select(error => new { key = error.Key, message = error.Message }),
            wouldChange = preview.Differences.Select(GameSettingsService.Line),
        });
    }

    private static string Shorten(string text) => text.Length <= 64 ? text : text[..64] + "…";
}

/// <summary>Changes the game settings (docs/GAME_SETTINGS.md) through the same service as the admin page. Every tool here takes two calls; see <see cref="McpGameSettingsWrites"/>.</summary>
[McpServerToolType]
[McpWriteTools]
public sealed class GameSettingsWriteTools(McpGameSettingsWrites writes, IHttpContextAccessor http)
{
    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = "change_game_settings", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes game settings by key, all or none. " + GameSettingsWords.What + " A change applies as its setting says (most on the next tick of every "
                 + "room). " + McpDescriptions.TwoCalls)]
    public CallToolResult ChangeGameSettings(
        [Description(GameSettingsWords.Changes)] IReadOnlyList<GameSettingChangeInput> changes,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var given = GameSettingsWords.ChangesOf(changes);
        return writes.Change(Caller, new { changes = GameSettingsWords.Canonical(given) }, given, confirm);
    }

    [McpServerTool(Name = "reset_game_settings", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Puts game settings back to their defaults: some keys, every setting of a category, or all of them (give exactly one). " + GameSettingsWords.What
                 + " " + McpDescriptions.TwoCalls)]
    public CallToolResult ResetGameSettings(
        [Description("The keys to reset, for example [\"snakeRules.shotCostMass\"].")] IReadOnlyList<string>? keys = null,
        [Description("A category to reset, for example Shots.")] string? category = null,
        [Description("true to reset every setting.")] bool all = false,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var reset = new GameSettingsReset(keys?.Select(key => (key ?? "").Trim()).ToList(), category?.Trim(), all);
        return writes.Reset(Caller, new { keys = reset.Keys, category = reset.Category, all }, reset, confirm);
    }
}
