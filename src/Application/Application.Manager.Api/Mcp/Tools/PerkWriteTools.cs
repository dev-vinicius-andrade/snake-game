using System.ComponentModel;
using System.Text.Json;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>One thing a perk does, as the perk tools take it.</summary>
public sealed record PerkEffectInput(
    [property: Description("The effect, by name: Magnet, BoostSpeed, ShotSpeed, ExtraShots, Armor, FasterReload, EventResistance... (a name that is not one is refused with the list).")] string Effect,
    [property: Description("How much: above zero, and below 1 for an effect that is a share.")] double Amount,
    [property: Description("Only for EventResistance: the one world event it is about (lightning, meteors, mines or zone). Left out: all of them.")] string? Target = null);

/// <summary>
/// Adds, changes and removes perks, and changes the options all perks share (docs/PERKS.md), as the Gameplay tab does through the whole config. Two calls each; see
/// <see cref="McpGameplayWrites"/>: the config's own validation decides, the same the page's save goes through.
/// </summary>
[McpServerToolType]
[McpWriteTools]
public sealed class PerkWriteTools(McpGameplayWrites writes, IHttpContextAccessor http)
{
    /// <summary>A perk's id stays as it is, and its script is only ever edited on the admin page (it is code that runs on the game servers). The single effect of older configs is the effect list now.</summary>
    private static readonly IReadOnlySet<string> NotHere = new HashSet<string>(StringComparer.Ordinal) { "id", "script", "effect", "amount" };

    /// <summary>What a new perk's settings may not hold: what the tool takes as arguments of its own, and the script.</summary>
    private static readonly IReadOnlySet<string> NotInNewSettings = new HashSet<string>(StringComparer.Ordinal) { "id", "name", "icon", "description", "script", "effect", "amount" };

    /// <summary>The foods a new perk asks for when none is given: what the Gameplay tab's "Add a perk" starts with.</summary>
    public const int NewPerkFoods = 10;

    /// <summary>The longest perk id taken here.</summary>
    public const int MaxIdLength = 64;

