using System.Globalization;
using Domain.Game.Accounts;
using Domain.Game.Rules;
using System.Text.RegularExpressions;
using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>The kinds of cosmetic (docs/COSMETICS.md). A player wears one of each at most.</summary>
public static class CosmeticKinds
{
    /// <summary>The colours of the body of the snake.</summary>
    public const string Skin = "skin";

    /// <summary>Light around the snake.</summary>
    public const string Glow = "glow";

    /// <summary>The floor of the play field, for the player who wears it alone.</summary>
    public const string Background = "background";

    /// <summary>The eyes on the head of the snake: their shape and colour, inside the head.</summary>
    public const string Eyes = "eyes";

    /// <summary>Fading blocks behind the tail.</summary>
    public const string Trail = "trail";

    /// <summary>The sparks a snake leaves where it dies.</summary>
    public const string Burst = "burst";

    /// <summary>Background music while playing, heard by the player who wears it alone: a track the client plays from a recipe of notes.</summary>
    public const string Music = "music";

    /// <summary>The sound of eating, heard by the player who wears it alone.</summary>
    public const string Eat = "eat";

    /// <summary>The sound of a kill, heard by the player who wears it alone.</summary>
    public const string Kill = "kill";

    public static IReadOnlyList<string> All { get; } = [Skin, Glow, Background, Eyes, Trail, Burst, Music, Eat, Kill];

    /// <summary>
    /// The kinds that are sound: made of notes by the browser of the player who wears them, so they have no colours and a style that names the recipe. Nothing
    /// about them is ever sent to a room or to another player.
    /// </summary>
    public static IReadOnlyList<string> Sound { get; } = [Music, Eat, Kill];

    /// <summary>The kinds only their owner sees or hears: they are never part of what a game server is told (<see cref="Worn"/>), and a bot has no use for them.</summary>
    public static IReadOnlyList<string> OwnerOnly { get; } = [Background, Music, Eat, Kill];

    public static bool IsSound(string? kind) => kind is not null && Sound.Contains(kind);

    /// <summary>
    /// The kinds other players see that are not the skin or the glow: a game server is told them as one list of ids
    /// (<see cref="Worn.Wears"/>), so a new kind needs nothing new on the way to the room.
    /// </summary>
    public static IReadOnlyList<string> Worn { get; } = [Eyes, Trail, Burst];

    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind);
}

/// <summary>How a cosmetic of a kind is drawn, when there is more than one way. Null is the plain way of the kind.</summary>
public static class CosmeticStyles
{
    /// <summary>A skin whose colours slide along the body.</summary>
    public const string Flow = "flow";

    /// <summary>A skin that fades from its first colour at the head to its last at the tail.</summary>
    public const string Gradient = "gradient";

    /// <summary>A background with lines in place of dots.</summary>
    public const string Lines = "lines";

    /// <summary>A background with small crosses in place of dots.</summary>
    public const string Cross = "cross";

    /// <summary>A background with a bare floor.</summary>
    public const string None = "none";

    /// <summary>One eye in the middle of the front of the head.</summary>
    public const string Cyclops = "cyclops";

    /// <summary>A bar across the front of the head.</summary>
    public const string Visor = "visor";

    /// <summary>The eat sounds the client has a recipe for, besides the game's own (which is no cosmetic and has no style).</summary>
    public static IReadOnlyList<string> EatSounds { get; } = ["crunch", "bubble", "coin", "chirp", "gulp", "bell"];

    /// <summary>The kill sounds the client has a recipe for, besides the game's own.</summary>
    public static IReadOnlyList<string> KillSounds { get; } = ["fanfare", "zap", "chord", "drums", "rise", "boom"];

    /// <summary>The music tracks the client has a recipe for. There is no default track: the game is quiet until one is worn.</summary>
    public static IReadOnlyList<string> MusicTracks { get; } = ["calm", "playful", "drive", "tense", "dark"];

    private static readonly Dictionary<string, string[]> ByKind = new(StringComparer.Ordinal)
    {
        [CosmeticKinds.Skin] = [Flow, Gradient],
        [CosmeticKinds.Background] = [Lines, Cross, None],
        [CosmeticKinds.Eyes] = [Cyclops, Visor],
        [CosmeticKinds.Music] = [.. MusicTracks],
        [CosmeticKinds.Eat] = [.. EatSounds],
        [CosmeticKinds.Kill] = [.. KillSounds],
    };

    /// <summary>The styles a kind has besides its plain one.</summary>
    public static IReadOnlyList<string> Of(string kind) => ByKind.GetValueOrDefault(kind) ?? [];

    public static IReadOnlyDictionary<string, string[]> All => ByKind;
}

