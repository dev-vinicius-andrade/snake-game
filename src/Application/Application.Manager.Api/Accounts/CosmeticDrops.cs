using System.Globalization;

namespace Application.Manager.Api.Accounts;

/// <summary>The cosmetics the manager makes by itself every day (docs/COSMETICS.md, "Drops and uniques").</summary>
public sealed record CosmeticDropOptions
{
    public const string SectionName = "CosmeticDrops";

    /// <summary>Off: nothing is made. What was made before stays.</summary>
    public bool Enabled { get; init; }

    /// <summary>Cosmetics made each UTC day that anyone can buy while they are in the shop.</summary>
    public int PerDay { get; init; } = 3;

    /// <summary>How long what was made stays in the shop, from the start of its day.</summary>
    public int Hours { get; init; } = 48;

    /// <summary>Whether each day also has one cosmetic that only one account can ever own.</summary>
    public bool Unique { get; init; } = true;
}

/// <summary>
/// A look of the game that made cosmetics are drawn from: colours chosen by hand to go together and with the floor and the signals of
/// the game, the dark floor and marks that go with them, and the word of the theme in each language. Nothing is ever made of a colour
/// that is not in a theme, which is what keeps a made cosmetic looking like it belongs.
/// </summary>
public sealed record CosmeticTheme(string Id, string En, string Pt, IReadOnlyList<string> Colors, string Floor, string Marks);

/// <summary>
/// Makes the cosmetics of a day. The same day gives the same cosmetics on every manager, so two managers never make two different ones
/// under one id. Chance only picks: the theme, the kind, which colours of the theme and in which order, and the style.
/// </summary>
public static class CosmeticGenerator
{
    public static IReadOnlyList<CosmeticTheme> Themes { get; } =
    [
        new("ember", "Ember", "Brasa", ["#ff7b00", "#ffb703", "#ffd23f", "#ff9e6d"], "#1a0f0a", "#3a2014"),
        new("frost", "Frost", "Gelo", ["#a8e6ff", "#5cc8ff", "#e8f6ff", "#7fb8ff"], "#0a1220", "#1a2f4a"),
        new("forest", "Forest", "Floresta", ["#8ac926", "#4ade80", "#c5e86c", "#2fbf71"], "#0c1a12", "#1c3a26"),
        new("synthwave", "Synthwave", "Synthwave", ["#ff5fd2", "#b388ff", "#5ce1e6", "#ffd166"], "#160a26", "#3a1a5c"),
        new("toxic", "Toxic", "Veneno", ["#b6ff3b", "#7dff7a", "#e4ff6b", "#39e58c"], "#0d1a0a", "#23401a"),
        new("candy", "Candy", "Doce", ["#ff8fab", "#ffc2d1", "#a0e7e5", "#fbe7c6"], "#1a0f18", "#3a2036"),
        new("royal", "Royal", "Realeza", ["#9d4edd", "#c77dff", "#ffd700", "#e0aaff"], "#120a20", "#2c1a4a"),
        new("ocean", "Ocean", "Oceano", ["#3a86ff", "#48cae4", "#90e0ef", "#5e9bff"], "#08121f", "#16304f"),
        new("sunset", "Sunset", "Poente", ["#ffd60a", "#ff9e00", "#ff6b6b", "#ff8fa3"], "#1c0f14", "#40202c"),
        new("bone", "Bone", "Osso", ["#f8f9fa", "#dee2e6", "#ced4da", "#fff3b0"], "#121214", "#2a2a30"),
        new("gold", "Gold", "Ouro", ["#ffd700", "#ffb700", "#fff3b0", "#ffe066"], "#1a1508", "#3a3012"),
        new("neon", "Neon", "Neon", ["#00f5d4", "#fee440", "#f15bb5", "#9b5de5"], "#0a0a16", "#20203a"),
    ];