    /// <summary>The longest name taken here, as <see cref="SettingsPatch"/> takes a text.</summary>
    private const int MaxNameLength = 200;

    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = "change_perk", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes one perk: its name, icon and description, its settings (foodsRequired, enabled, cooldownSeconds, durationSeconds, rooms, excludedRooms), the amounts "
                 + "of its effects or its whole list of effects, and its tiers. Its id and script are not changed here (a script is edited on the admin page only). "
                 + McpDescriptions.TwoCalls + " " + McpDescriptions.Data)]
    public CallToolResult ChangePerk(
        [Description("The id of the perk, as gameplay_config part 'perks' lists it.")] string perkId,
        [Description(McpDescriptions.ChangesParameter + " name, icon (game-icons:magnet, mdi-shield...; empty for the icon of its first effect) and description are "
                     + "changed here too. May be left out.")]
        Dictionary<string, JsonElement>? changes = null,
        [Description("New amounts of effects the perk already has, by effect name (for example {\"Magnet\": 80}); for an effect with a target, name it as Effect:target "
                     + "(for example EventResistance:lightning). May be left out. Not with effects.")]
        Dictionary<string, double>? effectAmounts = null,
        [Description("The whole new list of what the perk does, replacing the old one: [{\"effect\":\"Magnet\",\"amount\":80},{\"effect\":\"EventResistance\",\"amount\":0.3,\"target\":\"zone\"}]. "
                     + "May be left out. Not with effectAmounts.")]
        List<PerkEffectInput>? effects = null,
        [Description("The whole new list of tiers after the first (each with foodsRequired, multiplier and rewardOnly), replacing the old list. May be left out to keep them.")]
        List<PerkTier>? tiers = null,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        if ((changes is null || changes.Count == 0) && (effectAmounts is null || effectAmounts.Count == 0) && effects is null && tiers is null)
            return McpResults.Error("No changes were given. Nothing was changed.");
        if (effects is not null && effectAmounts is { Count: > 0 })
            return McpResults.Error("Give effects or effectAmounts, not both: effects is the whole new list, effectAmounts new amounts of the effects it has. Nothing was changed.");
        var arguments = new
        {
            perkId = GameplayParts.Normalize(perkId),
            changes = McpResults.Canonical(changes),
            effectAmounts = effectAmounts is null ? null : new SortedDictionary<string, double>(effectAmounts, StringComparer.Ordinal),
            effects = Canonical(effects),
            tiers,
        };
        return writes.Run(Caller, "change_perk", arguments, confirm, config => PlanPerk(config, perkId, changes, effectAmounts, effects, tiers));
    }

    [McpServerTool(Name = "add_perk", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Adds a perk, as \"Add a perk\" on the Gameplay tab does: an id, a name and what it does (effects, each an effect by name with its amount), and optionally its "
                 + "icon, a description players read, other settings (foodsRequired, enabled, cooldownSeconds, durationSeconds, rooms, excludedRooms) and tiers. Left out, "
                 + "foodsRequired is 10, as the page starts a new perk. A perk added here has no script: scripts are written on the admin page only. "
                 + McpDescriptions.TwoCalls + " " + McpDescriptions.Data)]
    public CallToolResult AddPerk(
        [Description("The id of the new perk, at most 64 characters (for example glow-shot). Not the id of a perk that exists, in any case.")] string perkId,
        [Description("The name players see.")] string name,
        [Description("What the perk does, at least one: [{\"effect\":\"Magnet\",\"amount\":60}]. An effect with a target: {\"effect\":\"EventResistance\",\"amount\":0.3,\"target\":\"lightning\"}.")]
        List<PerkEffectInput> effects,
        [Description("The icon players see: game-icons:magnet, pixelarticons:zap, ph:shield-fill or mdi-shield. Left out: the icon of its first effect.")] string? icon = null,
        [Description("A sentence for players that says what the perk does, shown in its tooltip. May be left out.")] string? description = null,
        [Description("Its other settings: setting name to value, by the names gameplay_config part 'perk' shows (foodsRequired, enabled, cooldownSeconds, durationSeconds, "
                     + "rooms, excludedRooms). May be left out.")]
        Dictionary<string, JsonElement>? settings = null,
        [Description("Its tiers after the first (each with foodsRequired, multiplier and rewardOnly). May be left out.")] List<PerkTier>? tiers = null,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var arguments = new
        {
            perkId = (perkId ?? "").Trim(),
            name = name?.Trim(),
            effects = Canonical(effects),
            icon = icon?.Trim(),
            description = description?.Trim(),
            settings = McpResults.Canonical(settings),
            tiers,
        };
        return writes.Run(Caller, "add_perk", arguments, confirm, config => PlanAdd(config, perkId, name, effects, icon, description, settings, tiers));
    }

    [McpServerTool(Name = "remove_perk", Destructive = true, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Removes a perk, as \"Remove\" on the Gameplay tab does, a built-in one too. One that a prize, an event or a reward still gives is refused, with what gives it; "
                 + "the last perk stays (with none, the built-in perks would come back: switch the perks off instead). " + McpDescriptions.TwoCalls)]
    public CallToolResult RemovePerk(
        [Description("The id of the perk to remove, as gameplay_config part 'perks' lists it.")] string perkId,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
        => writes.Run(Caller, "remove_perk", new { perkId = GameplayParts.Normalize(perkId) }, confirm, config =>
        {
            var perks = config.Perks.Perks;
            var perk = perks.FirstOrDefault(candidate => GameplayParts.SameId(candidate.Id, perkId));
            if (perk is null) return GameplayPlan.Refused($"There is no perk '{Shorten(perkId)}'. The perks are: {string.Join(", ", perks.Select(candidate => candidate.Id))}.");
            if (perks.Count == 1)
                return GameplayPlan.Refused($"'{perk.Id}' is the last perk, and the last perk cannot be removed: with none, the built-in perks would come back. "
                                            + "Switch the perks off instead (change_perk_options with enabled false).");
            var rest = perks.Where(candidate => !ReferenceEquals(candidate, perk)).ToList();
            return GameplayPlan.Of(config with { Perks = config.Perks with { Perks = rest } }, [$"The perk '{perk.Id}' ({perk.Name}) is removed."]);
        });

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

    private static GameplayPlan PlanAdd(GameplayConfig config, string? perkId, string? name, IReadOnlyList<PerkEffectInput>? effects, string? icon, string? description,
        IReadOnlyDictionary<string, JsonElement>? settings, List<PerkTier>? tiers)
    {
        var id = (perkId ?? "").Trim();
        if (id.Length == 0) return GameplayPlan.Refused("A perk needs an id.");
        if (id.Length > MaxIdLength) return GameplayPlan.Refused($"A perk id is at most {MaxIdLength} characters.");
        var existing = config.Perks.Perks.FirstOrDefault(candidate => GameplayParts.SameId(candidate.Id, id));
        if (existing is not null) return GameplayPlan.Refused($"There is a perk '{existing.Id}' already: change it with change_perk, or give the new one another id.");
        var newName = (name ?? "").Trim();
        if (newName.Length == 0) return GameplayPlan.Refused("A new perk needs a name.");
        if (newName.Length > MaxNameLength) return GameplayPlan.Refused($"A perk name is at most {MaxNameLength} characters.");
        var label = $"The new perk '{id}'";
        var read = ReadEffects(label, effects);
        if (read.Error is not null) return GameplayPlan.Refused(read.Error);

        var perk = new PerkDefinition
        {
            Id = id,
            Name = newName,
            FoodsRequired = NewPerkFoods,
            Icon = string.IsNullOrWhiteSpace(icon) ? null : icon.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            Effects = read.Effects!,
            Tiers = tiers?.ToList() ?? [],
        };
        var patched = SettingsPatch.Apply(perk, settings, label, NotInNewSettings);
        if (patched.Error is not null) return GameplayPlan.Refused(patched.Error);
        perk = patched.Value!;

        var lines = new List<string>
        {
            $"A new perk '{id}' named \"{newName}\" is added, doing: {EffectsText(perk.Effects)}.",
            $"Perk '{id}': {string.Join(", ", SettingsPatch.Describe(perk).Where(setting => !NotHere.Contains(setting.Key) && setting.Key != "name").Select(setting => $"{setting.Key} {Written(setting.Value)}"))}.",
        };
        if (perk.Tiers.Count > 0) lines.Add($"Perk '{id}': tiers {JsonSerializer.Serialize(perk.Tiers, McpResults.Json)}.");
        lines.Add("It has no script: a script is written on the admin page only.");
        return GameplayPlan.Of(config with { Perks = config.Perks with { Perks = [.. config.Perks.Perks, perk] } }, lines);
    }

    private static GameplayPlan PlanPerk(GameplayConfig config, string perkId, IReadOnlyDictionary<string, JsonElement>? changes,
        IReadOnlyDictionary<string, double>? effectAmounts, IReadOnlyList<PerkEffectInput>? effects, List<PerkTier>? tiers)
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
            var list = perk.AllEffects().ToList();
            foreach (var (name, amount) in effectAmounts.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                if (double.IsNaN(amount) || double.IsInfinity(amount)) return GameplayPlan.Refused($"{label}: the amount of {Shorten(name)} must be a number.");
                var (effectName, target) = SplitEffect(name);
                var matching = list.Select((entry, index) => (entry, index))
                    .Where(pair => string.Equals(pair.entry.Effect.ToString(), effectName, StringComparison.OrdinalIgnoreCase)
                                   && (target is null || string.Equals(pair.entry.Target ?? "", target, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                var known = string.Join(", ", list.Select(EffectName));
                if (matching.Count == 0) return GameplayPlan.Refused($"{label} has no effect '{Shorten(name)}'. Its effects are: {known}.");
                if (matching.Count > 1) return GameplayPlan.Refused($"{label} has more than one effect '{Shorten(name)}': name it with its target, one of {known}.");
                var (entry, at) = matching[0];
                if (entry.Amount.Equals(amount)) continue;
                list[at] = entry with { Amount = amount };
                lines.Add($"Perk '{perk.Id}': the amount of {EffectName(entry)} from {Number(entry.Amount)} to {Number(amount)}.");
            }
            next = next with { Effects = list, Effect = null, Amount = 0 };
        }

        if (effects is not null)
        {
            var read = ReadEffects(label, effects);
            if (read.Error is not null) return GameplayPlan.Refused(read.Error);
            var old = perk.AllEffects();
            var fresh = read.Effects!;
            if (!old.Select(Key).SequenceEqual(fresh.Select(Key)))
            {
                next = next with { Effects = fresh, Effect = null, Amount = 0 };
                lines.Add($"Perk '{perk.Id}': effects from {EffectsText(old)} to {EffectsText(fresh)}.");
            }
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

    /// <summary>The effects as given, each named as the game names its effects; or why one cannot be read. Whether they hold up is for the validation to say.</summary>
    private static (List<PerkEffectEntry>? Effects, string? Error) ReadEffects(string label, IReadOnlyList<PerkEffectInput>? given)
    {
        var names = Enum.GetNames<PerkEffect>();
        var read = new List<PerkEffectEntry>();
        foreach (var input in given ?? [])
        {
            var name = (input?.Effect ?? "").Trim();
            var match = names.FirstOrDefault(known => string.Equals(known, name, StringComparison.OrdinalIgnoreCase));
            if (match is null) return (null, $"{label}: '{Shorten(name)}' is not an effect. The effects are: {string.Join(", ", names)}.");
            var amount = input!.Amount;
            if (double.IsNaN(amount) || double.IsInfinity(amount)) return (null, $"{label}: the amount of {match} must be a number.");
            read.Add(new PerkEffectEntry { Effect = Enum.Parse<PerkEffect>(match), Amount = amount, Target = string.IsNullOrWhiteSpace(input.Target) ? null : input.Target.Trim() });
        }
        return (read, null);
    }

    /// <summary>The effects written the same way every time, so the same list always binds a confirm token the same.</summary>
    private static object? Canonical(IReadOnlyList<PerkEffectInput>? effects)
        => effects?.Select(effect => new { effect = (effect?.Effect ?? "").Trim(), amount = effect?.Amount ?? 0, target = effect?.Target?.Trim() }).ToList();

    private static (PerkEffect, double, string?) Key(PerkEffectEntry entry) => (entry.Effect, entry.Amount, string.IsNullOrWhiteSpace(entry.Target) ? null : entry.Target);

    private static string EffectsText(IReadOnlyList<PerkEffectEntry> effects)
        => effects.Count == 0 ? "nothing" : string.Join(", ", effects.Select(entry => $"{EffectName(entry)} {Number(entry.Amount)}"));

    private static string Written(object? value) => value is null ? "null" : JsonSerializer.Serialize(value, value.GetType(), Compact);

    private static readonly JsonSerializerOptions Compact = new(GameplayConfig.Json) { WriteIndented = false };

    private static (string Effect, string? Target) SplitEffect(string name)
    {
        var parts = name.Split(':', 2, StringSplitOptions.TrimEntries);
        return (parts[0], parts.Length > 1 ? parts[1] : null);
    }

    private static string EffectName(PerkEffectEntry entry) => string.IsNullOrWhiteSpace(entry.Target) ? entry.Effect.ToString() : $"{entry.Effect}:{entry.Target}";

    private static string Number(double value) => value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    private static string Shorten(string? text) => text is null ? "" : text.Length > 64 ? text[..64] + "..." : text;
}
