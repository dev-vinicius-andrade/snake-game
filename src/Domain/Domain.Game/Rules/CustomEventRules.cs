using System.Text.Json;
using System.Text.RegularExpressions;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

/// <summary>A recipe that does not hold up: every reason, in plain words.</summary>
public sealed class CustomEventInvalidException(IReadOnlyList<string> problems)
    : ArgumentException(string.Join(" ", problems))
{
    public IReadOnlyList<string> Problems { get; } = problems;
}

/// <summary>What a recipe costs at most: objects alive at once, bytes it adds to a snapshot, and the mass it can take in its worst second.</summary>
public sealed record CustomEventCost(int Objects, int SnapshotBytes, int Danger);

/// <summary>The area of a running event: a circle, or the whole map (<see cref="Radius"/> 0).</summary>
public readonly record struct CustomEventArea(double X, double Y, double Radius)
{
    public static CustomEventArea WholeMap { get; } = new(0, 0, 0);

    public bool IsWholeMap => Radius <= 0;
}

/// <summary>
/// The rules of custom events (docs/CUSTOM_EVENTS.md): what a recipe may be (every limit of <see cref="CustomEventLimits"/>), what it costs,
/// and the pure parts of running one: where its strikes and food land, when its strikes are marked, who is inside its area. Random numbers
/// and the clock are passed in.
/// </summary>
public static partial class CustomEventRules
{
    /// <summary>The kind of a custom event as the trigger of a room names it: <c>custom:&lt;id&gt;</c>.</summary>
    public const string TriggerPrefix = "custom:";

    /// <summary>Keys and names of the built-in events: a recipe may not take one, so a room toggle or a trigger never means two things.</summary>
    public static IReadOnlySet<string> BuiltInIds { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "lightning", "meteors", "meteor", "turret", "boss", "zone", "fruit-shower", "fruitshower", "bounty", "mine-field", "mines",
        "sugar-rush", "sugarrush", "maze", "vault", "custom",
    };

    /// <summary>The sounds the client has (Application.Ui/src/audio/sounds.ts, docs/SOUND.md).</summary>
    public static IReadOnlyList<string> Sounds { get; } =
    [
        "eat", "prize", "shoot", "hit", "hurt", "broke", "die", "kill", "boost", "lightning", "meteor", "mine", "turretHit", "bountyStart",
        "bountyClaimed", "shower", "rush", "mazeOpen", "mazeEnter", "mazeWall", "mazePrize", "vaultOpen", "saved", "ability",
    ];

    /// <summary>The placeholders a banner text may hold.</summary>
    public static IReadOnlyList<string> Placeholders { get; } = ["{n}", "{s}", "{d}"];

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColourPattern();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex PlaceholderPattern();

    /// <summary>Whether a trigger kind names a custom event, and which.</summary>
    public static bool IsTrigger(string? kind, out string id)
    {
        id = "";
        if (kind is null || !kind.StartsWith(TriggerPrefix, StringComparison.OrdinalIgnoreCase)) return false;
        id = kind[TriggerPrefix.Length..];
        return id.Length > 0;
    }

    /// <summary>Throws <see cref="CustomEventInvalidException"/> with every reason when the recipes would not be accepted.</summary>
    public static void EnsureValid(IReadOnlyList<CustomEventDefinition> events)
    {
        var problems = Problems(events);
        if (problems.Count > 0) throw new CustomEventInvalidException(problems);
    }

    /// <summary>Every reason the recipes would be refused, each of one recipe first, then those of the list (ids used twice, too many).</summary>
    public static IReadOnlyList<string> Problems(IReadOnlyList<CustomEventDefinition> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var problems = new List<string>();
        if (events.Count > CustomEventLimits.MaxEvents) problems.Add($"There may be at most {CustomEventLimits.MaxEvents} custom events.");
        foreach (var definition in events)
        {
            if (definition is null) { problems.Add("A custom event is empty."); continue; }
            problems.AddRange(Problems(definition));
        }
        var repeated = events.Where(definition => definition is not null)
            .GroupBy(definition => definition.Id, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1).Select(group => group.Key);
        problems.AddRange(repeated.Select(id => $"Two custom events share the id '{id}'."));
        return problems;
    }

