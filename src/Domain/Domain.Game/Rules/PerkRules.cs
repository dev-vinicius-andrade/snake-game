using Domain.Game.Scripting;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Rules;

/// <summary>The combined effect of every perk a snake has.</summary>
public readonly record struct PerkEffects
{
    public static PerkEffects None { get; } = new();

    public int ExtraShots { get; init; }
    public double BoostSpeedBonus { get; init; }
    /// <summary>Share of the shot cooldown left, 1 without perks.</summary>
    public double ReloadFactor { get; init; } = 1.0;
    /// <summary>How many times longer one mass of boost lasts, 1 without perks.</summary>
    public double BoostLengthFactor { get; init; } = 1.0;
    /// <summary>Shots fired after the first one, each time you shoot.</summary>
    public int BurstExtraShots { get; init; }
    public double ShotSpeedFactor { get; init; } = 1.0;
    /// <summary>How many times as far the shots fly, 1 without anything that adds to it. The rules cap what it does (SnakeRulesOptions.MaxShotRangeFactor).</summary>
    public double ShotRangeFactor { get; init; } = 1.0;
    public bool AutoFire { get; init; }
    public bool Piercing { get; init; }
    /// <summary>Share of the mass a shot takes that the snake loses, body or head, 1 without perks.</summary>
    public double DamageFactor { get; init; } = 1.0;
    /// <summary>Points of regeneration: a little mass every second (<see cref="MassDamageRules.RegenerationPerSecond"/>).</summary>
    public double RegenPerSecond { get; init; }
    public double MagnetRadius { get; init; }
    /// <summary>True while nothing can hurt the snake: shots and other snakes pass it by.</summary>
    public bool Invulnerable { get; init; }
    /// <summary>True while shooting costs no mass.</summary>
    public bool FreeShots { get; init; }
    /// <summary>Share of the angle between the shots of a volley that is left, 1 without precision.</summary>
    public double SpreadFactor { get; init; } = 1.0;
    /// <summary>Times the snake is saved from dying.</summary>
    public int ExtraLives { get; init; }
    /// <summary>Share of the mass of a snake it kills that the snake takes at once.</summary>
    public double PlunderShare { get; init; }
    public double LightningResistance { get; init; }
    public double MeteorResistance { get; init; }
    public double MineResistance { get; init; }
    public double ZoneResistance { get; init; }
    /// <summary>Added to the speed factor while a dash is on. Set by the game from the abilities in use, never by the perks themselves.</summary>
    public double AbilitySpeedBonus { get; init; }

    public PerkEffects() { }

    /// <summary>Share (0..1) of the mass an event would take that the snake is spared: <c>lightning</c>, <c>meteors</c>, <c>mines</c> or <c>zone</c>.</summary>
    public double ResistanceTo(string kind) => kind switch
    {
        PerkRules.Lightning => LightningResistance,
        PerkRules.Meteors => MeteorResistance,
        PerkRules.Mines => MineResistance,
        PerkRules.Zone => ZoneResistance,
        _ => 0
    };
}

/// <summary>A cooldown ability a snake has: what it does, how strongly, how long it lasts and how long it takes to recharge.</summary>
public sealed record AbilitySpec(string PerkId, PerkEffect Effect, double Amount, int CooldownMilliseconds, int DurationMilliseconds);

/// <summary>Which perks a snake has for the foods it ate, and what they do.</summary>
public sealed class PerkRules
{
    public const int MaxDescriptionLength = 200;

    public const string Lightning = "lightning";
    public const string Meteors = "meteors";
    public const string Mines = "mines";
    public const string Zone = "zone";

    /// <summary>The world events a resistance can be limited to.</summary>
    public static IReadOnlyList<string> EventKinds { get; } = [Lightning, Meteors, Mines, Zone];

    /// <summary>Everything the rules read, kept together so a change of options swaps it all at once.</summary>
    private sealed record Settings(
        PerkOptions Options, PerkTuningOptions Tuning, bool Enabled, double SpreadRadians, IReadOnlyList<PerkDefinition> Perks,
        IReadOnlyDictionary<string, PerkScript> Scripts);

    private volatile Settings _settings;

    /// <param name="tuning">The side numbers (floors, caps, the magnet's pull); the defaults when left out.</param>
    public PerkRules(PerkOptions options, PerkTuningOptions? tuning = null)
    {
        _settings = Build(options, tuning ?? PerkTuningOptions.Defaults);
    }

