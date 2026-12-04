using System.ComponentModel;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// The cosmetics catalogue (docs/COSMETICS.md): what the shop sells and what is given by an achievement or made for a day. Read only. It is what the admin page lists,
/// switched-off cosmetics included, and holds nothing about any account: who owns or wears what is private.
/// </summary>
[McpServerToolType]
public sealed class CosmeticReadTools(ICosmeticCatalog catalog, IServiceProvider services)
{
    public const int DefaultTake = 50;
    public const int MaxTake = 100;

    [McpServerTool(Name = "cosmetics", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The cosmetics catalogue, in the order of the shop, switched-off ones included: id, kind (skin, glow, background, eyes, trail, burst, music, eat, kill), price in coins, "
                 + "colours, style (how it is drawn or, for the sound kinds music, eat and kill, which recipe of notes the game plays), enabled, the names stored by language, and how it is "
                 + "unlocked: 'sold' for a price, 'achievement' (unlockedBy: the achievement that gives it, never sold), or made for a day ('until', and 'unique' for the one with a single "
                 + "copy). heardBy says who sees or hears it: everyone, or only the player who wears it. A built-in cosmetic with no names here is named by the site. Paged "
                 + "(skip, take up to 100) and filtered by kind. Nothing about any account. " + McpDescriptions.Data)]
    public CallToolResult Cosmetics(
        [Description("Only this kind: skin, glow, background, eyes, trail, burst, music, eat or kill.")] string? kind = null,
        [Description("How many to skip, from 0.")] int skip = 0,
        [Description("How many to return, 1 to 100. Default 50.")] int take = DefaultTake)
    {
        if (!string.IsNullOrWhiteSpace(kind) && !CosmeticKinds.IsKnown(kind.Trim().ToLowerInvariant()))
            return McpResults.Error($"kind is one of {string.Join(", ", CosmeticKinds.All)}.");
        var wanted = string.IsNullOrWhiteSpace(kind) ? null : kind.Trim().ToLowerInvariant();
        var all = catalog.All().Where(item => wanted is null || item.Kind == wanted).ToList();
        var from = Math.Max(0, skip);
        var size = Math.Clamp(take, 1, MaxTake);
        return McpResults.Ok(new
        {
            total = all.Count,
            skip = from,
            take = size,
            writable = catalog.IsWritable,
            kinds = CosmeticKinds.All,
            styles = CosmeticStyles.All,
            cosmetics = all.Skip(from).Take(size).Select(item => new
            {
                item.Id,
                item.Kind,
                item.Price,
                item.Colors,
                item.Step,
                item.Style,
                item.Enabled,
                Names = item.Names ?? new Dictionary<string, string>(),
                Unlock = item.IsLocked ? "achievement" : "sold",
                item.UnlockedBy,
                Until = item.AvailableUntil,
                Unique = item.Unique ? true : (bool?)null,
                HeardBy = CosmeticKinds.OwnerOnly.Contains(item.Kind) ? "owner" : "everyone",
            }).ToList(),
        });
    }

    [McpServerTool(Name = "cosmetic_drop_samples", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("What the daily cosmetic drops would make today (UTC) and on the days after it, without making anything: for each day its date and the cosmetics, with "
                 + "id, kind, price, colours, step, enabled, names, style, unlockedBy, until (when it leaves the shop) and unique (the one with a single copy). The same as the "
                 + "Samples of the admin page's cosmetics tab, worked out from the cosmetic drop settings in force (the cosmeticDrops settings of the game settings, category Coins). "
                 + "Nothing about any account.")]
    public CallToolResult CosmeticDropSamples(
        [Description("How many days, from today: 1 to 14. Default 7.")] int days = 7)
        => McpResults.Ok(AdminCosmeticsController.SamplesOf(services.GetService<TimeProvider>() ?? TimeProvider.System,
            (services.GetService<AccountSettings>() ?? AccountSettings.Defaults).CosmeticDrops, days));
}