    /// <summary>Every reason this recipe would be refused, in plain words, each starting with what it is about.</summary>
    public static IReadOnlyList<string> Problems(CustomEventDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var problems = new List<string>();
        var who = string.IsNullOrWhiteSpace(definition.Id) ? "A custom event" : $"Event '{definition.Id}'";
        void Add(string reason) => problems.Add($"{who}: {reason}.");

        IdProblems(definition.Id, Add);
        if (definition.Version is < 1 or > CustomEventDefinition.CurrentVersion) Add($"version {definition.Version} is not known");
        if (!Enum.IsDefined(definition.Status)) Add("the status must be off, trial or live");
        LookProblems(definition, Add);
        TimingProblems(definition, Add);
        PlaceProblems(definition, Add);
        EffectProblems(definition, Add);
        return problems;
    }

    private static void IdProblems(string id, Action<string> add)
    {
        if (string.IsNullOrWhiteSpace(id)) { add("it needs an id"); return; }
        if (id.Length is < CustomEventLimits.MinIdLength or > CustomEventLimits.MaxIdLength || !IdPattern().IsMatch(id))
            add($"the id must be {CustomEventLimits.MinIdLength} to {CustomEventLimits.MaxIdLength} small letters, digits or dashes");
        if (BuiltInIds.Contains(id)) add("the id is the name of a built-in event");
    }

    private static void LookProblems(CustomEventDefinition definition, Action<string> add)
    {
        TextProblems("the English name", definition.NameEn, CustomEventLimits.MaxNameLength, required: true, placeholders: false, add);
        TextProblems("the Portuguese name", definition.NamePt, CustomEventLimits.MaxNameLength, required: false, placeholders: false, add);
        TextProblems("the English text", definition.TextEn, CustomEventLimits.MaxTextLength, required: false, placeholders: true, add);
        TextProblems("the Portuguese text", definition.TextPt, CustomEventLimits.MaxTextLength, required: false, placeholders: true, add);
        if (string.IsNullOrEmpty(definition.Icon) || definition.Icon.Length > CustomEventLimits.MaxIconLength || !IconNames.IsValid(definition.Icon))
            add($"the icon must be one of the game's icons ({IconNames.Rule})");
        if (string.IsNullOrEmpty(definition.Colour) || !ColourPattern().IsMatch(definition.Colour)) add("the colour must be written #rrggbb");
        if (!Sounds.Contains(definition.Sound)) add($"the sound must be one the game has ({string.Join(", ", Sounds)})");
        if (definition.TintColour is { } tint && !ColourPattern().IsMatch(tint)) add("the tint colour must be written #rrggbb");
        if (definition.TintAlpha is { } alpha && !(alpha >= 0 && alpha <= CustomEventLimits.MaxTintAlpha))
            add($"the tint must be 0 to {CustomEventLimits.MaxTintAlpha} strong");
    }