/// <summary>
/// Something a player buys with coins and wears. It changes how something looks and nothing else. <see cref="Colors"/> are <c>#rrggbb</c>:
/// of a skin, the colours that repeat along the body, <see cref="Step"/> segments each; of a glow, the colours it flickers through; of a
/// background, the floor and its dots; of eyes, a trail or a burst, the colours they go through. <see cref="Names"/> are by language; the
/// site has the names of the built-in ones. <see cref="Style"/> is one of <see cref="CosmeticStyles"/> of the kind, null for the plain way.
/// One with <see cref="UnlockedBy"/> is not sold: an account that unlocked that achievement owns it. One with
/// <see cref="AvailableUntil"/> leaves the shop then (who owns it keeps it). A <see cref="Unique"/> one can be owned by one account only.
/// </summary>
public sealed record CosmeticItem(string Id, string Kind, int Price, IReadOnlyList<string> Colors, int Step = 1, bool Enabled = true,
    IReadOnlyDictionary<string, string>? Names = null, string? Style = null, string? UnlockedBy = null, DateTimeOffset? AvailableUntil = null,
    bool Unique = false)
{
    /// <summary>Whether it is in the shop at the moment given: switched on, and not past its time.</summary>
    public bool IsOnSale(DateTimeOffset now) => Enabled && (AvailableUntil is not { } until || now < until);

    /// <summary>Whether it is earned with an achievement and never bought.</summary>
    public bool IsLocked => UnlockedBy is not null;
}

/// <summary>The cosmetics the game starts with.</summary>
public static class Cosmetics
{
    public static IReadOnlyList<CosmeticItem> Defaults { get; } =
    [
        new("skin-crimson", CosmeticKinds.Skin, 100, ["#e5383b"]),
        new("skin-ocean", CosmeticKinds.Skin, 100, ["#3a86ff"]),
        new("skin-lime", CosmeticKinds.Skin, 100, ["#8ac926"]),
        new("skin-stripes", CosmeticKinds.Skin, 300, ["#f8f9fa", "#e63946"], 2),
        new("skin-rainbow", CosmeticKinds.Skin, 600, ["#ff595e", "#ff924c", "#ffca3a", "#8ac926", "#1982c4", "#9d4edd"]),
        new("skin-gold", CosmeticKinds.Skin, 1000, ["#ffd700", "#ffb700", "#fff3b0"]),
        new("glow-soft", CosmeticKinds.Glow, 300, ["#e8f1ff"]),
        new("glow-fire", CosmeticKinds.Glow, 600, ["#ff7b00", "#ffd23f", "#e5383b"]),
        new("glow-super", CosmeticKinds.Glow, 1200, ["#ffe94d", "#fff7b0", "#ffd000", "#ffffff"]),
        new("bg-midnight", CosmeticKinds.Background, 200, ["#0b1026", "#1c2550"]),
        new("bg-forest", CosmeticKinds.Background, 200, ["#0f1f17", "#1f3d2b"]),
        new("bg-synthwave", CosmeticKinds.Background, 500, ["#1a0b2e", "#5a189a"]),
        new("skin-aurora", CosmeticKinds.Skin, 800, ["#70e000", "#38b000", "#00b4d8", "#9d4edd"], 2, Style: CosmeticStyles.Flow),
        new("skin-sunset", CosmeticKinds.Skin, 800, ["#ffd60a", "#ff7b00", "#e5383b"], Style: CosmeticStyles.Gradient),
        new("bg-blueprint", CosmeticKinds.Background, 400, ["#0a1a33", "#1d3f73"], Style: CosmeticStyles.Lines),
        new("bg-crosses", CosmeticKinds.Background, 300, ["#141418", "#2c2c36"], Style: CosmeticStyles.Cross),
        new("bg-void", CosmeticKinds.Background, 300, ["#0b0b10", "#0b0b10"], Style: CosmeticStyles.None),
        new("eyes-ember", CosmeticKinds.Eyes, 300, ["#ff4d4d", "#ffb703"]),
        new("eyes-cyclops", CosmeticKinds.Eyes, 250, ["#ffffff"], Style: CosmeticStyles.Cyclops),
        new("eyes-visor", CosmeticKinds.Eyes, 400, ["#7fe9ff"], Style: CosmeticStyles.Visor),
        new("trail-comet", CosmeticKinds.Trail, 400, ["#e8f1ff"]),
        new("trail-fire", CosmeticKinds.Trail, 700, ["#ffd23f", "#ff7b00", "#e5383b"]),
        new("burst-sparks", CosmeticKinds.Burst, 400, ["#ffe94d", "#ffffff"]),
        new("burst-confetti", CosmeticKinds.Burst, 500, ["#ff595e", "#ffca3a", "#8ac926", "#1982c4", "#9d4edd"]),
        new("skin-slayer", CosmeticKinds.Skin, 0, ["#ff4d4d", "#ffb3b3"], 3, UnlockedBy: "slayer"),
        new("glow-champion", CosmeticKinds.Glow, 0, ["#ffd700", "#ffffff"], UnlockedBy: "champion"),
        new("trail-afterburner", CosmeticKinds.Trail, 0, ["#7fe9ff", "#3a86ff"], UnlockedBy: "speed-demon"),
        new("eyes-dead-eye", CosmeticKinds.Eyes, 0, ["#ff2d55"], Style: CosmeticStyles.Cyclops, UnlockedBy: "sharpshooter"),
        // Sound (docs/SOUND.md): no colours, the style names the recipe of notes the client plays. Heard by the player who wears it alone.
        new("eat-bubble", CosmeticKinds.Eat, 50, [], Style: "bubble"),
        new("eat-crunch", CosmeticKinds.Eat, 120, [], Style: "crunch"),
        new("eat-coin", CosmeticKinds.Eat, 150, [], Style: "coin"),
        new("eat-chirp", CosmeticKinds.Eat, 150, [], Style: "chirp"),
        new("eat-gulp", CosmeticKinds.Eat, 200, [], Style: "gulp"),
        new("eat-bell", CosmeticKinds.Eat, 250, [], Style: "bell"),
        new("kill-zap", CosmeticKinds.Kill, 80, [], Style: "zap"),
        new("kill-rise", CosmeticKinds.Kill, 200, [], Style: "rise"),
        new("kill-drums", CosmeticKinds.Kill, 250, [], Style: "drums"),
        new("kill-fanfare", CosmeticKinds.Kill, 300, [], Style: "fanfare"),
        new("kill-chord", CosmeticKinds.Kill, 350, [], Style: "chord"),
        new("kill-boom", CosmeticKinds.Kill, 400, [], Style: "boom"),
        new("music-calm", CosmeticKinds.Music, 500, [], Style: "calm"),
        new("music-playful", CosmeticKinds.Music, 600, [], Style: "playful"),
        new("music-drive", CosmeticKinds.Music, 700, [], Style: "drive"),
        new("music-tense", CosmeticKinds.Music, 700, [], Style: "tense"),
        new("music-dark", CosmeticKinds.Music, 800, [], Style: "dark"),
    ];
}