    /// <summary>What a cosmetic of a kind is called, in English and in Portuguese: the name is this and the word of the theme.</summary>
    private static readonly Dictionary<string, (string En, string Pt)[]> Nouns = new(StringComparer.Ordinal)
    {
        [CosmeticKinds.Skin] = [("Scales", "Escamas"), ("Hide", "Couro"), ("Coat", "Manto")],
        [CosmeticKinds.Glow] = [("Aura", "Aura"), ("Halo", "Halo"), ("Shine", "Brilho")],
        [CosmeticKinds.Eyes] = [("Gaze", "Olhar"), ("Stare", "Encarada"), ("Eyes", "Olhos")],
        [CosmeticKinds.Trail] = [("Trail", "Rastro"), ("Wake", "Esteira"), ("Tail", "Cauda")],
        [CosmeticKinds.Burst] = [("Burst", "Explosão"), ("Sparks", "Faíscas"), ("Flare", "Clarão")],
        [CosmeticKinds.Background] = [("Floor", "Chão"), ("Depths", "Profundezas"), ("Night", "Noite")],
    };

    /// <summary>The kinds a drop can be, a kind more often the more times it is here.</summary>
    private static readonly string[] DropKinds =
    [
        CosmeticKinds.Skin, CosmeticKinds.Skin, CosmeticKinds.Skin, CosmeticKinds.Glow, CosmeticKinds.Glow, CosmeticKinds.Eyes, CosmeticKinds.Eyes,
        CosmeticKinds.Trail, CosmeticKinds.Trail, CosmeticKinds.Burst, CosmeticKinds.Background, CosmeticKinds.Background,
    ];

    /// <summary>The only copy of something is worth having where everyone looks: on the body, around it or behind it.</summary>
    private static readonly string[] UniqueKinds = [CosmeticKinds.Skin, CosmeticKinds.Glow, CosmeticKinds.Trail];

    private static readonly Dictionary<string, int> BasePrice = new(StringComparer.Ordinal)
    {
        [CosmeticKinds.Skin] = 300, [CosmeticKinds.Glow] = 400, [CosmeticKinds.Eyes] = 250, [CosmeticKinds.Trail] = 400, [CosmeticKinds.Burst] = 350,
        [CosmeticKinds.Background] = 250,
    };

    public const int PerExtraColor = 100;
    public const int ForAStyle = 150;
    public const int UniqueTimes = 4;
    public const string DropPrefix = "drop-";
    public const string UniquePrefix = "unique-";

    /// <summary>The most made for one day, whatever the settings say.</summary>
    public const int MaxPerDay = 12;

    /// <summary>
    /// What is made for the day: <see cref="CosmeticDropOptions.PerDay"/> drops, then the unique one when there is one. Each leaves the
    /// shop <see cref="CosmeticDropOptions.Hours"/> after the day began. Whether making is switched on is not looked at here.
    /// </summary>
    public static IReadOnlyList<CosmeticItem> ForDay(DateOnly day, CosmeticDropOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var until = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddHours(Math.Max(1, options.Hours));
        var stamp = day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var made = new List<CosmeticItem>();
        for (var index = 0; index < Math.Clamp(options.PerDay, 0, MaxPerDay); index++)
            made.Add(Make($"{DropPrefix}{stamp}-{index + 1}", new Chance(day.DayNumber, index), until, unique: false));
        if (options.Unique) made.Add(Make($"{UniquePrefix}{stamp}", new Chance(day.DayNumber, -1), until, unique: true));
        return made.AsReadOnly();
    }

    private static CosmeticItem Make(string id, Chance chance, DateTimeOffset until, bool unique)
    {
        var theme = chance.Of(Themes);
        var kind = chance.Of(unique ? UniqueKinds : DropKinds);
        var noun = chance.Of(Nouns[kind]);
        var names = new Dictionary<string, string> { ["en"] = $"{theme.En} {noun.En}", ["pt"] = $"{noun.Pt} de {theme.Pt}" };
        if (kind == CosmeticKinds.Background)
            return new CosmeticItem(id, kind, BasePrice[kind], [theme.Floor, theme.Marks], Names: names, Style: chance.Of(BackgroundStyles), AvailableUntil: until);

        // The only copy shows more of its theme: three colours at least, and a style when its kind has one.
        var count = unique ? chance.Between(3, theme.Colors.Count) : chance.Between(1, theme.Colors.Count);
        var first = chance.Between(0, theme.Colors.Count - 1);
        var colors = Enumerable.Range(0, count).Select(at => theme.Colors[(first + at) % theme.Colors.Count]).ToList();
        var style = StyleOf(kind, count, chance, always: unique);
        var price = BasePrice[kind] + PerExtraColor * (count - 1) + (style is null ? 0 : ForAStyle);
        return new CosmeticItem(id, kind, unique ? price * UniqueTimes : price, colors, kind == CosmeticKinds.Skin ? chance.Between(1, 4) : 1, Names: names,
            Style: style, AvailableUntil: until, Unique: unique);
    }

