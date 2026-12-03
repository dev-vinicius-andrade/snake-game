using System.Globalization;
using System.Text.RegularExpressions;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Rules;

/// <summary>
/// What a skill changes: each is an effect perks already have (docs/PERKS.md), so a skill is a small, permanent part of a perk. Skills
/// that would need effects of their own (a faster base speed, a head start) are not here (docs/PROGRESSION.md, round 6).
/// </summary>
public enum SkillEffect
{
    /// <summary>A share taken off the angle between the shots of a volley, as <see cref="PerkEffect.Precision"/>.</summary>
    Precision,
    /// <summary>A share taken off the shot cooldown, as <see cref="PerkEffect.FasterReload"/>.</summary>
    FasterReload,
    /// <summary>Added to how many times as far shots fly; the rules cap the range whatever adds to it (<see cref="SnakeRulesOptions.MaxShotRangeFactor"/>, the room).</summary>
    ShotRange,
    /// <summary>A share less mass lost to a shot, as <see cref="PerkEffect.Armor"/>.</summary>
    Armor,
    /// <summary>Points of regeneration, as <see cref="PerkEffect.Regeneration"/>.</summary>
    Regeneration,
    /// <summary>A share less mass lost to lightning, meteors, mines and the zone, as <see cref="PerkEffect.EventResistance"/>.</summary>
    EventResistance,
    /// <summary>World units around the head from which food is pulled in, as <see cref="PerkEffect.Magnet"/>.</summary>
    Magnet,
    /// <summary>A share more time boosting for each mass spent, as <see cref="PerkEffect.EfficientBoost"/>.</summary>
    EfficientBoost,
    /// <summary>A share of the mass of a snake it kills that the snake takes at once, as <see cref="PerkEffect.Plunder"/>.</summary>
    Plunder
}

/// <summary>
/// One skill of the tree: what it changes, how much each rank adds, how many ranks it has, and the rank of another skill it needs first.
/// </summary>
/// <param name="Id">Lower case letters and digits, as it travels (<c>aim</c>).</param>
/// <param name="Branch">The branch of the tree it is drawn in.</param>
/// <param name="PerRank">What each rank adds: a share for the shares, world units for the magnet, points for regeneration.</param>
/// <param name="Requires">The skill that must have <paramref name="RequiresRank"/> ranks before this one has any; null for none.</param>
public sealed record SkillDefinition(string Id, string Branch, SkillEffect Effect, double PerRank, int MaxRanks, string? Requires = null, int RequiresRank = 0);

/// <summary>
/// The numbers of the skill tree (<see cref="SkillTree"/>, docs/PROGRESSION.md). Bonuses are small on purpose: a maxed tree must not decide a
/// fight by itself, so <see cref="EnsureValid"/> refuses a skill that would give more than <see cref="MaxShare"/> of anything at its cap.
/// </summary>
public sealed record SkillTreeOptions
{
    /// <summary>The most a share skill (and the range) gives at its cap: a quarter.</summary>
    public const double MaxShare = 0.25;

    /// <summary>The most world units the magnet skill gives at its cap: the built-in magnet perk gives 60.</summary>
    public const double MaxMagnet = 60;

    /// <summary>The most points of regeneration the regeneration skill gives at its cap: the built-in perk gives 3.</summary>
    public const double MaxRegeneration = 2;

    /// <summary>The most ranks a skill can have.</summary>
    public const int MaxRanksOfASkill = 10;

    /// <summary>How far over a ceiling a skill's total may land from rounding of its per-rank number.</summary>
    public const double CeilingTolerance = 1e-9;

    /// <summary>Points an account gets for each level past the first.</summary>
    public int PointsPerLevel { get; init; } = SkillTreeSettings.Defaults.PointsPerLevel;

    /// <summary>The skills, in the order they are shown. The first of each branch needs nothing; the others need two ranks of it.</summary>
    public IReadOnlyList<SkillDefinition> Skills { get; init; } = BuiltIn;

    /// <summary>The most share of an event's damage that perks and the resistance skill together spare a snake.</summary>
    public double MostEventResistance { get; init; } = SkillTreeSettings.Defaults.MostEventResistance;

    /// <summary>The skills of the tree with the numbers the game always had (<see cref="SkillTreeSettings.Defaults"/>).</summary>
    public static IReadOnlyList<SkillDefinition> BuiltIn { get; } = SkillTreeSettings.Defaults.Skills();

    private static readonly Regex IdShape = new("^[a-z][a-z0-9]{0,31}$", RegexOptions.CultureInvariant);