/// <summary>What can go wrong with a cosmetic, as the codes of the api.</summary>
public static class CosmeticErrors
{
    public const string InvalidId = "invalidId";
    public const string InvalidKind = "invalidKind";
    public const string InvalidPrice = "invalidPrice";
    public const string InvalidColors = "invalidColors";
    public const string InvalidStep = "invalidStep";
    public const string InvalidText = "invalidText";
    public const string InvalidStyle = "invalidStyle";
    public const string InvalidUnlock = "invalidUnlock";
    /// <summary>It is earned with an achievement and cannot be bought.</summary>
    public const string Locked = "locked";
    /// <summary>There was one copy and another account has it.</summary>
    public const string SoldOut = "soldOut";
    public const string ReadOnly = "readOnly";
    public const string InUse = "inUse";
    public const string NotFound = "notFound";
    public const string AlreadyOwned = "alreadyOwned";
    public const string NotEnoughCoins = "notEnoughCoins";
    public const string NotOwned = "notOwned";
}

/// <summary>What makes a cosmetic acceptable. The admin api refuses anything else, and says which part.</summary>
public static partial class CosmeticRules
{
    public const int MaxPrice = 1_000_000;
    public const int MaxColors = 8;
    public const int MaxStep = 20;
    public const int MaxName = 40;
    public const int MaxUnlock = 64;

    /// <summary>
    /// A skin or a glow darker than this could not be told from a floor; a background lighter than this would hide a dark snake. So no
    /// cosmetic makes anything harder to see than the game does without it.
    /// </summary>
    public const double SeenFrom = 0.25;

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex Slug();

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex Hex();