    /// <summary>
    /// Switches to other options while the game runs, keeping the side numbers. Options that do not hold up are refused and the old ones stay.
    /// </summary>
    public void Reconfigure(PerkOptions options) => _settings = Build(options, _settings.Tuning);

    /// <summary>
    /// Switches to other options and side numbers while the game runs, both at once. Options that do not hold up together are refused and the
    /// old ones stay.
    /// </summary>
    public void Reconfigure(PerkOptions options, PerkTuningOptions tuning) => _settings = Build(options, tuning);

    /// <summary>The side numbers in use: floors, caps, the magnet's pull and when abilities go off by themselves.</summary>
    public PerkTuningOptions Tuning => _settings.Tuning;

    /// <summary>Changes whenever the perks are configured again: what was worked out from the perks before is then out of date.</summary>
    public object SettingsToken => _settings;

    /// <summary>The options in use.</summary>
    public PerkOptions Options => _settings.Options;

    /// <summary>Time between the shots of a burst.</summary>
    public int BurstIntervalMilliseconds => _settings.Options.BurstIntervalMilliseconds;

    /// <summary>How many foods killing another snake counts for toward perks and their tiers.</summary>
    public int KillFoodsCredit => _settings.Options.KillFoodsCredit;

    /// <summary>Share of its mass a snake keeps when an extra life saves it.</summary>
    public double ExtraLifeKeepShare => _settings.Options.ExtraLifeKeepShare;

    /// <summary>Seconds a snake that an extra life saved cannot be hurt.</summary>
    public int ExtraLifeProtectSeconds => _settings.Options.ExtraLifeProtectSeconds;

