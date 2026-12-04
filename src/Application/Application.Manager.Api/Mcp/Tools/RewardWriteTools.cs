using System.ComponentModel;
using System.Text.Json;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// Changes the prizes and the reward catalog, and what gives each reward (docs/PERKS.md, docs/WORLD_EVENTS.md). Two calls each; see
/// <see cref="McpGameplayWrites"/>.
/// </summary>
[McpServerToolType]
[McpWriteTools]
public sealed class RewardWriteTools(McpGameplayWrites writes, IHttpContextAccessor http)
{
    private static readonly IReadOnlySet<string> PrizeNotHere = new HashSet<string>(StringComparer.Ordinal) { "id", "rewardIds" };

    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = "change_prize", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Changes settings of one kind of prize (enabled, spawnIntervalSeconds, lifetimeSeconds, value, foodsCredit, minPlayers, grantsPerk, color, name, rooms). "
                 + "Which rewards it gives is changed with save_reward. " + McpDescriptions.TwoCalls + " " + McpDescriptions.Changes)]
    public CallToolResult ChangePrize(
        [Description("The id of the prize, as gameplay_config part 'prizes' lists it.")] string prizeId,
        [Description(McpDescriptions.ChangesParameter)] Dictionary<string, JsonElement> changes,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        if (changes is null || changes.Count == 0) return McpResults.Error("No changes were given. Nothing was changed.");
        return writes.Run(Caller, "change_prize", new { prizeId = GameplayParts.Normalize(prizeId), changes = McpResults.Canonical(changes) }, confirm, config =>
        {
            var prizes = config.Prize.Definitions();
            var prize = prizes.FirstOrDefault(candidate => GameplayParts.SameId(candidate.Id, prizeId));
            if (prize is null) return GameplayPlan.Refused($"There is no prize '{Shorten(prizeId)}'. The prizes are: {string.Join(", ", prizes.Select(candidate => candidate.Id))}.");
            var patched = SettingsPatch.Apply(prize, changes, $"The prize '{prize.Id}'", PrizeNotHere);
            if (patched.Error is not null) return GameplayPlan.Refused(patched.Error);
            var list = prizes.Select(candidate => ReferenceEquals(candidate, prize) ? patched.Value! : candidate).ToList();
            return GameplayPlan.Of(config with { Prize = config.Prize with { Prizes = list } }, patched.Changes.Select(change => $"Prize '{prize.Id}': {change}."));
        });
    }

    [McpServerTool(Name = "add_prize", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Adds a kind of prize, as \"Add prize\" on the Gameplay tab does: an id and a name, and optionally its other settings (enabled, spawnIntervalSeconds, "
                 + "lifetimeSeconds, value, foodsCredit, minPlayers, grantsPerk, color, rooms, excludedRooms); a setting left out starts as the page starts it. It gives no "
                 + "reward until save_reward names it as a giver (prize:<id>). At most 10 kinds. " + McpDescriptions.TwoCalls + " " + McpDescriptions.Data)]
    public CallToolResult AddPrize(
        [Description("The id of the new kind, at most 64 characters (for example ruby). Not the id of a kind that exists, in any case.")] string prizeId,
        [Description("The name people see.")] string name,
        [Description("Its other settings: setting name to value, by the names gameplay_config part 'prizes' shows. May be left out.")] Dictionary<string, JsonElement>? settings = null,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
        => writes.Run(Caller, "add_prize", new { prizeId = (prizeId ?? "").Trim(), name = name?.Trim(), settings = McpResults.Canonical(settings) }, confirm,
            config => PlanAddPrize(config, prizeId, name, settings));

    [McpServerTool(Name = "remove_prize", Destructive = true, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Removes a kind of prize, as \"Remove prize\" on the Gameplay tab does. The rewards it gave stay in the catalog. The last kind stays (with none, the default "
                 + "prize would come back: switch the prizes off instead with switch_prizes). " + McpDescriptions.TwoCalls)]
    public CallToolResult RemovePrize(
        [Description("The id of the kind of prize to remove, as gameplay_config part 'prizes' lists it.")] string prizeId,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
        => writes.Run(Caller, "remove_prize", new { prizeId = GameplayParts.Normalize(prizeId) }, confirm, config =>
        {
            var prizes = config.Prize.Definitions();
            var prize = prizes.FirstOrDefault(candidate => GameplayParts.SameId(candidate.Id, prizeId));
            if (prize is null) return GameplayPlan.Refused($"There is no prize '{Shorten(prizeId)}'. The prizes are: {string.Join(", ", prizes.Select(candidate => candidate.Id))}.");
            if (prizes.Count == 1)
                return GameplayPlan.Refused($"'{prize.Id}' is the last kind of prize, and the last kind stays: with none, the default prize would come back. "
                                            + "Switch the prizes off instead (switch_prizes with on false).");
            var lines = new List<string> { $"The kind of prize '{prize.Id}' ({prize.Name}) is removed." };
            if (prize.RewardIds.Count > 0) lines.Add($"The rewards it gave ({string.Join(", ", prize.RewardIds)}) stay in the catalog.");
            var rest = prizes.Where(candidate => !ReferenceEquals(candidate, prize)).ToList();
            return GameplayPlan.Of(config with { Prize = config.Prize with { Prizes = rest } }, lines);
        });

    [McpServerTool(Name = "save_reward", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Adds a reward to the catalog or changes one, and optionally sets exactly what gives it. A reward's settings are grantsRandomPerk, extraLives, tierSurgeMin, "
                 + "tierSurgeMax, tierSurgePerk, bonusMass, mend, powerUpEffect, powerUpAmount, powerUpSeconds. Givers are turret, bounty, maze, vault and prize:<prize id>. "
                 + McpDescriptions.TwoCalls)]
    public CallToolResult SaveReward(
        [Description("The id of the reward: an existing one to change it, a new one (at most 64 characters) to add it.")] string rewardId,
        [Description("The name people see. Needed for a new reward; left out, an existing reward keeps its name.")] string? name = null,
        [Description("The reward's settings to set: setting name to its new value. May be left out to change only the name or the givers.")]
        Dictionary<string, JsonElement>? settings = null,
        [Description("When given, exactly the givers that give this reward afterwards (the others stop giving it), for example [\"turret\", \"prize:gold\"]. "
                     + "An empty list makes nothing give it. Left out, the givers stay as they are.")]
        List<string>? givenBy = null,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
    {
        var arguments = new
        {
            rewardId = GameplayParts.Normalize(rewardId),
            name = name?.Trim(),
            settings = McpResults.Canonical(settings),
            givenBy = givenBy?.Select(GameplayParts.Normalize).OrderBy(giver => giver, StringComparer.Ordinal).ToList(),
        };
        return writes.Run(Caller, "save_reward", arguments, confirm, config => PlanSave(config, rewardId, name, settings, givenBy));
    }

    [McpServerTool(Name = "remove_reward", Destructive = true, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Removes a reward from the catalog; everything that gave it stops giving it. " + McpDescriptions.TwoCalls)]
    public CallToolResult RemoveReward(
        [Description("The id of the reward to remove.")] string rewardId,
        [Description(McpDescriptions.Confirm)] string? confirm = null)
        => writes.Run(Caller, "remove_reward", new { rewardId = GameplayParts.Normalize(rewardId) }, confirm, config =>
        {
            var reward = config.Rewards.FirstOrDefault(candidate => GameplayParts.SameId(candidate.Id, rewardId));
            if (reward is null) return GameplayPlan.Refused($"There is no reward '{Shorten(rewardId)}'. {Catalog(config)}");
            var lines = new List<string> { $"The reward '{reward.Id}' ({reward.Name}) is removed from the catalog." };
            var next = config with { Rewards = config.Rewards.Where(candidate => !ReferenceEquals(candidate, reward)).ToList() };
            foreach (var giver in GameplayParts.GiversOf(config))
            {
                var ids = GameplayParts.RewardIdsOf(config, giver)!;
                if (!ids.Any(id => GameplayParts.SameId(id, reward.Id))) continue;
                next = GameplayParts.WithRewardIds(next, giver, ids.Where(id => !GameplayParts.SameId(id, reward.Id)).ToList());
                lines.Add($"{Capital(GameplayParts.NameOfGiver(giver))} stops giving it.");
            }
            return GameplayPlan.Of(next, lines);
        });

    private static GameplayPlan PlanSave(GameplayConfig config, string rewardId, string? name, IReadOnlyDictionary<string, JsonElement>? settings, List<string>? givenBy)
    {
        var id = (rewardId ?? "").Trim();
        if (id.Length == 0) return GameplayPlan.Refused("A reward needs an id.");
        if (id.Length > GameplayConfig.MaxRewardIdLength) return GameplayPlan.Refused($"A reward id is at most {GameplayConfig.MaxRewardIdLength} characters.");
        var newName = name?.Trim();
        if (newName is { Length: > 64 }) return GameplayPlan.Refused("A reward name is at most 64 characters.");
        var existing = config.Rewards.FirstOrDefault(candidate => GameplayParts.SameId(candidate.Id, id));
        if (existing is null && string.IsNullOrWhiteSpace(newName)) return GameplayPlan.Refused($"'{Shorten(id)}' is a new reward, so it needs a name. {Catalog(config)}");

        var label = existing is null ? $"The new reward '{id}'" : $"The reward '{existing.Id}'";
        var patched = SettingsPatch.Apply(existing?.Reward ?? new PerkReward(), settings, label);
        if (patched.Error is not null) return GameplayPlan.Refused(patched.Error);

        var lines = new List<string>();
        RewardDefinition saved;
        List<RewardDefinition> rewards;
        if (existing is null)
        {
            saved = new RewardDefinition { Id = id, Name = newName!, Reward = patched.Value! };
            rewards = [.. config.Rewards, saved];
            var given = patched.Changes.Count == 0 ? "nothing yet" : string.Join(", ", patched.Changes.Select(change => $"{change.Field} {change.New}"));
            lines.Add($"A new reward '{id}' named \"{newName}\" is added to the catalog, giving: {given}.");
        }
        else
        {
            saved = existing with { Name = string.IsNullOrWhiteSpace(newName) ? existing.Name : newName, Reward = patched.Value! };
            rewards = config.Rewards.Select(candidate => ReferenceEquals(candidate, existing) ? saved : candidate).ToList();
            if (saved.Name != existing.Name) lines.Add($"Reward '{existing.Id}': name from \"{existing.Name}\" to \"{saved.Name}\".");
            lines.AddRange(patched.Changes.Select(change => $"Reward '{existing.Id}': {change}."));
        }
        var next = config with { Rewards = rewards };

        if (givenBy is not null)
        {
            var givers = GameplayParts.GiversOf(config);
            var wanted = new List<string>();
            foreach (var giver in givenBy)
            {
                var match = givers.FirstOrDefault(known => GameplayParts.SameId(known, giver));
                if (match is null) return GameplayPlan.Refused($"'{Shorten(giver)}' cannot give a reward. The givers are: {string.Join(", ", givers)}.");
                if (!wanted.Contains(match)) wanted.Add(match);
            }
            foreach (var giver in givers)
            {
                var ids = GameplayParts.RewardIdsOf(config, giver)!;
                var gives = ids.Any(rewardIdOf => GameplayParts.SameId(rewardIdOf, saved.Id));
                var shouldGive = wanted.Contains(giver);
                if (gives == shouldGive) continue;
                var nextIds = shouldGive ? [.. ids, saved.Id] : ids.Where(rewardIdOf => !GameplayParts.SameId(rewardIdOf, saved.Id)).ToList();
                next = GameplayParts.WithRewardIds(next, giver, nextIds);
                lines.Add(shouldGive
                    ? $"{Capital(GameplayParts.NameOfGiver(giver))} starts giving '{saved.Id}'."
                    : $"{Capital(GameplayParts.NameOfGiver(giver))} stops giving '{saved.Id}'.");
            }
        }
        return GameplayPlan.Of(next, lines);
    }

    private static GameplayPlan PlanAddPrize(GameplayConfig config, string? prizeId, string? name, IReadOnlyDictionary<string, JsonElement>? settings)
    {
        var id = (prizeId ?? "").Trim();
        if (id.Length == 0) return GameplayPlan.Refused("A prize needs an id.");
        if (id.Length > MaxPrizeIdLength) return GameplayPlan.Refused($"A prize id is at most {MaxPrizeIdLength} characters.");
        var prizes = config.Prize.Definitions();
        var existing = prizes.FirstOrDefault(candidate => GameplayParts.SameId(candidate.Id, id));
        if (existing is not null) return GameplayPlan.Refused($"There is a prize '{existing.Id}' already: change it with change_prize, or give the new one another id.");
        var newName = (name ?? "").Trim();
        if (newName.Length == 0) return GameplayPlan.Refused("A new prize needs a name.");
        if (newName.Length > MaxPrizeNameLength) return GameplayPlan.Refused($"A prize name is at most {MaxPrizeNameLength} characters.");
        var label = $"The new prize '{id}'";
        var patched = SettingsPatch.Apply(new PrizeDefinition { Id = id, Name = newName }, settings, label, NewPrizeNotHere);
        if (patched.Error is not null) return GameplayPlan.Refused(patched.Error);
        var prize = patched.Value!;
        var described = SettingsPatch.Describe(prize).Where(setting => !NewPrizeNotHere.Contains(setting.Key))
            .Select(setting => $"{setting.Key} {(setting.Value is null ? "null" : JsonSerializer.Serialize(setting.Value, setting.Value.GetType(), Compact))}");
        var lines = new List<string>
        {
            $"A new kind of prize '{id}' named \"{newName}\" is added: {string.Join(", ", described)}.",
            $"It gives no reward yet: save_reward with givenBy prize:{id} makes it give one.",
        };
        return GameplayPlan.Of(config with { Prize = config.Prize with { Prizes = [.. prizes, prize] } }, lines);
    }

    /// <summary>What a new prize's settings may not hold: its id and name (arguments of their own) and the rewards it gives (save_reward).</summary>
    private static readonly IReadOnlySet<string> NewPrizeNotHere = new HashSet<string>(StringComparer.Ordinal) { "id", "name", "rewardIds" };

    /// <summary>The longest prize id taken here.</summary>
    public const int MaxPrizeIdLength = 64;

    /// <summary>The longest name taken here, as <see cref="SettingsPatch"/> takes a text.</summary>
    private const int MaxPrizeNameLength = 200;

    private static readonly JsonSerializerOptions Compact = new(GameplayConfig.Json) { WriteIndented = false };

    private static string Catalog(GameplayConfig config)
        => config.Rewards.Count == 0 ? "The catalog is empty." : $"The rewards are: {string.Join(", ", config.Rewards.Select(reward => reward.Id))}.";

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static string Shorten(string? text) => text is null ? "" : text.Length > 64 ? text[..64] + "..." : text;
}