    /// <summary>The <see cref="CosmeticErrors"/> code of the first thing wrong, or null.</summary>
    public static string? Validate(CosmeticItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Id is not { Length: >= 2 and <= 40 } || !Slug().IsMatch(item.Id)) return CosmeticErrors.InvalidId;
        if (!CosmeticKinds.IsKnown(item.Kind)) return CosmeticErrors.InvalidKind;
        if (item.Price is < 0 or > MaxPrice) return CosmeticErrors.InvalidPrice;
        if (!ColorsAreValid(item)) return CosmeticErrors.InvalidColors;
        if (item.Step is < 1 or > MaxStep) return CosmeticErrors.InvalidStep;
        if (item.Style is not null && !CosmeticStyles.Of(item.Kind).Contains(item.Style)) return CosmeticErrors.InvalidStyle;
        // A sound has no look: its style is the recipe of notes, and without one it would be a cosmetic that does nothing.
        if (CosmeticKinds.IsSound(item.Kind) && item.Style is null) return CosmeticErrors.InvalidStyle;
        if (item.UnlockedBy is not null && (item.UnlockedBy.Length > MaxUnlock || !Slug().IsMatch(item.UnlockedBy))) return CosmeticErrors.InvalidUnlock;
        return item.Names is null || item.Names.All(name => NameIsValid(name.Key, name.Value)) ? null : CosmeticErrors.InvalidText;
    }

    private static bool ColorsAreValid(CosmeticItem item)
    {
        // A sound has no colours at all.
        if (CosmeticKinds.IsSound(item.Kind)) return item.Colors is { Count: 0 };
        if (item.Colors is not { Count: >= 1 and <= MaxColors } colors || colors.Any(color => color is null || !Hex().IsMatch(color))) return false;
        return item.Kind == CosmeticKinds.Background
            ? colors.Count == 2 && colors.All(color => Luminance(color) <= SeenFrom)
            : colors.All(color => Luminance(color) >= SeenFrom);
    }

    private static bool NameIsValid(string locale, string? name)
        => AchievementRules.Locales.Contains(locale) && !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxName;

    /// <summary>How light a <c>#rrggbb</c> colour is, 0 to 1 (the same weights as the renderer of the site).</summary>
    public static double Luminance(string color)
    {
        int Channel(int at) => int.Parse(color.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5)) / 255;
    }
}

/// <summary>
/// How many coins playing gives (docs/COSMETICS.md), by the numbers of <see cref="CoinOptions"/> (the settings group <c>coins</c> of the gameplay config;
/// the defaults when none is given).
/// </summary>
public static class CoinRules
{
    private static readonly CoinOptions Defaults = new();

    /// <summary>
    /// The offer of a UTC day: one of the cosmetics that are sold for a price, the next one of the shop each day, so it needs no storage
    /// and every manager agrees. Null when nothing is sold.
    /// </summary>
    public static CosmeticItem? OfferOf(IReadOnlyList<CosmeticItem> shop, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(shop);
        // Never one that is only in the shop for a while: those are the drops and the unique ones, which have their own draw.
        var sold = shop.Where(item => item is { Enabled: true, IsLocked: false, Price: > 0, AvailableUntil: null, Unique: false }).ToList();
        return sold.Count == 0 ? null : sold[day.DayNumber % sold.Count];
    }

    /// <summary>A price with <paramref name="percent"/> off, rounded down, never under 1.</summary>
    public static int Discounted(int price, int percent) => percent <= 0 ? price : Math.Max(1, (int)((long)price * (100 - Math.Min(percent, 100)) / 100));

    /// <summary>The counters that are feats of an event: each one counted gives <see cref="CoinOptions.PerFeat"/>.</summary>
    public static IReadOnlyList<string> Feats { get; } = [StatKeys.Bounties, StatKeys.MazePrizes, StatKeys.ZonesSurvived, StatKeys.BossKills];

    /// <summary>
    /// The coins of one life, from what a game server reported of it: a mix of how big it got, what it killed and ate, the feats of
    /// events and how long it lasted. A life that did nothing gives nothing.
    /// </summary>
    public static int ForLife(IReadOnlyDictionary<string, long>? counters, IReadOnlyDictionary<string, long>? maxima, CoinOptions? rules = null)
    {
        rules ??= Defaults;
        static long Of(IReadOnlyDictionary<string, long>? values, string key) => Math.Max(0, values?.GetValueOrDefault(key) ?? 0);
        var coins = Of(maxima, StatKeys.BestScore) / Math.Max(1, rules.ScorePerCoin)
                    + Of(counters, StatKeys.Kills) * rules.PerKill
                    + Feats.Sum(feat => Of(counters, feat)) * rules.PerFeat
                    + Of(counters, StatKeys.Foods) / Math.Max(1, rules.FoodsPerCoin)
                    + Of(counters, StatKeys.PlaySeconds) / Math.Max(1, rules.SecondsPerCoin);
        return (int)Math.Min(rules.MaxPerLife, coins);
    }
}

