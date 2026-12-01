using System.ComponentModel;
using System.Text.Json;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>Changes the numbers of the perks and the options all perks share (docs/PERKS.md). Two calls each; see <see cref="McpGameplayWrites"/>.</summary>
[McpServerToolType]
[McpWriteTools]
public sealed class PerkWriteTools(McpGameplayWrites writes, IHttpContextAccessor http)
{
    /// <summary>A perk's id and texts stay as they are, and its script is only ever edited on the admin page (it is code that runs on the game servers).</summary>
    private static readonly IReadOnlySet<string> NotHere = new HashSet<string>(StringComparer.Ordinal) { "id", "name", "icon", "description", "script", "effect", "amount" };

    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = "change_perk", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes the numbers of one perk: its settings (foodsRequired, enabled, cooldownSeconds, durationSeconds, rooms, excludedRooms), the amounts of its effects, "
                 + "and its tiers. Its id, texts and script are not changed here. " + McpDescriptions.TwoCalls)]
    public CallToolResult ChangePerk(
        [Description("The id of the perk, as gameplay_config part 'perks' lists it.")] string perkId,
        [Description(McpDescriptions.ChangesParameter + " May be left out.")] Dictionary<string, JsonElement>? changes = null,
        [Description("New amounts of effects the perk already has, by effect name (for example {\"Magnet\": 80}); for an effect with a target, name it as Effect:target "
                     + "(for example EventResistance:lightning). May be left out.")]
        Dictionary<string, double>? effectAmounts = null,
        [Description("The whole new list of tiers after the first (each with foodsRequired, multiplier and rewardOnly), replacing the old list. May be left out to keep them.")]
        List<PerkTier>? tiers = null,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        if ((changes is null || changes.Count == 0) && (effectAmounts is null || effectAmounts.Count == 0) && tiers is null)
            return McpResults.Error("No changes were given. Nothing was changed.");
        var arguments = new
        {
            perkId = GameplayParts.Normalize(perkId),
            changes = McpResults.Canonical(changes),
            effectAmounts = effectAmounts is null ? null : new SortedDictionary<string, double>(effectAmounts, StringComparer.Ordinal),
            tiers,
        };
        return writes.Run(Caller, "change_perk", arguments, confirm, config => PlanPerk(config, perkId, changes, effectAmounts, tiers));
    }

    [McpServerTool(Name = "change_perk_options", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes the options all perks share: enabled (every perk at once), shotSpreadDegrees (the spread of a volley), burstIntervalMilliseconds, killFoodsCredit, "
                 + "extraLifeKeepShare, extraLifeProtectSeconds. " + McpDescriptions.TwoCalls + " " + McpDescriptions.Changes)]
    public CallToolResult ChangePerkOptions([Description(McpDescriptions.ChangesParameter)] Dictionary<string, JsonElement> changes, [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        if (changes is null || changes.Count == 0) return McpResults.Error("No changes were given. Nothing was changed.");
        return writes.Run(Caller, "change_perk_options", new { changes = McpResults.Canonical(changes) }, confirm, config =>
        {
            var patched = SettingsPatch.Apply(config.Perks, changes, "The perk options");
            return patched.Error is not null
                ? GameplayPlan.Refused(patched.Error)
                : GameplayPlan.Of(config with { Perks = patched.Value! }, patched.Changes.Select(change => $"Perk options: {change}."));
        });
    }

    private static GameplayPlan PlanPerk(GameplayConfig config, string perkId, IReadOnlyDictionary<string, JsonElement>? changes,
        IReadOnlyDictionary<string, double>? effectAmounts, List<PerkTier>? tiers)
    {
        var perk = config.Perks.Perks.FirstOrDefault(candidate => GameplayParts.SameId(candidate.Id, perkId));
        if (perk is null)
            return GameplayPlan.Refused($"There is no perk '{Shorten(perkId)}'. The perks are: {string.Join(", ", config.Perks.Perks.Select(candidate => candidate.Id))}.");
        var label = $"The perk '{perk.Id}'";
        var patched = SettingsPatch.Apply(perk, changes, label, NotHere);
        if (patched.Error is not null) return GameplayPlan.Refused(patched.Error);
        var next = patched.Value!;
        var lines = patched.Changes.Select(change => $"Perk '{perk.Id}': {change}.").ToList();

        if (effectAmounts is { Count: > 0 })
        {
            var effects = perk.AllEffects().ToList();
            foreach (var (name, amount) in effectAmounts.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                if (double.IsNaN(amount) || double.IsInfinity(amount)) return GameplayPlan.Refused($"{label}: the amount of {Shorten(name)} must be a number.");
                var (effectName, target) = SplitEffect(name);
                var matching = effects.Select((entry, index) => (entry, index))
                    .Where(pair => string.Equals(pair.entry.Effect.ToString(), effectName, StringComparison.OrdinalIgnoreCase)
                                   && (target is null || string.Equals(pair.entry.Target ?? "", target, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                var known = string.Join(", ", effects.Select(EffectName));
                if (matching.Count == 0) return GameplayPlan.Refused($"{label} has no effect '{Shorten(name)}'. Its effects are: {known}.");
                if (matching.Count > 1) return GameplayPlan.Refused($"{label} has more than one effect '{Shorten(name)}': name it with its target, one of {known}.");
                var (entry, at) = matching[0];
                if (entry.Amount.Equals(amount)) continue;
                effects[at] = entry with { Amount = amount };
                lines.Add($"Perk '{perk.Id}': the amount of {EffectName(entry)} from {Number(entry.Amount)} to {Number(amount)}.");
            }
            next = next with { Effects = effects, Effect = null, Amount = 0 };
        }

        if (tiers is not null)
        {
            var old = JsonSerializer.Serialize(perk.Tiers, McpResults.Json);
            var fresh = JsonSerializer.Serialize(tiers, McpResults.Json);
            if (old != fresh)
            {
                next = next with { Tiers = tiers.ToList() };
                lines.Add($"Perk '{perk.Id}': tiers from {old} to {fresh}.");
            }
        }

        var perks = config.Perks.Perks.Select(candidate => ReferenceEquals(candidate, perk) ? next : candidate).ToList();
        return GameplayPlan.Of(config with { Perks = config.Perks with { Perks = perks } }, lines);
    }

    private static (string Effect, string? Target) SplitEffect(string name)
    {
        var parts = name.Split(':', 2, StringSplitOptions.TrimEntries);
        return (parts[0], parts.Length > 1 ? parts[1] : null);
    }

    private static string EffectName(PerkEffectEntry entry) => string.IsNullOrWhiteSpace(entry.Target) ? entry.Effect.ToString() : $"{entry.Effect}:{entry.Target}";

    private static string Number(double value) => value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    private static string Shorten(string? text) => text is null ? "" : text.Length > 64 ? text[..64] + "..." : text;
}
