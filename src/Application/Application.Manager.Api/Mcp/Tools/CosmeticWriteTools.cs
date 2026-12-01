using System.ComponentModel;
using Application.Manager.Api.Accounts;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// Makes and changes cosmetics (docs/COSMETICS.md) through <see cref="CosmeticAdmin"/> and <see cref="CosmeticRules"/>, the path and the rules of the admin page. It takes two
/// calls; see <see cref="McpCosmeticWrites"/>. Nothing here removes a cosmetic: switching it off takes it out of the shop and whoever owns it keeps it.
/// </summary>
[McpServerToolType]
[McpWriteTools]
public sealed class CosmeticWriteTools(McpCosmeticWrites writes, IHttpContextAccessor http)
{
    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = "save_cosmetic", Destructive = false, Idempotent = true, ReadOnly = false, OpenWorld = false)]
    [Description("Makes a cosmetic, or changes the one with this id (read the cosmetics tool for what exists). For a change give only what changes: a field left out keeps its value, "
                 + "and the kind of a cosmetic that exists cannot change. To make one give the id, its kind and price; skin, glow, background, eyes, trail and burst also need colours "
                 + "(#rrggbb: a background has two, the floor and its marks; the rest 1 to 8, bright enough to be seen), and the sound kinds music, eat and kill need a style (the "
                 + "recipe of notes the game plays: the cosmetics tool lists the styles of each kind) and no colours. Setting enabled to false takes it out of the shop; who owns it keeps it. "
                 + "It follows the rules of the admin page and says in plain words what is wrong. " + McpDescriptions.TwoCalls + " The names are typed text: " + McpDescriptions.Data)]
    public CallToolResult SaveCosmetic(
        [Description("The id: lower case letters, digits and dashes, 2 to 40 long (eat-bubble). Fixed once made.")] string id,
        [Description("skin, glow, background, eyes, trail, burst, music, eat or kill. Needed for a new one.")] string? kind = null,
        [Description("The price in coins, 0 to 1000000. Needed for a new one.")] int? price = null,
        [Description("The colours as #rrggbb, replacing the ones it has. A sound has none: leave this out.")] IReadOnlyList<string>? colors = null,
        [Description("For a skin: how many segments each colour covers, 1 to 20.")] int? step = null,
        [Description("The recipe of notes or the way it is drawn, one of the styles the cosmetics tool lists for the kind. An empty text takes the style off (not for a sound).")] string? style = null,
        [Description("The id of the achievement that gives it, so it is never sold. An empty text takes that off.")] string? unlockedBy = null,
        [Description("false switches it off (not in the shop; who owns it keeps it). true switches it on.")] bool? enabled = null,
        [Description("The English name, up to 40 letters.")] string? nameEn = null,
        [Description("The Portuguese name, up to 40 letters.")] string? namePt = null,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var wanted = (id ?? "").Trim();
        var given = colors?.Select(color => (color ?? "").Trim().ToLowerInvariant()).ToList();
        var arguments = new
        {
            id = wanted,
            kind = kind?.Trim().ToLowerInvariant(),
            price,
            colors = given,
            step,
            style = style?.Trim(),
            unlockedBy = unlockedBy?.Trim(),
            enabled,
            nameEn,
            namePt,
        };
        return writes.Run(Caller, "save_cosmetic", arguments, confirm, catalog =>
        {
            var current = catalog.All().FirstOrDefault(item => string.Equals(item.Id, wanted, StringComparison.Ordinal));
            var wantedKind = string.IsNullOrWhiteSpace(kind) ? current?.Kind : kind.Trim().ToLowerInvariant();
            if (current is null && (wantedKind is null || price is null))
                return CosmeticPlan.Refused($"There is no cosmetic '{wanted}' yet: to make it, give at least its kind and its price (and colours, or for a sound its style).");
            var names = new Dictionary<string, string>(current?.Names ?? new Dictionary<string, string>());
            if (nameEn is not null) names["en"] = nameEn;
            if (namePt is not null) names["pt"] = namePt;
            IReadOnlyList<string> kept = given ?? (CosmeticKinds.IsSound(wantedKind) ? [] : current?.Colors ?? []);
            var item = CosmeticAdmin.ToItem(catalog, wanted, wantedKind, price ?? current?.Price ?? 0, kept, step ?? current?.Step ?? 1, enabled ?? current?.Enabled ?? true,
                names.Count == 0 ? null : names, style ?? current?.Style, unlockedBy ?? current?.UnlockedBy);
            if (CosmeticAdmin.Check(catalog, item) is { } invalid) return CosmeticPlan.Refused($"The cosmetic was refused: {CosmeticAdmin.Explain(invalid)}.");
            var lines = current is null ? Describe(item) : Differences(current, item);
            return new CosmeticPlan(item, current, lines, null);
        });
    }

    private static string Hears(CosmeticItem item)
        => CosmeticKinds.OwnerOnly.Contains(item.Kind) ? "Only the player who wears it sees or hears it." : "Everyone in the room sees it.";

    private static List<string> Describe(CosmeticItem item)
    {
        var lines = new List<string>
        {
            $"Make the cosmetic '{item.Id}' ({item.Kind}{(item.Style is null ? "" : $", style {item.Style}")}), {(item.IsLocked ? $"given by the achievement '{item.UnlockedBy}', never sold" : $"{item.Price} coins")}, {(item.Enabled ? "on" : "off")}.",
            Hears(item),
        };
        if (item.Colors.Count > 0) lines.Add($"Colours: {string.Join(", ", item.Colors)}.");
        if (item.Names is { Count: > 0 }) lines.Add("Names: " + string.Join("; ", item.Names.OrderBy(name => name.Key).Select(name => $"{name.Key}: '{name.Value}'")) + ".");
        else lines.Add("It has no names yet: the shop shows its id until they are given.");
        return lines;
    }

    private static List<string> Differences(CosmeticItem old, CosmeticItem now)
    {
        var lines = new List<string>();
        if (old.Price != now.Price) lines.Add($"Cosmetic '{old.Id}': price from {old.Price} to {now.Price}.");
        if (!old.Colors.SequenceEqual(now.Colors))
            lines.Add($"Cosmetic '{old.Id}': colours from {(old.Colors.Count == 0 ? "none" : string.Join(", ", old.Colors))} to {(now.Colors.Count == 0 ? "none" : string.Join(", ", now.Colors))}.");
        if (old.Step != now.Step) lines.Add($"Cosmetic '{old.Id}': step from {old.Step} to {now.Step}.");
        if (old.Style != now.Style) lines.Add($"Cosmetic '{old.Id}': style from {old.Style ?? "plain"} to {now.Style ?? "plain"}.");
        if (old.UnlockedBy != now.UnlockedBy)
            lines.Add($"Cosmetic '{old.Id}': given by the achievement from {old.UnlockedBy ?? "none (sold)"} to {now.UnlockedBy ?? "none (sold)"}.");
        if (old.Enabled != now.Enabled)
            lines.Add($"Cosmetic '{old.Id}': from {(old.Enabled ? "on" : "off")} to {(now.Enabled ? "on" : "off")}{(now.Enabled ? "" : " (out of the shop; who owns it keeps it)")}.");
        foreach (var locale in new[] { "en", "pt" })
        {
            var before = old.Names?.GetValueOrDefault(locale);
            var after = now.Names?.GetValueOrDefault(locale);
            if (before != after) lines.Add($"Cosmetic '{old.Id}': {locale} name from '{before}' to '{after}'.");
        }
        return lines;
    }
}