    public void EnsureValid()
    {
        if (PointsPerLevel is < 1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(PointsPerLevel), PointsPerLevel, "Must be 1 to 10.");
        if (Skills is null || Skills.Count == 0)
            throw new ArgumentException("The tree needs at least one skill.", nameof(Skills));
        var byId = new Dictionary<string, SkillDefinition>(StringComparer.Ordinal);
        foreach (var skill in Skills)
        {
            if (skill.Id is null || !IdShape.IsMatch(skill.Id))
                throw new ArgumentException($"Skill id '{skill.Id}' must be lower case letters and digits.", nameof(Skills));
            if (!byId.TryAdd(skill.Id, skill))
                throw new ArgumentException($"Skill '{skill.Id}' is there twice.", nameof(Skills));
            if (skill.MaxRanks is < 1 or > MaxRanksOfASkill)
                throw new ArgumentOutOfRangeException(nameof(Skills), skill.MaxRanks, $"Skill '{skill.Id}' must have 1 to {MaxRanksOfASkill} ranks.");
            if (!(skill.PerRank > 0))
                throw new ArgumentOutOfRangeException(nameof(Skills), skill.PerRank, $"Skill '{skill.Id}' must add something with each rank.");
            var most = skill.PerRank * skill.MaxRanks;
            var ceiling = CeilingOf(skill.Effect);
            if (most > ceiling + CeilingTolerance)
                throw new ArgumentOutOfRangeException(nameof(Skills), most, $"Skill '{skill.Id}' gives {most} at its cap, more than {ceiling}.");
        }
        foreach (var skill in Skills.Where(skill => skill.Requires is not null))
        {
            if (!byId.TryGetValue(skill.Requires!, out var needed) || needed.Id == skill.Id)
                throw new ArgumentException($"Skill '{skill.Id}' needs '{skill.Requires}', which is not another skill of the tree.", nameof(Skills));
            if (needed.Requires is not null)
                throw new ArgumentException($"Skill '{skill.Id}' needs '{needed.Id}', which needs another: a tree is two steps deep.", nameof(Skills));
            if (skill.RequiresRank < 1 || skill.RequiresRank > needed.MaxRanks)
                throw new ArgumentOutOfRangeException(nameof(Skills), skill.RequiresRank, $"Skill '{skill.Id}' needs 1 to {needed.MaxRanks} ranks of '{needed.Id}'.");
        }
    }

    private static double CeilingOf(SkillEffect effect) => effect switch
    {
        SkillEffect.Magnet => MaxMagnet,
        SkillEffect.Regeneration => MaxRegeneration,
        _ => MaxShare
    };
}

/// <summary>Why the tree refused an allocation or a point, as it is told to a client.</summary>
public static class SkillErrors
{
    public const string UnknownSkill = "unknownSkill";
    public const string RankOverCap = "rankOverCap";
    public const string NotEnoughPoints = "notEnoughPoints";
    public const string PrerequisiteMissing = "prerequisiteMissing";
}

/// <summary>The ranks after a point was spent, or why it could not be.</summary>
public sealed record SkillSpend(IReadOnlyDictionary<string, int> Ranks, string? Error = null);

/// <summary>
/// The skill tree (docs/PROGRESSION.md, rounds 2 and 3): an account gets points as it goes up in level and puts them into skills, small
/// permanent bonuses made of the effects perks have. A room says how much they count (<see cref="CapOf"/>), 0 (not at all, the default) to
/// 1 (in full), and everything a skill gives is scaled by it.
/// </summary>
public sealed class SkillTree
{
    private readonly SkillTreeOptions _options;
    private readonly Dictionary<string, SkillDefinition> _byId;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SkillTreeSettings, SkillTree> Built = new();

    /// <summary>The built-in tree: the numbers the game always had.</summary>
    public static SkillTree Default { get; } = Of(SkillTreeSettings.Defaults);

    /// <summary>
    /// The tree of these settings (<see cref="Rules.GameplayConfig.SkillTree"/>), built once for as long as the settings live: the manager and the
    /// game servers both ask for the tree of the config in force, so a change of the numbers reaches both. Throws when they do not hold up.
    /// </summary>
    public static SkillTree Of(SkillTreeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Built.GetValue(settings, built => new SkillTree(built.ToOptions()));
    }

    public SkillTree(SkillTreeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.EnsureValid();
        _options = options;
        _byId = options.Skills.ToDictionary(skill => skill.Id, StringComparer.Ordinal);
    }

    public IReadOnlyList<SkillDefinition> Skills => _options.Skills;

    public int PointsPerLevel => _options.PointsPerLevel;