/// <summary>
/// What an account has: its coins, the cosmetics it bought, the one it wears of each kind, the day it last got the daily coins, and the coins rule mechanics
/// paid it on the UTC day <see cref="RuleCoinsOn"/> (<see cref="RulePayouts"/>).
/// </summary>
public sealed record Wallet(long Coins, IReadOnlySet<string> Owned, IReadOnlyDictionary<string, string> Equipped, DateOnly? LastDailyOn = null,
    DateOnly? RuleCoinsOn = null, long RuleCoinsToday = 0)
{
    public static Wallet Empty { get; } = new(0, new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal));

    public Wallet WithOwned(string id) => this with { Owned = new HashSet<string>(Owned, StringComparer.Ordinal) { id } };

    /// <summary>Wearing <paramref name="id"/> as the one of its kind; null wears none.</summary>
    public Wallet WithEquipped(string kind, string? id)
    {
        var equipped = new Dictionary<string, string>(Equipped, StringComparer.Ordinal);
        if (id is null) equipped.Remove(kind);
        else equipped[kind] = id;
        return this with { Equipped = equipped };
    }
}

/// <summary>Where wallets are kept: the database, or memory when there is none.</summary>
public interface IWalletStore
{
    /// <summary>The wallet of the account; <see cref="Wallet.Empty"/> when it never had one.</summary>
    Wallet Get(Guid accountId);

    /// <summary>
    /// Changes the wallet in one atomic step: <paramref name="change"/> is given what is kept and answers what to keep, or null to leave it
    /// as it is. It may be asked more than once (when two changes of one wallet meet), so it must only read what it is given. Answers the
    /// wallet as it now is. Throws when it cannot be saved, and then nothing changed.
    /// </summary>
    Wallet Change(Guid accountId, Func<Wallet, Wallet?> change);

    /// <summary>Whether any account owns the cosmetic.</summary>
    bool IsOwned(string cosmeticId);

    /// <summary>
    /// Takes the only copy of a cosmetic for the account, in one atomic step: true when the account now has the claim (also when it
    /// already had it), false when another account has it. Two accounts that ask at once: one gets true.
    /// </summary>
    bool Claim(string cosmeticId, Guid accountId);

    /// <summary>Gives the claim back, when the account has it: for a purchase that did not go through.</summary>
    void Release(string cosmeticId, Guid accountId);

    /// <summary>Whether any account has the claim on the cosmetic.</summary>
    bool IsClaimed(string cosmeticId);

    /// <summary>What rule mechanics paid on the UTC day, over every account; <paramref name="cap"/> is the cap of a day, for those that reached it.</summary>
    RulePaidCount RuleCoinsPaidOn(DateOnly day, long cap);
}

/// <summary>Wallets in memory, gone at restart: what a manager without a database has.</summary>
public sealed class MemoryWalletStore : IWalletStore
{
    private readonly Dictionary<Guid, Wallet> _wallets = [];
    private readonly Dictionary<string, Guid> _claims = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    public bool Claim(string cosmeticId, Guid accountId)
    {
        lock (_lock)
        {
            if (_claims.TryGetValue(cosmeticId, out var holder)) return holder == accountId;
            _claims[cosmeticId] = accountId;
            return true;
        }
    }

    public void Release(string cosmeticId, Guid accountId)
    {
        lock (_lock)
            if (_claims.TryGetValue(cosmeticId, out var holder) && holder == accountId) _claims.Remove(cosmeticId);
    }

    public bool IsClaimed(string cosmeticId)
    {
        lock (_lock) return _claims.ContainsKey(cosmeticId);
    }

    public Wallet Get(Guid accountId)
    {
        lock (_lock) return _wallets.GetValueOrDefault(accountId, Wallet.Empty);
    }

    public Wallet Change(Guid accountId, Func<Wallet, Wallet?> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            var kept = _wallets.GetValueOrDefault(accountId, Wallet.Empty);
            return _wallets[accountId] = change(kept) ?? kept;
        }
    }

    public bool IsOwned(string cosmeticId)
    {
        lock (_lock) return _wallets.Values.Any(wallet => wallet.Owned.Contains(cosmeticId));
    }

    public RulePaidCount RuleCoinsPaidOn(DateOnly day, long cap)
    {
        lock (_lock)
        {
            var paid = _wallets.Values.Where(wallet => wallet.RuleCoinsOn == day && wallet.RuleCoinsToday > 0).Select(wallet => wallet.RuleCoinsToday).ToList();
            return new RulePaidCount(paid.Count, paid.Sum(), paid.Count(today => today >= cap));
        }
    }
}

public enum CosmeticChange
{
    Saved,
    Deleted,
    NotFound,
    /// <summary>Somebody owns it, so it cannot be deleted (it can be switched off).</summary>
    InUse,
    /// <summary>The catalogue is the code, and the code cannot be changed from here.</summary>
    ReadOnly,
}

/// <summary>Where the cosmetics of the game are kept: the database (changeable from the admin page), or the code when there is no database.</summary>
public interface ICosmeticCatalog
{
    bool IsWritable { get; }

