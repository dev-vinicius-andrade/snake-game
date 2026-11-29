using System.Globalization;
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

    public static IReadOnlyList<string> All { get; } = [Skin, Glow, Background];

    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind);
}

/// <summary>
/// Something a player buys with coins and wears. It changes how something looks and nothing else. <see cref="Colors"/> are <c>#rrggbb</c>:
/// of a skin, the colours that repeat along the body, <see cref="Step"/> segments each; of a glow, the colours it flickers through; of a
/// background, the floor and its dots. <see cref="Names"/> are by language; the site has the names of the built-in ones.
/// </summary>
public sealed record CosmeticItem(string Id, string Kind, int Price, IReadOnlyList<string> Colors, int Step = 1, bool Enabled = true,
    IReadOnlyDictionary<string, string>? Names = null);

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
        return item.Names is null || item.Names.All(name => NameIsValid(name.Key, name.Value)) ? null : CosmeticErrors.InvalidText;
    }

    private static bool ColorsAreValid(CosmeticItem item)
    {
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

/// <summary>How many coins playing gives (docs/COSMETICS.md).</summary>
public static class CoinRules
{
    /// <summary>The most one life gives, whatever happened in it.</summary>
    public const int MaxPerLife = 60;
    public const int ScorePerCoin = 10;
    public const int PerKill = 2;
    public const int PerFeat = 5;
    public const int PerAchievement = 25;

    /// <summary>For the first life reported in a UTC day.</summary>
    public const int Daily = 20;

    /// <summary>The counters that are feats of an event: each one counted gives <see cref="PerFeat"/>.</summary>
    public static IReadOnlyList<string> Feats { get; } = [StatKeys.Bounties, StatKeys.MazePrizes, StatKeys.ZonesSurvived, StatKeys.BossKills];

    /// <summary>The coins of one life, from what a game server reported of it.</summary>
    public static int ForLife(IReadOnlyDictionary<string, long>? counters, IReadOnlyDictionary<string, long>? maxima)
    {
        static long Of(IReadOnlyDictionary<string, long>? values, string key) => Math.Max(0, values?.GetValueOrDefault(key) ?? 0);
        var coins = Of(maxima, StatKeys.BestScore) / ScorePerCoin + Of(counters, StatKeys.Kills) * PerKill + Feats.Sum(feat => Of(counters, feat)) * PerFeat;
        return (int)Math.Min(MaxPerLife, coins);
    }
}

/// <summary>What an account has: its coins, the cosmetics it bought, the one it wears of each kind, and the day it last got the daily coins.</summary>
public sealed record Wallet(long Coins, IReadOnlySet<string> Owned, IReadOnlyDictionary<string, string> Equipped, DateOnly? LastDailyOn = null)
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
}

/// <summary>Wallets in memory, gone at restart: what a manager without a database has.</summary>
public sealed class MemoryWalletStore : IWalletStore
{
    private readonly Dictionary<Guid, Wallet> _wallets = [];
    private readonly object _lock = new();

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
public sealed record CoinsEarned(long Earned, long Balance);

/// <summary>What other players see an account wear: the ids of its skin and its glow, null for none.</summary>
public sealed record Worn(string? Skin, string? Glow)
{
    public static Worn Nothing { get; } = new(null, null);
}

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

    /// <param name="random">A number from 0 to below 1, for what a bot snake does with its coins; the shared random generator when left out.</param>
    public CosmeticsService(IWalletStore wallets, ICosmeticCatalog catalog, TimeProvider time, Func<double>? random = null)
    {
        ArgumentNullException.ThrowIfNull(wallets);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(time);
        _wallets = wallets;
        _catalog = catalog;
        _time = time;
        _random = random ?? Random.Shared.NextDouble;
    }

    public ICosmeticCatalog Catalog => _catalog;

    /// <summary>What can be bought now, in the order of the shop.</summary>
    public IReadOnlyList<CosmeticItem> Shop() => _catalog.All().Where(item => item.Enabled).ToList().AsReadOnly();

    public Wallet WalletOf(Guid accountId) => _wallets.Get(accountId);

    /// <summary>What other players see the account wear.</summary>
    public Worn WornBy(Guid accountId)
    {
        var equipped = _wallets.Get(accountId).Equipped;
        return new Worn(equipped.GetValueOrDefault(CosmeticKinds.Skin), equipped.GetValueOrDefault(CosmeticKinds.Glow));
    }

    /// <summary>
    /// Gives the account the coins of a life that was just counted: those of the life, of the achievements it unlocked, and of the first
    /// life of the day. Call it once per report applied. A bot snake then spends like a player would (<see cref="BotBuysChance"/>).
    /// </summary>
    public CoinsEarned Earn(Account account, IReadOnlyDictionary<string, long>? counters, IReadOnlyDictionary<string, long>? maxima, int unlocked)
    {
        ArgumentNullException.ThrowIfNull(account);
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var played = CoinRules.ForLife(counters, maxima) + Math.Max(0, unlocked) * CoinRules.PerAchievement;
        long earned = 0;
        var wallet = _wallets.Change(account.Id, kept =>
        {
            earned = played + (kept.LastDailyOn == today ? 0 : CoinRules.Daily);
            return kept with { Coins = kept.Coins + earned, LastDailyOn = today };
        });
        if (account.IsBot && earned > 0) wallet = SpendAsABot(account.Id, wallet);
        return new CoinsEarned(earned, wallet.Coins);
    }

    /// <summary>A bot wears what it buys: a skin or a glow, which is what others see. It has no use for a background.</summary>
    private Wallet SpendAsABot(Guid accountId, Wallet wallet)
    {
        if (_random() >= BotBuysChance) return wallet;
        var wanted = Shop().Where(item => item.Kind != CosmeticKinds.Background && item.Price <= wallet.Coins && !wallet.Owned.Contains(item.Id)).ToList();
        if (wanted.Count == 0) return wallet;
        var pick = wanted[Math.Min(wanted.Count - 1, (int)(_random() * wanted.Count))];
        return Buy(accountId, pick.Id).Succeeded ? Equip(accountId, pick.Kind, pick.Id).Value ?? wallet : wallet;
    }

    /// <summary>
    /// Buys the cosmetic for its price. Fails with <see cref="CosmeticErrors.NotFound"/> (not in the shop), <see cref="CosmeticErrors.AlreadyOwned"/>
    /// or <see cref="CosmeticErrors.NotEnoughCoins"/>, and then nothing changed.
    /// </summary>
    public AccountResult<Wallet> Buy(Guid accountId, string? cosmeticId)
    {
        var item = Shop().FirstOrDefault(entry => entry.Id == cosmeticId);
        if (item is null) return AccountResult<Wallet>.Failure(CosmeticErrors.NotFound);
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