    public SkillDefinition? Find(string? id) => id is not null && _byId.TryGetValue(id, out var skill) ? skill : null;

    /// <summary>The points an account of this level has to spend: <see cref="SkillTreeOptions.PointsPerLevel"/> for each level past the first.</summary>
    public int PointsAt(int level) => Math.Max(0, level - 1) * _options.PointsPerLevel;

    /// <summary>The points the ranks take.</summary>
    public static int Spent(IReadOnlyDictionary<string, int>? ranks) => ranks?.Values.Where(rank => rank > 0).Sum() ?? 0;

    /// <summary>Null when an account of this level may hold these ranks, else why not (<see cref="SkillErrors"/>).</summary>
    public string? Validate(IReadOnlyDictionary<string, int> ranks, int level)
    {
        ArgumentNullException.ThrowIfNull(ranks);
        foreach (var (id, rank) in ranks)
        {
            if (Find(id) is not { } skill) return SkillErrors.UnknownSkill;
            if (rank < 0 || rank > skill.MaxRanks) return SkillErrors.RankOverCap;
        }
        foreach (var (id, rank) in ranks)
            if (rank > 0 && !HasPrerequisite(_byId[id], ranks))
                return SkillErrors.PrerequisiteMissing;
        return Spent(ranks) > PointsAt(level) ? SkillErrors.NotEnoughPoints : null;
    }

    /// <summary>The ranks with one more in the skill, when an account of this level may have it; the ranks given are not changed.</summary>
    public SkillSpend Spend(IReadOnlyDictionary<string, int> ranks, string skillId, int level)
    {
        ArgumentNullException.ThrowIfNull(ranks);
        if (Find(skillId) is not { } skill) return new SkillSpend(ranks, SkillErrors.UnknownSkill);
        var now = ranks.GetValueOrDefault(skillId);
        if (now >= skill.MaxRanks) return new SkillSpend(ranks, SkillErrors.RankOverCap);
        if (!HasPrerequisite(skill, ranks)) return new SkillSpend(ranks, SkillErrors.PrerequisiteMissing);
        if (Spent(ranks) + 1 > PointsAt(level)) return new SkillSpend(ranks, SkillErrors.NotEnoughPoints);
        var next = new Dictionary<string, int>(ranks, StringComparer.Ordinal) { [skillId] = now + 1 };
        return new SkillSpend(next);
    }

    /// <summary>
    /// What of some ranks the tree counts: skills it does not have are dropped, ranks are kept within their cap, and a skill whose
    /// prerequisite is not met counts for nothing. The points are not checked: the manager sends only what the level of the account gives.
    /// </summary>
    public IReadOnlyDictionary<string, int> Counted(IReadOnlyDictionary<string, int>? ranks)
    {
        var known = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (id, rank) in ranks ?? new Dictionary<string, int>())
            if (Find(id) is { } skill && rank > 0)
                known[id] = Math.Min(rank, skill.MaxRanks);
        return known.Where(pair => HasPrerequisite(_byId[pair.Key], known)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }

    /// <summary>What a skill gives at a rank, in full (a room may count less of it).</summary>
    public static double AmountAt(SkillDefinition skill, int rank) => skill.PerRank * Math.Clamp(rank, 0, skill.MaxRanks);

    /// <summary>How much skills count in the room: 0 (not at all, also without a room) to 1 (in full).</summary>
    public static double CapOf(IRoom? room) => Math.Clamp(room.GameplayOf().Skills, 0, 1);