    /// <summary>Every cosmetic, switched off ones too, in the order of the shop.</summary>
    IReadOnlyList<CosmeticItem> All();

    /// <summary>Adds the cosmetic, or changes the one with that id (it keeps its place). The item must have passed <see cref="CosmeticRules"/>.</summary>
    CosmeticChange Save(CosmeticItem item);

    CosmeticChange Delete(string id);
}

/// <summary>The cosmetics of the code, with no way to change them.</summary>
public sealed class CodeCosmeticCatalog : ICosmeticCatalog
{
    public bool IsWritable => false;

    public IReadOnlyList<CosmeticItem> All() => Cosmetics.Defaults;

    public CosmeticChange Save(CosmeticItem item) => CosmeticChange.ReadOnly;

    public CosmeticChange Delete(string id) => CosmeticChange.ReadOnly;
}

/// <summary>The coins a report gave and what the account now has.</summary>
/// <param name="Life">What the life gave by what it did.</param>
/// <param name="Achievements">What the achievements it unlocked gave.</param>
/// <param name="Daily">The coins of the first life of the day, 0 when it was not that.</param>
/// <param name="Rules">What rule mechanics gave in the life, within their caps (<see cref="RulePayouts"/>).</param>
public sealed record CoinsEarned(long Earned, long Balance, long Life = 0, long Achievements = 0, long Daily = 0, long Rules = 0);

/// <summary>
/// What other players see an account wear: the ids of its skin and its glow, and in <see cref="Wears"/> the ids of what it wears of the
/// other kinds (<see cref="CosmeticKinds.Worn"/>), separated by commas. Null for none.
/// </summary>
public sealed record Worn(string? Skin, string? Glow, string? Wears = null)
{
    public static Worn Nothing { get; } = new(null, null);
}

/// <summary>The offer of the day: the cosmetic, and its price on any other day.</summary>
public sealed record CosmeticOffer(string Id, int Was);

/// <summary>
/// Coins and cosmetics (docs/COSMETICS.md): gives the coins of a life, sells the cosmetics of the catalogue and keeps what each account
/// wears. Expected failures are results with a <see cref="CosmeticErrors"/> code. Only the stores throw (when they cannot save).
/// </summary>
public sealed class CosmeticsService
{
    /// <summary>How often a bot snake that just earned coins buys something.</summary>
    public const double BotBuysChance = 0.5;

    private readonly IWalletStore _wallets;
    private readonly ICosmeticCatalog _catalog;
    private readonly TimeProvider _time;
    private readonly Func<double> _random;
    private readonly IStatsStore? _stats;
    private readonly AccountSettings _settings;

    /// <param name="random">A number from 0 to below 1, for what a bot snake does with its coins; the shared random generator when left out.</param>
    /// <param name="stats">Where the achievements of an account are read, for the cosmetics they give; left out, none is ever given.</param>
    /// <param name="settings">Where the coins a life gives and how much cheaper the offer of the day is (0: no offer) are read, at each call; the defaults when left out.</param>
    public CosmeticsService(IWalletStore wallets, ICosmeticCatalog catalog, TimeProvider time, Func<double>? random = null, IStatsStore? stats = null,
        AccountSettings? settings = null)
    {
        _stats = stats;
        _settings = settings ?? AccountSettings.Defaults;
        ArgumentNullException.ThrowIfNull(wallets);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(time);
        _wallets = wallets;
        _catalog = catalog;
        _time = time;
        _random = random ?? Random.Shared.NextDouble;
    }

    public ICosmeticCatalog Catalog => _catalog;