    private static Settings Build(PerkOptions options, PerkTuningOptions tuning)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tuning);
        tuning.EnsureValid();
        if (options.ShotSpreadDegrees is <= 0 or >= 90)
            throw new ArgumentOutOfRangeException(nameof(options), options.ShotSpreadDegrees, "Shot spread must be in (0, 90).");
        if (options.KillFoodsCredit is < 0 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(options), options.KillFoodsCredit, "The credit for a kill must be 0 to 1000 foods.");
        if (options.ExtraLifeKeepShare is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(options), options.ExtraLifeKeepShare, "The share of mass an extra life keeps must be 0 to 1.");
        if (options.ExtraLifeProtectSeconds is < 0 or > 60)
            throw new ArgumentOutOfRangeException(nameof(options), options.ExtraLifeProtectSeconds, "The protection after an extra life must be 0 to 60 seconds.");
        if (options.BurstIntervalMilliseconds < 1)
            throw new ArgumentOutOfRangeException(nameof(options), options.BurstIntervalMilliseconds, "Burst interval must be at least 1 ms.");
        var perks = Validated(options.Perks.Count == 0 ? PerkOptions.BuiltIn : options.Perks, tuning)
            .OrderBy(perk => perk.FoodsRequired)
            .ToArray();
        return new Settings(options, tuning, options.Enabled, options.ShotSpreadDegrees * Math.PI / 180, perks, CompileScripts(perks));
    }

    /// <summary>Reads and checks every script. A script that cannot be used refuses the whole config, naming its perk.</summary>
    private static Dictionary<string, PerkScript> CompileScripts(IEnumerable<PerkDefinition> perks)
    {
        var scripts = new Dictionary<string, PerkScript>();
        foreach (var perk in perks.Where(perk => perk.HasScript))
        {
            try
            {
                var script = PerkScript.Compile(perk.Script!);
                script.Check();
                scripts[perk.Id] = script;
            }
            catch (ScriptException exception)
            {
                throw new ArgumentException($"Perk '{perk.Id}' script: {exception.Message}", nameof(perks), exception);
            }
        }
        return scripts;
    }

    /// <summary>The compiled script of a perk, or null.</summary>
    public PerkScript? ScriptOf(string perkId) => _settings.Scripts.GetValueOrDefault(perkId);

    /// <summary>True when a script of a perk the snake has works in this room, so its effects must be asked for with a context.</summary>
    public bool HasScripts(int foodsEaten, IRoom? room, IReadOnlyCollection<string>? granted = null) => ScriptedPerks(foodsEaten, room, granted).Any();

    private IEnumerable<(PerkDefinition Perk, PerkScript Script)> ScriptedPerks(int foodsEaten, IRoom? room, IReadOnlyCollection<string>? granted)
    {
        var settings = _settings;
        return Unlocked(foodsEaten, room, granted)
            .Where(perk => perk.HasScript && settings.Scripts.ContainsKey(perk.Id))
            .Select(perk => (perk, settings.Scripts[perk.Id]));
    }

    /// <summary>What the perks do for this snake, with what the scripts of its perks add in this room.</summary>
    public PerkEffects EffectsFor(int foodsEaten, IRoom? room, ScriptContext context, IReadOnlyCollection<string>? granted = null, IReadOnlyDictionary<string, int>? surges = null)
    {
        var effects = EffectsFor(foodsEaten, room, granted, surges);
        var tuning = _settings.Tuning;
        foreach (var (perk, script) in ScriptedPerks(foodsEaten, room, granted))
            if (script.Modify(context.Snake, context.Room, context.SnakeStates?.Of(perk.Id)) is { } added)
                effects = Merge(effects, added, tuning);
        return effects;
    }

    /// <summary>What the scripts of this snake's perks give for eating, added up.</summary>
    public ScriptRewards RewardsForEating(int foodsEaten, IRoom? room, ScriptContext context, ScriptFood food, IReadOnlyCollection<string>? granted = null)
    {
        var rewards = new ScriptRewards(0, 0);
        foreach (var (perk, script) in ScriptedPerks(foodsEaten, room, granted))
            if (script.OnEat(context.Snake, food, context.Room, context.SnakeStates?.Of(perk.Id)) is { } given)
                rewards = Add(rewards, given);
        return rewards;
    }

    /// <summary>What the scripts of this snake's perks give for killing another snake, added up.</summary>
    public ScriptRewards RewardsForKilling(int foodsEaten, IRoom? room, ScriptContext context, ScriptVictim victim, IReadOnlyCollection<string>? granted = null)
    {
        var rewards = new ScriptRewards(0, 0);
        foreach (var (perk, script) in ScriptedPerks(foodsEaten, room, granted))
            if (script.OnKill(context.Snake, victim, context.Room, context.SnakeStates?.Of(perk.Id)) is { } given)
                rewards = Add(rewards, given);
        return rewards;
    }

    private static ScriptRewards Add(ScriptRewards total, ScriptRewards given) => new(total.Mass + given.Mass, total.Heal + given.Heal);

    /// <summary>
    /// Runs the <c>onTick</c> of every script that works in the room, whoever is in it, and gives back the kinds of prize they asked
    /// to drop. Meant to be called about once a second.
    /// </summary>
    public IReadOnlyList<string> TickRoom(IRoom room, ScriptRoom view, ScriptStates states)
    {
        var settings = _settings;
        if (!settings.Enabled || room.GameplayOf().PerksOff) return [];
        return settings.Perks
            .Where(perk => perk.HasScript && perk.AppliesTo(room) && settings.Scripts.TryGetValue(perk.Id, out var script) && script.HasOnTick)
            .SelectMany(perk => settings.Scripts[perk.Id].OnTick(view, states.Of(perk.Id))?.DropPrizes ?? [])
            .Distinct()
            .ToArray();
    }

    /// <summary>Adds what a script returned: sums add, factors multiply (kept in range), switches are on when either says so.</summary>
    private static PerkEffects Merge(PerkEffects effects, ScriptEffects added, PerkTuningOptions tuning) => effects with
    {
        ExtraShots = effects.ExtraShots + (added.ExtraShots ?? 0),
        BurstExtraShots = effects.BurstExtraShots + (added.BurstExtraShots ?? 0),
        BoostSpeedBonus = effects.BoostSpeedBonus + (added.BoostSpeedBonus ?? 0),
        RegenPerSecond = effects.RegenPerSecond + (added.RegenPerSecond ?? 0),
        MagnetRadius = effects.MagnetRadius + (added.MagnetRadius ?? 0),
        BoostLengthFactor = effects.BoostLengthFactor * (added.BoostLengthFactor ?? 1),
        ShotSpeedFactor = effects.ShotSpeedFactor * (added.ShotSpeedFactor ?? 1),
        ReloadFactor = Math.Max(tuning.MinReloadFactor, effects.ReloadFactor * (added.ReloadFactor ?? 1)),
        DamageFactor = Math.Max(tuning.MinDamageFactor, effects.DamageFactor * (added.DamageFactor ?? 1)),
        AutoFire = effects.AutoFire || added.AutoFire == true,
        Piercing = effects.Piercing || added.Piercing == true,
        Invulnerable = effects.Invulnerable || added.Invulnerable == true,
        FreeShots = effects.FreeShots || added.FreeShots == true,
    };

    /// <summary>Ids of the perks earned with <paramref name="foodsEaten"/> foods, in the order they unlock.</summary>
    public IReadOnlyList<string> UnlockedIds(int foodsEaten, IRoom? room = null, IReadOnlyCollection<string>? granted = null)
        => Unlocked(foodsEaten, room, granted).Select(perk => perk.Id).ToArray();

    /// <summary>The tier each perk a snake has is at, 1 for the first, in the order of <see cref="UnlockedIds"/>.</summary>
    public IReadOnlyList<int> TiersFor(int foodsEaten, IRoom? room = null, IReadOnlyCollection<string>? granted = null, IReadOnlyDictionary<string, int>? surges = null)
        => Unlocked(foodsEaten, room, granted).Select(perk => TierOf(perk, foodsEaten, SurgeOf(surges, perk)).Number).ToArray();

    private static int SurgeOf(IReadOnlyDictionary<string, int>? surges, PerkDefinition perk)
        => surges is not null && surges.TryGetValue(perk.Id, out var surge) ? Math.Max(0, surge) : 0;

    /// <summary>
    /// The tier a perk is at, and what it multiplies its amounts by. The rule for surges: the tier is the one the foods give (the highest
    /// eatable tier reached; the first for a perk that was given with few foods; reward-only tiers are never reached by foods) plus the tiers a reward added, but never past the last tier of the perk. So a surge is not lost
    /// as foods go up, and a perk at its last tier is not lifted further.
    /// </summary>
    private static (int Number, double Multiplier) TierOf(PerkDefinition perk, int foodsEaten, int surge = 0)
    {
        var tiers = perk.TiersInOrder();
        var reached = Math.Max(1, tiers.Count(tier => !tier.RewardOnly && tier.FoodsRequired <= foodsEaten));
        var number = Math.Min(tiers.Count, reached + Math.Max(0, surge));
        return (number, tiers[number - 1].Multiplier);
    }

    /// <summary>The perks a snake has that a tier surge can still lift: those with a tier above the one they are at.</summary>
    public IReadOnlyList<string> SurgeCandidates(int foodsEaten, IRoom? room = null, IReadOnlyCollection<string>? granted = null, IReadOnlyDictionary<string, int>? surges = null)
        => Unlocked(foodsEaten, room, granted)
            .Where(perk => TierOf(perk, foodsEaten, SurgeOf(surges, perk)).Number < perk.TiersInOrder().Count)
            .Select(perk => perk.Id).ToArray();

    /// <summary>The most tiers the perk has, 0 for a perk that does not exist.</summary>
    public int TierCountOf(string perkId) => _settings.Perks.FirstOrDefault(perk => perk.Id == perkId)?.TiersInOrder().Count ?? 0;

    /// <summary>Perks the snake does not have that work in this room and are on: what a random perk reward can give.</summary>
    public IReadOnlyList<string> UnownedPerkIds(int foodsEaten, IRoom? room = null, IReadOnlyCollection<string>? granted = null)
    {
        var settings = _settings;
        if (!settings.Enabled || room.GameplayOf().PerksOff) return [];
        var owned = UnlockedIds(foodsEaten, room, granted).ToHashSet();
        return settings.Perks.Where(perk => perk.AppliesTo(room) && !owned.Contains(perk.Id)).Select(perk => perk.Id).ToArray();
    }

    /// <summary>The cooldown abilities of the perks a snake has, each at the strength its tier gives.</summary>
    public IReadOnlyList<AbilitySpec> AbilitiesFor(int foodsEaten, IRoom? room = null, IReadOnlyCollection<string>? granted = null, IReadOnlyDictionary<string, int>? surges = null)
    {
        var tuning = _settings.Tuning;
        return Unlocked(foodsEaten, room, granted)
            .SelectMany(perk => Scaled(perk, TierOf(perk, foodsEaten, SurgeOf(surges, perk)).Multiplier, tuning)
                .Where(entry => entry.Effect.IsAbility())
                .Select(entry => new AbilitySpec(perk.Id, entry.Effect, entry.Amount, perk.CooldownSeconds * 1000, perk.DurationSeconds * 1000)))
            .ToArray();
    }

    /// <summary>What the perks a snake has do, in the room it plays in.</summary>
    public PerkEffects EffectsFor(int foodsEaten, IRoom? room = null, IReadOnlyCollection<string>? granted = null, IReadOnlyDictionary<string, int>? surges = null)
    {
        var tuning = _settings.Tuning;
        var unlocked = Entries(Unlocked(foodsEaten, room, granted), foodsEaten, tuning, surges);
        if (unlocked.Length == 0) return PerkEffects.None;
        return new PerkEffects
        {
            ExtraShots = (int)Math.Round(Sum(unlocked, PerkEffect.ExtraShots)),
            BoostSpeedBonus = Sum(unlocked, PerkEffect.BoostSpeed),
            ReloadFactor = Math.Max(tuning.MinReloadFactor, Product(unlocked, PerkEffect.FasterReload)),
            BoostLengthFactor = 1.0 + Sum(unlocked, PerkEffect.EfficientBoost),
            BurstExtraShots = (int)Math.Round(Sum(unlocked, PerkEffect.BurstShot)),
            ShotSpeedFactor = 1.0 + Sum(unlocked, PerkEffect.ShotSpeed),
            AutoFire = Has(unlocked, PerkEffect.AutoFire),
            Piercing = Has(unlocked, PerkEffect.PiercingShot),
            DamageFactor = Math.Max(tuning.MinDamageFactor, Product(unlocked, PerkEffect.Armor)),
            RegenPerSecond = Sum(unlocked, PerkEffect.Regeneration),
            MagnetRadius = Sum(unlocked, PerkEffect.Magnet),
            SpreadFactor = Math.Max(tuning.MinSpreadFactor, Product(unlocked, PerkEffect.Precision)),
            ExtraLives = Math.Min(tuning.MaxExtraLives, (int)Math.Round(Sum(unlocked, PerkEffect.ExtraLife))),
            PlunderShare = Sum(unlocked, PerkEffect.Plunder),
            LightningResistance = Resistance(unlocked, Lightning),
            MeteorResistance = Resistance(unlocked, Meteors),
            MineResistance = Resistance(unlocked, Mines),
            ZoneResistance = Resistance(unlocked, Zone)
        };
    }

    /// <summary>What is spared of an event: shares of what is left, like armor, from the entries that are for all events or for this one.</summary>
    private static double Resistance(IEnumerable<PerkEffectEntry> entries, string kind)
        => 1 - entries
            .Where(entry => entry.Effect == PerkEffect.EventResistance && (string.IsNullOrWhiteSpace(entry.Target) || entry.Target == kind))
            .Aggregate(1.0, (left, entry) => left * (1 - entry.Amount));

    /// <summary>Angles (radians) to add to the aim for each shot of a volley of <paramref name="shots"/>, centred on the aim.</summary>
    public IEnumerable<double> ShotOffsets(int shots, double spreadFactor = 1)
    {
        if (shots < 1) throw new ArgumentOutOfRangeException(nameof(shots), shots, "Must be at least 1.");
        var spread = _settings.SpreadRadians * spreadFactor;
        return Enumerable.Range(0, shots).Select(index => (index - (shots - 1) / 2.0) * spread);
    }

    /// <summary>
    /// How far to the side of the aim each shot of a volley of <paramref name="shots"/> starts, <paramref name="gap"/> apart and centred on
    /// the aim: the shots leave side by side like barrels, so with an odd number the middle one flies from the head along the aim.
    /// The same order as <see cref="ShotOffsets"/>: the shot that starts on a side leans to that side.
    /// </summary>
    public IEnumerable<double> ShotLanes(int shots, double gap)
    {
        if (shots < 1) throw new ArgumentOutOfRangeException(nameof(shots), shots, "Must be at least 1.");
        if (!(gap >= 0)) throw new ArgumentOutOfRangeException(nameof(gap), gap, "Must not be negative.");
        return Enumerable.Range(0, shots).Select(index => (index - (shots - 1) / 2.0) * gap);
    }

    /// <summary>The perks a snake has: those its foods earned and those it was given, that work here.</summary>
    private IEnumerable<PerkDefinition> Unlocked(int foodsEaten, IRoom? room, IReadOnlyCollection<string>? granted = null)
    {
        var settings = _settings;
        return settings.Enabled && !room.GameplayOf().PerksOff
            ? settings.Perks.Where(perk => (perk.EarnedWith(foodsEaten) || granted?.Contains(perk.Id) == true) && perk.AppliesTo(room))
            : [];
    }

    /// <summary>The effects of the perks, each scaled by the tier its perk is at. Switches have no strength to scale.</summary>
    private static PerkEffectEntry[] Entries(IEnumerable<PerkDefinition> perks, int foodsEaten, PerkTuningOptions tuning, IReadOnlyDictionary<string, int>? surges = null)
        => perks.SelectMany(perk => Scaled(perk, TierOf(perk, foodsEaten, SurgeOf(surges, perk)).Multiplier, tuning)).ToArray();

    /// <summary>
    /// A perk's effects at a tier's multiplier. A ratio effect (armor, reload, deep lungs) stays at most <see cref="PerkTuningOptions.MaxScaledRatio"/>,
    /// so a perk can never make a snake immune; extra lives at most <see cref="PerkTuningOptions.MaxExtraLives"/>.
    /// </summary>
    private static IEnumerable<PerkEffectEntry> Scaled(PerkDefinition perk, double multiplier, PerkTuningOptions tuning)
    {
        if (multiplier == 1) return perk.AllEffects();
        return perk.AllEffects().Select(entry => entry.Effect switch
        {
            var effect when effect.IsSwitch() => entry,
            var effect when effect.IsRatio() => entry with { Amount = Math.Min(tuning.MaxScaledRatio, entry.Amount * multiplier) },
            PerkEffect.ExtraLife => entry with { Amount = Math.Min(tuning.MaxExtraLives, Math.Round(entry.Amount * multiplier)) },
            _ => entry with { Amount = entry.Amount * multiplier }
        });
    }

    private static bool Has(IEnumerable<PerkEffectEntry> entries, PerkEffect effect)
        => entries.Any(entry => entry.Effect == effect);

    private static double Sum(IEnumerable<PerkEffectEntry> entries, PerkEffect effect)
        => entries.Where(entry => entry.Effect == effect).Sum(entry => entry.Amount);

    private static double Product(IEnumerable<PerkEffectEntry> entries, PerkEffect effect)
        => entries.Where(entry => entry.Effect == effect).Aggregate(1.0, (factor, entry) => factor * (1 - entry.Amount));

    private static IReadOnlyList<PerkDefinition> Validated(IReadOnlyList<PerkDefinition> perks, PerkTuningOptions tuning)
    {
        EnsureUniqueIds(perks);
        foreach (var perk in perks) EnsureValid(perk, tuning);
        return perks;
    }

    private static void EnsureUniqueIds(IEnumerable<PerkDefinition> perks)
    {
        var repeated = perks.GroupBy(perk => perk.Id).FirstOrDefault(group => group.Count() > 1);
        if (repeated is not null) throw new ArgumentException($"Perk id '{repeated.Key}' is used twice.", nameof(perks));
    }

    private static void EnsureValid(PerkDefinition perk, PerkTuningOptions tuning)
    {
        if (string.IsNullOrWhiteSpace(perk.Id))
            throw new ArgumentException("A perk needs an id.", nameof(perk));
        if (perk.FoodsRequired < 0)
            throw new ArgumentOutOfRangeException(nameof(perk), perk.FoodsRequired, $"Perk '{perk.Id}': the foods needed must be 1 or more, or 0 for a perk that only a reward gives.");
        var effects = perk.AllEffects();
        if (effects.Count == 0 && !perk.HasScript)
            throw new ArgumentException($"Perk '{perk.Id}' needs at least one effect, or a script.", nameof(perk));
        foreach (var entry in effects) EnsureValid(perk, entry, tuning);
        EnsureValidAbilities(perk, effects);
        EnsureValidTiers(perk);
        if (perk.Rooms.Concat(perk.ExcludedRooms).Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException($"Perk '{perk.Id}' has a blank room.", nameof(perk));
        if (!string.IsNullOrWhiteSpace(perk.Icon) && (perk.Icon.Length > 40 || !IconNames.IsValid(perk.Icon)))
            throw new ArgumentException($"Perk '{perk.Id}' icon must be an icon name the game draws ({IconNames.Rule}), such as game-icons:magnet or mdi-shield.", nameof(perk));
        if (perk.Description is { Length: > MaxDescriptionLength })
            throw new ArgumentException($"Perk '{perk.Id}' description is too long: at most {MaxDescriptionLength} characters.", nameof(perk));
    }

    private static void EnsureValidTiers(PerkDefinition perk)
    {
        if (perk.Tiers.Count + 1 > PerkDefinition.MaxTiers)
            throw new ArgumentException($"Perk '{perk.Id}' has too many tiers: at most {PerkDefinition.MaxTiers}, the first included.", nameof(perk));
        foreach (var tier in perk.Tiers)
        {
            if (tier.FoodsRequired <= perk.FoodsRequired)
                throw new ArgumentOutOfRangeException(nameof(perk), tier.FoodsRequired, $"Perk '{perk.Id}': a tier must ask for more than the {perk.FoodsRequired} foods of the first.");
            if (!(tier.Multiplier > 0 && tier.Multiplier <= 10))
                throw new ArgumentOutOfRangeException(nameof(perk), tier.Multiplier, $"Perk '{perk.Id}': a tier must multiply by more than 0 and at most 10.");
        }
        var ordered = perk.Tiers.OrderBy(tier => tier.FoodsRequired).ToList();
        var firstRewardOnly = ordered.FindIndex(tier => tier.RewardOnly);
        if (firstRewardOnly >= 0 && ordered.Skip(firstRewardOnly).Any(tier => !tier.RewardOnly))
            throw new ArgumentException($"Perk '{perk.Id}': a reward-only tier must come after every tier that foods can reach.", nameof(perk));
        if (perk.Tiers.Zip(perk.Tiers.Skip(1), (before, after) => after.FoodsRequired <= before.FoodsRequired).Any(notIncreasing => notIncreasing))
            throw new ArgumentException($"Perk '{perk.Id}': each tier must ask for more foods than the one before.", nameof(perk));
    }

    private static void EnsureValid(PerkDefinition perk, PerkEffectEntry entry, PerkTuningOptions tuning)
    {
        if (entry.Amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(perk), entry.Amount, $"Perk '{perk.Id}' needs an amount above zero.");
        if (entry.Effect.IsRatio() && entry.Amount >= 1)
            throw new ArgumentOutOfRangeException(nameof(perk), entry.Amount, $"Perk '{perk.Id}' needs an amount below 1.");
        if (entry.Effect == PerkEffect.ExtraLife && entry.Amount > tuning.MaxExtraLives)
            throw new ArgumentOutOfRangeException(nameof(perk), entry.Amount, $"Perk '{perk.Id}': an extra life perk gives at most {tuning.MaxExtraLives} lives.");
        if (!string.IsNullOrWhiteSpace(entry.Target) && (entry.Effect != PerkEffect.EventResistance || !EventKinds.Contains(entry.Target)))
            throw new ArgumentException($"Perk '{perk.Id}': a target is only for event resistance, and is one of {string.Join(", ", EventKinds)}.", nameof(perk));
    }

    private static void EnsureValidAbilities(PerkDefinition perk, IReadOnlyList<PerkEffectEntry> effects)
    {
        if (perk.CooldownSeconds is < 0 or > 3600 || perk.DurationSeconds is < 0 or > 600)
            throw new ArgumentOutOfRangeException(nameof(perk), perk.CooldownSeconds, $"Perk '{perk.Id}': the cooldown is 0 to 3600 seconds and the duration 0 to 600.");
        var abilities = effects.Where(entry => entry.Effect.IsAbility()).ToArray();
        if (abilities.Length == 0) return;
        if (perk.CooldownSeconds < 1)
            throw new ArgumentException($"Perk '{perk.Id}' has a cooldown ability and needs a cooldown of at least 1 second.", nameof(perk));
        if (perk.DurationSeconds < 1 && abilities.Any(entry => entry.Effect != PerkEffect.HealPulse))
            throw new ArgumentException($"Perk '{perk.Id}': a shield burst, dash or vacuum burst needs a duration of at least 1 second.", nameof(perk));
    }
}