    /// <summary>
    /// The effects of the perks with what the skills add, each scaled by <paramref name="cap"/> (0 to 1). Strengths add up, shares take
    /// their part of what is left and never go past the floors of the perks (<paramref name="floors"/>, the defaults when left out), as perks of
    /// the same effect combine.
    /// </summary>
    public PerkEffects Apply(PerkEffects effects, IReadOnlyDictionary<string, int>? ranks, double cap, PerkTuningOptions? floors = null)
    {
        var scale = double.IsNaN(cap) ? 0 : Math.Clamp(cap, 0, 1);
        if (scale <= 0 || ranks is null || ranks.Count == 0) return effects;
        floors ??= PerkTuningOptions.Defaults;
        foreach (var (id, rank) in Counted(ranks))
        {
            var skill = _byId[id];
            var amount = AmountAt(skill, rank) * scale;
            effects = skill.Effect switch
            {
                SkillEffect.Precision => effects with { SpreadFactor = Math.Max(floors.MinSpreadFactor, effects.SpreadFactor * (1 - amount)) },
                SkillEffect.FasterReload => effects with { ReloadFactor = Math.Max(floors.MinReloadFactor, effects.ReloadFactor * (1 - amount)) },
                SkillEffect.ShotRange => effects with { ShotRangeFactor = effects.ShotRangeFactor + amount },
                SkillEffect.Armor => effects with { DamageFactor = Math.Max(floors.MinDamageFactor, effects.DamageFactor * (1 - amount)) },
                SkillEffect.Regeneration => effects with { RegenPerSecond = effects.RegenPerSecond + amount },
                SkillEffect.EventResistance => effects with
                {
                    LightningResistance = Resisted(effects.LightningResistance, amount),
                    MeteorResistance = Resisted(effects.MeteorResistance, amount),
                    MineResistance = Resisted(effects.MineResistance, amount),
                    ZoneResistance = Resisted(effects.ZoneResistance, amount),
                },
                SkillEffect.Magnet => effects with { MagnetRadius = effects.MagnetRadius + amount },
                SkillEffect.EfficientBoost => effects with { BoostLengthFactor = effects.BoostLengthFactor + amount },
                SkillEffect.Plunder => effects with { PlunderShare = effects.PlunderShare + amount },
                _ => effects
            };
        }
        return effects;
    }

    /// <summary>A resistance with one more share of what is left, never past <see cref="SkillTreeOptions.MostEventResistance"/>.</summary>
    private double Resisted(double resistance, double amount) => Math.Min(_options.MostEventResistance, 1 - (1 - resistance) * (1 - amount));

    /// <summary>
    /// Every point an account of this level has, spent the way a player might: one at a time, on a skill it can take, more often on the
    /// branch it likes. Always the same for the same seed. What the bot snakes do with their points (docs/BOTS.md), so a bot of a level
    /// has spent its points like a person of that level who spends them all.
    /// </summary>
    /// <param name="brain">How much more often a point goes to the liked branch (<see cref="BotBrainOptions.LikedBranchWeight"/>); the defaults when left out.</param>
    public IReadOnlyDictionary<string, int> AutoSpend(int level, int seed, BotBrainOptions? brain = null)
    {
        var likedWeight = (brain ?? BotBrainOptions.Defaults).LikedBranchWeight;
        var random = new Random(seed);
        var branches = Skills.Select(skill => skill.Branch).Distinct().ToArray();
        var liked = branches[random.Next(branches.Length)];
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var point = 0; point < PointsAt(level); point++)
        {
            var open = Skills.Where(skill => ranks.GetValueOrDefault(skill.Id) < skill.MaxRanks && HasPrerequisite(skill, ranks)).ToArray();
            if (open.Length == 0) break;
            var weights = open.Select(skill => skill.Branch == liked ? likedWeight : 1).ToArray();
            var pick = random.Next(weights.Sum());
            var index = 0;
            while (pick >= weights[index]) pick -= weights[index++];
            ranks[open[index].Id] = ranks.GetValueOrDefault(open[index].Id) + 1;
        }
        return ranks;
    }

    private static bool HasPrerequisite(SkillDefinition skill, IReadOnlyDictionary<string, int> ranks)
        => skill.Requires is null || ranks.GetValueOrDefault(skill.Requires) >= skill.RequiresRank;
}

/// <summary>
/// The ranks of an account as they travel from the manager to a game server, in one text: <c>aim:2,range:1</c>. Like what an account
/// wears, a list that grows with the tree needs nothing new on the way.
/// </summary>
public static class SkillRanks
{
    /// <summary>The longest text read; a longer one is none.</summary>
    public const int MaxLength = 256;

    /// <summary>The ranks above zero in the order of their ids, or null for none.</summary>
    public static string? Format(IReadOnlyDictionary<string, int>? ranks)
    {
        var kept = (ranks ?? new Dictionary<string, int>()).Where(pair => pair.Value > 0 && !string.IsNullOrWhiteSpace(pair.Key))
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}:{pair.Value.ToString(CultureInfo.InvariantCulture)}")
            .ToArray();
        return kept.Length == 0 ? null : string.Join(',', kept);
    }

    /// <summary>The ranks in the text; what is not an id and a whole number above zero is left out.</summary>
    public static IReadOnlyDictionary<string, int> Parse(string? text)
    {
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return ranks;
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var split = part.IndexOf(':');
            if (split <= 0) continue;
            var id = part[..split].Trim();
            if (int.TryParse(part[(split + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rank) && rank > 0 && id.Length > 0)
                ranks[id] = Math.Min(rank, SkillTreeOptions.MaxRanksOfASkill);
        }
        return ranks;
    }
}