    private static readonly string?[] BackgroundStyles = [null, null, CosmeticStyles.Lines, CosmeticStyles.Cross, CosmeticStyles.None];
    private static readonly string?[] EyeStyles = [null, CosmeticStyles.Cyclops, CosmeticStyles.Visor];

    private static string? StyleOf(string kind, int colors, Chance chance, bool always) => kind switch
    {
        CosmeticKinds.Eyes => chance.Of(EyeStyles),
        // Sliding or fading takes two colours to show.
        CosmeticKinds.Skin when colors >= 2 => chance.Of(always ? [CosmeticStyles.Flow, CosmeticStyles.Gradient] : new[] { null, null, CosmeticStyles.Flow, CosmeticStyles.Gradient }),
        _ => null,
    };

    /// <summary>
    /// Numbers that look like chance and are the same for the same day and place in it, on any machine and any version of the runtime
    /// (SplitMix64, written out here so that it never changes under what was already made).
    /// </summary>
    private sealed class Chance(int day, int index)
    {
        private ulong _state = unchecked((ulong)day * 0x9E3779B97F4A7C15UL + (ulong)(index + 2) * 0xD1B54A32D192ED03UL);

        private ulong Next()
        {
            unchecked
            {
                var z = _state += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>A whole number from <paramref name="low"/> to <paramref name="high"/>, both included.</summary>
        public int Between(int low, int high) => low + (int)(Next() % (ulong)(high - low + 1));

        public T Of<T>(IReadOnlyList<T> options) => options[Between(0, options.Count - 1)];
    }
}

/// <summary>
/// Puts the cosmetics of today in the catalogue when they are not there yet. Safe to run any number of times and on every manager: the
/// ids follow from the day. Does nothing when making is off or the catalogue is the code's.
/// </summary>
public sealed class CosmeticDrops(ICosmeticCatalog catalog, TimeProvider time, CosmeticDropOptions options, ILogger<CosmeticDrops>? logger = null)
{
    public CosmeticDropOptions Options => options;

    /// <summary>How many were added now.</summary>
    public int Make()
    {
        if (!options.Enabled || !catalog.IsWritable) return 0;
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var known = catalog.All().Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var added = 0;
        foreach (var item in CosmeticGenerator.ForDay(today, options).Where(item => !known.Contains(item.Id)))
        {
            if (CosmeticRules.Validate(item) is { } invalid)
            {
                logger?.LogWarning("The cosmetic {Id} made for {Day} was not acceptable ({Reason}) and was left out", item.Id, today, invalid);
                continue;
            }
            if (catalog.Save(item) == CosmeticChange.Saved) added++;
        }
        if (added > 0) logger?.LogInformation("Made {Count} cosmetics for {Day}", added, today);
        return added;
    }
}

/// <summary>Makes the cosmetics of the day when the manager starts and when a new day begins.</summary>
public sealed class CosmeticDropService(CosmeticDrops drops, ILogger<CosmeticDropService> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!drops.Options.Enabled) return;
        // After the migrations and the seed of the built-in cosmetics, which run as the manager starts.
        await Task.Yield();
        using var timer = new PeriodicTimer(Every);
        do
        {
            try
            {
                drops.Make();
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Making the cosmetics of the day failed; it is tried again in a while");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

public static class CosmeticDropsServiceCollectionExtensions
{
    public static IServiceCollection AddCosmeticDrops(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddSingleton(configuration.GetSection(CosmeticDropOptions.SectionName).Get<CosmeticDropOptions>() ?? new CosmeticDropOptions());
        services.AddSingleton(provider => new CosmeticDrops(provider.GetRequiredService<ICosmeticCatalog>(), provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<CosmeticDropOptions>(), provider.GetService<ILogger<CosmeticDrops>>()));
        services.AddHostedService<CosmeticDropService>();
        return services;
    }
}