    private static void TextProblems(string what, string? text, int maxLength, bool required, bool placeholders, Action<string> add)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            if (required) add($"{what} is missing");
            return;
        }
        if (text.Length > maxLength) add($"{what} is longer than {maxLength} characters");
        if (text.Any(char.IsControl)) add($"{what} has a control character (a line break or a tab)");
        if (text.Contains('<') || text.Contains('>')) add($"{what} may not hold < or >");
        var unknown = PlaceholderPattern().Matches(text).Select(match => match.Value).Where(found => !placeholders || !Placeholders.Contains(found)).Distinct().ToList();
        if (unknown.Count > 0)
            add(placeholders
                ? $"{what} has {string.Join(", ", unknown)}: the placeholders are {string.Join(", ", Placeholders)}"
                : $"{what} may not hold placeholders ({string.Join(", ", unknown)})");
    }

    private static void TimingProblems(CustomEventDefinition definition, Action<string> add)
    {
        if (definition.DurationSeconds is < CustomEventLimits.MinDurationSeconds or > CustomEventLimits.MaxDurationSeconds)
            add($"it must last {CustomEventLimits.MinDurationSeconds} seconds to {CustomEventLimits.MaxDurationSeconds / 60} minutes");
        if (definition.WarningSeconds is < 0 or > CustomEventLimits.MaxWarningSeconds) add($"the warning must be 0 to {CustomEventLimits.MaxWarningSeconds} seconds");
        if (definition.MinIntervalSeconds < CustomEventLimits.MinIntervalSeconds)
            add($"the shortest wait between two must be at least {CustomEventLimits.MinIntervalSeconds} seconds");
        if (definition.MaxIntervalSeconds < definition.MinIntervalSeconds) add("the longest wait must not be shorter than the shortest");
        if (definition.MaxIntervalSeconds > CustomEventLimits.MaxIntervalSeconds) add($"the longest wait must be at most {CustomEventLimits.MaxIntervalSeconds} seconds");
        if (definition.MinPlayers is < 1 or > CustomEventLimits.MaxMinPlayers) add($"it needs 1 to {CustomEventLimits.MaxMinPlayers} players");
    }

    private static void PlaceProblems(CustomEventDefinition definition, Action<string> add)
    {
        if (!Enum.IsDefined(definition.Place)) add("where must be the whole map, a circle or around a snake");
        if (definition.HasArea && definition.Radius is < CustomEventLimits.MinAreaRadius or > CustomEventLimits.MaxAreaRadius)
            add($"the radius of the circle must be {CustomEventLimits.MinAreaRadius} to {CustomEventLimits.MaxAreaRadius}");
    }

    private static void EffectProblems(CustomEventDefinition definition, Action<string> add)
    {
        var effects = definition.Effects ?? [];
        if (effects.Count == 0) add("it needs at least one effect");
        if (effects.Count > CustomEventLimits.MaxEffects) add($"it may have at most {CustomEventLimits.MaxEffects} effects");
        for (var index = 0; index < effects.Count; index++)
        {
            var effect = effects[index];
            if (effect is null) { add($"effect {index + 1} is empty"); continue; }
            EffectProblems(definition, effect, $"effect {index + 1}", add);
        }
        var strikes = effects.Where(effect => effect?.Block == CustomEventBlock.Strikes).Sum(effect => Math.Max(0, effect!.Count));
        if (strikes > CustomEventLimits.MaxStrikesPerEvent) add($"its strikes add up to {strikes}; at most {CustomEventLimits.MaxStrikesPerEvent}");
        var food = effects.Where(effect => effect?.Block == CustomEventBlock.FoodRain).Sum(effect => Math.Max(0, effect!.PerSecond));
        if (food > CustomEventLimits.MaxFoodPerSecond) add($"its food rains add up to {food} a second; at most {CustomEventLimits.MaxFoodPerSecond}");
    }

    private static void EffectProblems(CustomEventDefinition definition, CustomEventEffect effect, string which, Action<string> add)
    {
        if (!Enum.IsDefined(effect.Block)) { add($"{which} is not a block this server knows"); return; }
        if (effect.FromSecond < 0 || effect.FromSecond >= definition.DurationSeconds) add($"{which} must start within the event (0 to {definition.DurationSeconds - 1} s)");
        if (effect.ToSecond is { } to && (to <= effect.FromSecond || to > definition.DurationSeconds))
            add($"{which} must end after it starts and no later than the event ({definition.DurationSeconds} s)");
        switch (effect.Block)
        {
            case CustomEventBlock.Strikes:
                StrikeProblems(effect, which, add);
                break;
            case CustomEventBlock.FoodRain:
                if (!(effect.PerSecond >= CustomEventLimits.MinFoodPerSecond && effect.PerSecond <= CustomEventLimits.MaxFoodPerSecond))
                    add($"{which}: food must fall {CustomEventLimits.MinFoodPerSecond} to {CustomEventLimits.MaxFoodPerSecond} a second");
                if (effect.ValueFactor is < 1 or > CustomEventLimits.MaxFoodValue) add($"{which}: a food must be worth 1 to {CustomEventLimits.MaxFoodValue}");
                break;
            case CustomEventBlock.AreaEffect:
                if (PowerUpProblem(effect.Effect, effect.Amount) is { } problem) add($"{which}: {problem}");
                break;
        }
    }

    private static void StrikeProblems(CustomEventEffect effect, string which, Action<string> add)
    {
        if (effect.Count is < 1 or > CustomEventLimits.MaxStrikesPerEvent) add($"{which}: 1 to {CustomEventLimits.MaxStrikesPerEvent} strikes");
        if (effect.StrikeRadius is < CustomEventLimits.MinStrikeRadius or > CustomEventLimits.MaxStrikeRadius)
            add($"{which}: a strike reaches {CustomEventLimits.MinStrikeRadius} to {CustomEventLimits.MaxStrikeRadius}");
        if (effect.WarningMilliseconds is < CustomEventLimits.MinStrikeWarningMilliseconds or > CustomEventLimits.MaxStrikeWarningMilliseconds)
            add($"{which}: a strike is marked {CustomEventLimits.MinStrikeWarningMilliseconds} to {CustomEventLimits.MaxStrikeWarningMilliseconds} milliseconds before it falls");
        if (!(effect.AimedShare >= 0 && effect.AimedShare <= 1)) add($"{which}: the aimed share must be 0 to 1");
        if (!Enum.IsDefined(effect.Look)) add($"{which}: strikes look like lightning or meteors");
    }

    /// <summary>Why an area cannot give this power-up at this amount, or null. The ranges are those of the power-ups of the rewards.</summary>
    private static string? PowerUpProblem(string? effect, double amount)
    {
        if (PerkReward.PowerUpKindOf(effect) is not { } kind)
            return $"the effect must be one of {string.Join(", ", PerkReward.PowerUpKinds.Select(known => known.Effect))}";
        if (kind.IsSwitch) return null;
        if (kind.IsShare && !(amount > 0 && amount < 1)) return $"a {kind.Effect} effect needs an amount above 0 and below 1";
        if (!kind.IsShare && !(amount > 0 && amount <= kind.MaxAmount)) return $"a {kind.Effect} effect needs an amount above 0 and at most {kind.MaxAmount}";
        return null;
    }

    /// <summary>
    /// The ids of the Live recipes of <paramref name="after"/> that are new, newly Live or changed since <paramref name="before"/>: putting one
    /// Live, or changing one that is, is for the owner only. Taking one off Live is not in the list.
    /// </summary>
    public static IReadOnlyList<string> LiveChanges(IReadOnlyList<CustomEventDefinition> before, IReadOnlyList<CustomEventDefinition> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var earlier = before.Where(definition => definition is not null)
            .GroupBy(definition => definition.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        return after.Where(definition => definition is { Status: CustomEventStatus.Live })
            .Where(definition => !earlier.TryGetValue(definition.Id, out var old) || old.Status != CustomEventStatus.Live || !Same(old, definition))
            .Select(definition => definition.Id).ToList();
    }

    /// <summary>Whether two recipes say the same thing, field by field (the lists by their content).</summary>
    public static bool Same(CustomEventDefinition left, CustomEventDefinition right)
        => JsonSerializer.Serialize(left, GameplayConfig.Json) == JsonSerializer.Serialize(right, GameplayConfig.Json);

    /// <summary>
    /// The most a recipe costs while it runs: the strikes it has marked at once (each is an object and about 45 bytes of every snapshot), the
    /// bytes of its entry in the snapshot, and its danger: mass the strikes of its worst second can take from one snake.
    /// </summary>
    public static CustomEventCost CostOf(CustomEventDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        const int entryBytes = 60;
        const int strikeBytes = 45;
        const double segment = 15;
        var strikesAlive = 0;
        var danger = 0.0;
        foreach (var effect in (definition.Effects ?? []).Where(effect => effect?.Block == CustomEventBlock.Strikes))
        {
            var seconds = Math.Max(1, effect.EndSecond(definition.DurationSeconds) - effect.FromSecond);
            var perSecond = effect.Count / (double)seconds;
            strikesAlive += Math.Min(effect.Count, (int)Math.Ceiling(perSecond * effect.WarningMilliseconds / 1000.0));
            // A strike on the body takes about one mass a segment across it; on the head, at most what a shot of a new snake takes (60%, said as 60).
            danger += Math.Ceiling(perSecond) * (2 * effect.StrikeRadius / segment + (effect.HeadsToo ? 60 : 0));
        }
        strikesAlive = Math.Min(strikesAlive, CustomEventLimits.MaxStrikesPerEvent);
        return new CustomEventCost(strikesAlive, entryBytes + strikesAlive * strikeBytes, (int)Math.Ceiling(danger));
    }

    /// <summary>
    /// Where the event happens in a room: the whole map; a circle at a random spot, whole inside the room where it fits; or a circle around
    /// a random living snake's head (none living: a random spot).
    /// </summary>
    public static CustomEventArea AreaFor(CustomEventDefinition definition, double width, double height, IReadOnlyList<Point> heads, Func<double> random)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(random);
        if (!definition.HasArea) return CustomEventArea.WholeMap;
        if (definition.Place == CustomEventPlace.AroundSnake && heads.Count > 0)
        {
            var head = heads[Math.Min((int)(random() * heads.Count), heads.Count - 1)];
            return new CustomEventArea(head.X, head.Y, definition.Radius);
        }
        return new CustomEventArea(Within(random(), definition.Radius, width), Within(random(), definition.Radius, height), definition.Radius);
    }

    /// <summary>A coordinate at least <paramref name="margin"/> from both ends of a side, or the middle of a side too short for that.</summary>
    private static double Within(double roll, double margin, double side)
        => side > 2 * margin ? margin + roll * (side - 2 * margin) : side / 2;

    /// <summary>A random point inside the area (evenly over it), kept inside the room.</summary>
    public static Point SpotIn(CustomEventArea area, double width, double height, Func<double> random)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (area.IsWholeMap) return new Point(random() * width, random() * height);
        var angle = random() * 2 * Math.PI;
        var distance = area.Radius * Math.Sqrt(random());
        return new Point(Math.Clamp(area.X + Math.Cos(angle) * distance, 0, width), Math.Clamp(area.Y + Math.Sin(angle) * distance, 0, height));
    }

    /// <summary>Whether a point is inside the area, the short way round the world as the zone has it.</summary>
    public static bool Contains(CustomEventArea area, Point point, double width, double height)
        => area.IsWholeMap || !WorldEventRules.IsOutsideZone(point, new Point(area.X, area.Y), area.Radius, width, height);

    /// <summary>
    /// The moments the strikes of an effect are marked, spread at random over its time so the last one still falls before it ends (when
    /// there is room for that), in order.
    /// </summary>
    public static IReadOnlyList<DateTimeOffset> StrikeMoments(CustomEventEffect effect, int durationSeconds, DateTimeOffset onAt, Func<double> random)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(random);
        var from = effect.FromSecond;
        var last = Math.Max(from, effect.EndSecond(durationSeconds) - effect.WarningMilliseconds / 1000.0);
        return Enumerable.Range(0, Math.Max(0, effect.Count))
            .Select(_ => onAt.AddSeconds(from + random() * (last - from))).Order().ToArray();
    }

    /// <summary>
    /// Where a strike lands: inside the area, or, for an aimed one, near the head of a random living snake inside the area (within
    /// <paramref name="aimSpread"/> of the strike's radius of it, as lightning aims: <see cref="WorldEventTuningOptions.StrikeAimSpread"/>, its default when left out).
    /// </summary>
    public static Point StrikeSpot(CustomEventEffect effect, CustomEventArea area, double width, double height, IReadOnlyList<Point> heads, Func<double> random,
        double? aimSpread = null)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(random);
        var inside = heads.Where(head => Contains(area, head, width, height)).ToArray();
        if (inside.Length == 0 || random() >= effect.AimedShare) return SpotIn(area, width, height, random);
        var aimed = inside[Math.Min((int)(random() * inside.Length), inside.Length - 1)];
        var angle = random() * 2 * Math.PI;
        var distance = random() * effect.StrikeRadius * (aimSpread ?? WorldEventTuningOptions.Defaults.StrikeAimSpread);
        return new Point(Math.Clamp(aimed.X + Math.Cos(angle) * distance, 0, width), Math.Clamp(aimed.Y + Math.Sin(angle) * distance, 0, height));
    }

    /// <summary>
    /// The food a rain owes since it last poured: whole foods to drop now and the part of one carried to the next time. A stall pours at most
    /// <see cref="CustomEventLimits.MaxFoodCatchUpSeconds"/> of food.
    /// </summary>
    public static (int Foods, double Carry) FoodOwed(double perSecond, double carry, TimeSpan since)
    {
        var seconds = Math.Clamp(since.TotalSeconds, 0, CustomEventLimits.MaxFoodCatchUpSeconds);
        var owed = carry + seconds * perSecond;
        var foods = (int)Math.Floor(owed + 1e-9);
        return (foods, Math.Max(0, owed - foods));
    }

    /// <summary>How far a room holds an event: the biggest of its circle and its strikes. A room that cannot hold it never gets it.</summary>
    public static double ReachOf(CustomEventDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var strikes = (definition.Effects ?? []).Where(effect => effect?.Block == CustomEventBlock.Strikes).Select(effect => (double)effect.StrikeRadius).DefaultIfEmpty(0).Max();
        return Math.Max(definition.HasArea ? definition.Radius : 0, strikes);
    }
}