    private DateOnly Today => DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);

    /// <summary>What is in the shop now, in its order, each at the price of today: the offer of the day is cheaper.</summary>
    public IReadOnlyList<CosmeticItem> Shop()
    {
        var shop = OnSale();
        var percent = OfferPercent;
        if (percent > 0 && CoinRules.OfferOf(shop, Today) is { } offer)
            shop[shop.IndexOf(offer)] = offer with { Price = CoinRules.Discounted(offer.Price, percent) };
        return shop.AsReadOnly();
    }

    /// <summary>The offer of today; null when there is none.</summary>
    public CosmeticOffer? Offer()
        => OfferPercent > 0 && CoinRules.OfferOf(OnSale(), Today) is { } offer
            ? new CosmeticOffer(offer.Id, offer.Price)
            : null;

    /// <summary>How much cheaper the offer of the day is now, 0 to 100.</summary>
    private int OfferPercent => Math.Clamp(_settings.Coins.OfferPercent, 0, 100);

    private List<CosmeticItem> OnSale()
    {
        var now = _time.GetUtcNow();
        return _catalog.All().Where(item => item.IsOnSale(now)).ToList();
    }

    /// <summary>The most cosmetics looked up by id in one go.</summary>
    public const int MaxLookedUp = 50;

    /// <summary>
    /// The cosmetics of the ids given, whether they are in the shop or not: a snake may wear one that left it, and a client must still
    /// be able to draw it. An id nobody knows is left out.
    /// </summary>
    public IReadOnlyList<CosmeticItem> Find(IEnumerable<string>? ids)
    {
        var wanted = (ids ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).Take(MaxLookedUp).ToHashSet(StringComparer.Ordinal);
        return wanted.Count == 0 ? [] : _catalog.All().Where(item => wanted.Contains(item.Id)).ToList().AsReadOnly();
    }

    /// <summary>The ids of the cosmetics in the shop whose only copy an account already has.</summary>
    public IReadOnlySet<string> SoldOut()
        => OnSale().Where(item => item.Unique && _wallets.IsClaimed(item.Id)).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>The wallet of the account, with what its achievements give already in it.</summary>
    public Wallet WalletOf(Guid accountId) => WithWhatWasEarned(accountId, _wallets.Get(accountId));

    /// <summary>
    /// A cosmetic that an achievement gives is owned by who unlocked it: put in the wallet the first time it is looked at after that, so
    /// one unlocked before the cosmetic existed counts too.
    /// </summary>
    private Wallet WithWhatWasEarned(Guid accountId, Wallet wallet)
    {
        if (_stats is null) return wallet;
        var locked = _catalog.All().Where(item => item is { Enabled: true, IsLocked: true } && !wallet.Owned.Contains(item.Id)).ToList();
        if (locked.Count == 0) return wallet;
        var unlocked = _stats.Get(accountId).Unlocked;
        var earned = locked.Where(item => unlocked.ContainsKey(item.UnlockedBy!)).Select(item => item.Id).ToList();
        return earned.Count == 0 ? wallet : _wallets.Change(accountId, kept => earned.Aggregate(kept, (now, id) => now.WithOwned(id)));
    }

    /// <summary>What other players see the account wear.</summary>
    public Worn WornBy(Guid accountId)
    {
        var equipped = _wallets.Get(accountId).Equipped;
        var wears = CosmeticKinds.Worn.Select(kind => equipped.GetValueOrDefault(kind)).Where(id => id is not null).ToList();
        return new Worn(equipped.GetValueOrDefault(CosmeticKinds.Skin), equipped.GetValueOrDefault(CosmeticKinds.Glow),
            wears.Count == 0 ? null : string.Join(',', wears));
    }

    /// <summary>
    /// Gives the account the coins of a life that was just counted: those of the life, of the achievements it unlocked, of the first life of the day that
    /// earned coins by what it did, and those rule mechanics gave in it (<paramref name="ruleCoins"/>, held to their caps by <see cref="RulePayouts"/>; they do
    /// not use the day up). Call it once per report applied. A bot snake then spends like a player would (<see cref="BotBuysChance"/>).
    /// </summary>
    public CoinsEarned Earn(Account account, IReadOnlyDictionary<string, long>? counters, IReadOnlyDictionary<string, long>? maxima, int unlocked, long ruleCoins = 0)
    {
        ArgumentNullException.ThrowIfNull(account);
        var today = Today;
        var rules = _settings.Coins;
        long life = CoinRules.ForLife(counters, maxima, rules);
        long achievements = (long)Math.Max(0, unlocked) * rules.PerAchievement;
        long daily = 0;
        long ofRules = 0;
        var wallet = _wallets.Change(account.Id, kept =>
        {
            // The coins of the day are for a life that did something: until one does, the day is not used up.
            daily = life > 0 && kept.LastDailyOn != today ? rules.Daily : 0;
            var payout = RulePayouts.Pay(ruleCoins, RuleMechanicLimits.MaxCoinsPerLife, RuleMechanicLimits.MaxCoinsPerAccountDay, kept.RuleCoinsOn, kept.RuleCoinsToday, today);
            ofRules = payout.Paid;
            var changed = kept with { Coins = kept.Coins + life + achievements + daily + ofRules, LastDailyOn = daily > 0 ? today : kept.LastDailyOn };
            return ofRules > 0 ? changed with { RuleCoinsOn = payout.Day, RuleCoinsToday = payout.PaidThatDay } : changed;
        });
        var earned = life + achievements + daily + ofRules;
        wallet = WithWhatWasEarned(account.Id, wallet);
        if (account.IsBot && earned > 0) wallet = SpendAsABot(account.Id, wallet);
        return new CoinsEarned(earned, wallet.Coins, life, achievements, daily, ofRules);
    }

    /// <summary>What rule mechanics paid in coins today (UTC), over every account (docs/RULE_MECHANICS.md).</summary>
    public RulePaidCount RuleCoinsPaidToday() => _wallets.RuleCoinsPaidOn(Today, RuleMechanicLimits.MaxCoinsPerAccountDay);

    /// <summary>A bot wears what it buys: anything others see. It has no use for what only its owner sees or hears (a background, music, sounds).</summary>
    private Wallet SpendAsABot(Guid accountId, Wallet wallet)
    {
        if (_random() >= BotBuysChance) return wallet;
        // Never the only copy of something: that is for a person to have.
        var wanted = Shop().Where(item => !CosmeticKinds.OwnerOnly.Contains(item.Kind) && !item.IsLocked && !item.Unique && item.Price <= wallet.Coins && !wallet.Owned.Contains(item.Id)).ToList();
        if (wanted.Count == 0) return wallet;
        var pick = wanted[Math.Min(wanted.Count - 1, (int)(_random() * wanted.Count))];
        return Buy(accountId, pick.Id).Succeeded ? Equip(accountId, pick.Kind, pick.Id).Value ?? wallet : wallet;
    }

    /// <summary>
    /// Buys the cosmetic for its price of today. Fails with <see cref="CosmeticErrors.NotFound"/> (not in the shop),
    /// <see cref="CosmeticErrors.Locked"/> (an achievement gives it), <see cref="CosmeticErrors.AlreadyOwned"/> or
    /// <see cref="CosmeticErrors.NotEnoughCoins"/>, or <see cref="CosmeticErrors.SoldOut"/> (its only copy is another account's), and then
    /// nothing changed.
    /// </summary>
    public AccountResult<Wallet> Buy(Guid accountId, string? cosmeticId)
    {
        var item = Shop().FirstOrDefault(entry => entry.Id == cosmeticId);
        if (item is null) return AccountResult<Wallet>.Failure(CosmeticErrors.NotFound);
        if (item.IsLocked) return AccountResult<Wallet>.Failure(CosmeticErrors.Locked);
        if (!item.Unique) return Pay(accountId, item);

        // The only copy: looked at first without taking it, so an account that cannot pay never holds it even for a moment; then taken,
        // which only one account can; then paid for, and given back if the coins went elsewhere in between.
        var before = _wallets.Get(accountId);
        if (before.Owned.Contains(item.Id)) return AccountResult<Wallet>.Failure(CosmeticErrors.AlreadyOwned);
        if (before.Coins < item.Price) return AccountResult<Wallet>.Failure(CosmeticErrors.NotEnoughCoins);
        if (!_wallets.Claim(item.Id, accountId)) return AccountResult<Wallet>.Failure(CosmeticErrors.SoldOut);
        try
        {
            var paid = Pay(accountId, item);
            if (!paid.Succeeded) _wallets.Release(item.Id, accountId);
            return paid;
        }
        catch
        {
            _wallets.Release(item.Id, accountId);
            throw;
        }
    }

    private AccountResult<Wallet> Pay(Guid accountId, CosmeticItem item)
    {
        string? refused = null;
        var wallet = _wallets.Change(accountId, kept =>
        {
            refused = kept.Owned.Contains(item.Id) ? CosmeticErrors.AlreadyOwned : kept.Coins < item.Price ? CosmeticErrors.NotEnoughCoins : null;
            return refused is null ? (kept with { Coins = kept.Coins - item.Price }).WithOwned(item.Id) : null;
        });
        return refused is null ? AccountResult<Wallet>.Success(wallet) : AccountResult<Wallet>.Failure(refused);
    }

    /// <summary>
    /// Wears the cosmetic as the one of its kind, or none of that kind when <paramref name="cosmeticId"/> is null. Fails with
    /// <see cref="CosmeticErrors.InvalidKind"/>, or <see cref="CosmeticErrors.NotOwned"/> for one the account does not own or of another kind.
    /// One that was switched off after it was bought can still be worn.
    /// </summary>
    public AccountResult<Wallet> Equip(Guid accountId, string? kind, string? cosmeticId)
    {
        if (!CosmeticKinds.IsKnown(kind)) return AccountResult<Wallet>.Failure(CosmeticErrors.InvalidKind);
        if (cosmeticId is not null && _catalog.All().FirstOrDefault(entry => entry.Id == cosmeticId)?.Kind != kind)
            return AccountResult<Wallet>.Failure(CosmeticErrors.NotOwned);
        var owned = true;
        var wallet = _wallets.Change(accountId, kept =>
        {
            owned = cosmeticId is null || kept.Owned.Contains(cosmeticId);
            return owned ? kept.WithEquipped(kind!, cosmeticId) : null;
        });
        return owned ? AccountResult<Wallet>.Success(wallet) : AccountResult<Wallet>.Failure(CosmeticErrors.NotOwned);
    }
}
