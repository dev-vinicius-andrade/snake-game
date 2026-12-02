using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Domain.Game.Stats;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Keeping;

/// <summary>What a snake did in its life, as the HUD tallies it, kept with the life (<see cref="LifeTally"/>).</summary>
public sealed record KeptTally
{
    public int Kills { get; init; }
    public int Turrets { get; init; }
    public int Vaults { get; init; }
    public int Prizes { get; init; }
    public int Bounties { get; init; }
}

/// <summary>
/// A life in keeping (docs/GAME_DESIGN.md, 5c): everything that makes a snake what it is, and nothing about where it was. Kept: its mass, the foods it
/// ate (perk progress), the perks it was given and the tiers rewards lifted, its extra lives, the parts of a mass the boost trail and regeneration
/// still owe, its best mass, the tally of the HUD, the seconds it was alive and the stats of a signed-in snake. Not kept: where it was, its body,
/// the power-ups that were running and the cooldowns (they come back ready), the bounty mark. Made by the game server only; a client never holds
/// one. <see cref="Version"/> says how to read it: a kept life of a version this build does not know is dropped, never half applied.
/// </summary>
public sealed record KeptLife
{
    /// <summary>The version this build writes and reads.</summary>
    public const int CurrentVersion = 1;

    [JsonRequired]
    public int Version { get; init; } = CurrentVersion;
    public long Score { get; init; }
    public long PeakScore { get; init; }
    public int FoodsEaten { get; init; }
    public IReadOnlyList<string> GrantedPerks { get; init; } = [];
    public IReadOnlyDictionary<string, int> TierSurges { get; init; } = new Dictionary<string, int>();
    public int BonusLives { get; init; }
    public int LivesUsed { get; init; }
    public double BoostTrailOwed { get; init; }
    public double RegeneratedMass { get; init; }
    public double SecondsAlive { get; init; }
    public KeptTally Tally { get; init; } = new();

    /// <summary>What the life counted for the stats of its account; null for a guest.</summary>
    public LifeStatsState? Stats { get; init; }

    /// <summary>True when the player put it away on purpose (docs/GAME_DESIGN.md, 5d): coming back starts the wait before the next step away.</summary>
    public bool Paused { get; init; }

    /// <summary>When the snake last came back from stepping away, carried across a restart; null when it never stepped away.</summary>
    public DateTimeOffset? LastPauseReturn { get; init; }

    /// <summary>How many perks the snake had when it left, to tell its owner on the lobby. Only told, never given: the perks are worked out again.</summary>
    public int PerkCount { get; init; }

    /// <summary>How many perks the snake has with this life: the ones it was given and the ones it earned are worked out again when it is back.</summary>
    [JsonIgnore]
    public int GrantedCount => GrantedPerks.Count;
}

/// <summary>The kept life read back, or why it could not be.</summary>
public static class KeptLifeCodec
{
    /// <summary>The most a kept life may take, written: far more than a real one (a few hundred bytes), and what the manager stores at most.</summary>
    public const int MaxBytes = 8192;

    public const int MaxPerks = 64;
    public const int MaxPerkId = 64;
    public const long MaxScore = 1_000_000_000;
    public const int MaxFoods = 10_000_000;
    public const int MaxTierSurge = 100;
    public const int MaxLivesUsed = 10_000;
    public const double MaxSeconds = 10_000_000;
    public const int MaxTally = 1_000_000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.Strict };

    public static string Write(KeptLife life)
    {
        ArgumentNullException.ThrowIfNull(life);
        return JsonSerializer.Serialize(life, Json);
    }

    /// <summary>
    /// The kept life in <paramref name="text"/>, or null when it is not one this build can give back: too long, not JSON of the right shape, a
    /// version it does not know, or a number no life can have. Never part of one.
    /// </summary>
    public static KeptLife? TryRead(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxBytes) return null;
        KeptLife? life;
        try
        {
            life = JsonSerializer.Deserialize<KeptLife>(text, Json);
        }
        catch (JsonException)
        {
            return null;
        }
        return life is not null && IsPlausible(life) ? life : null;
    }

    public static bool IsPlausible(KeptLife life)
    {
        ArgumentNullException.ThrowIfNull(life);
        if (life.Version != KeptLife.CurrentVersion) return false;
        if (life.Score is < 0 or > MaxScore || life.PeakScore is < 0 or > MaxScore || life.FoodsEaten is < 0 or > MaxFoods) return false;
        if (life.BonusLives is < 0 or > PerkReward.MaxLives || life.LivesUsed is < 0 or > MaxLivesUsed) return false;
        if (life.PerkCount is < 0 or > MaxPerks) return false;
        if (!IsFraction(life.BoostTrailOwed) || !IsFraction(life.RegeneratedMass)) return false;
        if (!double.IsFinite(life.SecondsAlive) || life.SecondsAlive is < 0 or > MaxSeconds) return false;
        if (life.GrantedPerks is null || life.GrantedPerks.Count > MaxPerks || life.GrantedPerks.Any(id => !IsPerkId(id))) return false;
        if (life.TierSurges is null || life.TierSurges.Count > MaxPerks || life.TierSurges.Any(pair => !IsPerkId(pair.Key) || pair.Value is < 0 or > MaxTierSurge)) return false;
        if (life.Tally is not { } tally || new[] { tally.Kills, tally.Turrets, tally.Vaults, tally.Prizes, tally.Bounties }.Any(count => count is < 0 or > MaxTally)) return false;
        return life.Stats is null || life.Stats.IsPlausible();
    }

    private static bool IsFraction(double value) => double.IsFinite(value) && value is >= 0 and < 1;

    private static bool IsPerkId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= MaxPerkId && id.All(c => c >= 0x20 && c != 0x7f);
}

/// <summary>
/// Whose a kept life is, and where it may come back (docs/ROOMS.md, "A life in keeping"). Pure rules; the game server applies them.
/// </summary>
public static class KeptLifeRules
{
    /// <summary>The origin of a life from an open room: it comes back into any open room.</summary>
    public const string OpenOrigin = "open";

    private const string PrivatePrefix = "private:";
    private const string AccountPrefix = "a:";
    private const string DevicePrefix = "d:";

    /// <summary>The device key a browser makes and keeps: base64url, from 22 to 128 characters (a random 32 bytes is 43).</summary>
    public const int MinKeyLength = 22;
    public const int MaxKeyLength = 128;

    /// <summary>The longest an owner is written: <c>d:</c> and 64 hex digits.</summary>
    public const int MaxOwnerLength = 80;

    /// <summary>The longest an origin is written: <c>private:</c> and a guid.</summary>
    public const int MaxOriginLength = 64;

    /// <summary>
    /// Where a life of this room may come back, or null when a life of it is not kept: a survival run is not kept in this first version. A life of
    /// an open room comes back into any open room (they play by the same rules); one of a private room only into that same room, while it exists,
    /// since its host's rules (skills, bots, toggles) are its own.
    /// </summary>
    public static string? OriginOf(IRoom room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (room.GameplayOf().IsSurvival) return null;
        return room.IsPrivate ? PrivatePrefix + room.Guid.ToString("N") : OpenOrigin;
    }

    /// <summary>
    /// The hash a device key is kept as (SHA-256, lower-case hex), or null for a key of the wrong shape. The key itself is never kept or sent on.
    /// </summary>
    public static string? HashKey(string? key)
    {
        if (key is null || key.Length is < MinKeyLength or > MaxKeyLength || !key.All(IsBase64Url)) return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
    }

    /// <summary>The owner of a life: the account when the snake is signed in, otherwise its device (by the hash of its key); null with neither.</summary>
    public static string? OwnerOf(Guid? accountId, string? keyHash)
    {
        if (accountId is Guid account) return AccountPrefix + account.ToString("N");
        return string.IsNullOrEmpty(keyHash) ? null : DevicePrefix + keyHash;
    }

    /// <summary>Whether <paramref name="owner"/> is written as an owner is: <c>a:</c> and a guid, or <c>d:</c> and 64 hex digits.</summary>
    public static bool IsOwner(string? owner)
    {
        if (string.IsNullOrEmpty(owner) || owner.Length > MaxOwnerLength) return false;
        if (owner.StartsWith(AccountPrefix, StringComparison.Ordinal)) return Guid.TryParseExact(owner[AccountPrefix.Length..], "N", out _);
        return owner.StartsWith(DevicePrefix, StringComparison.Ordinal) && owner.Length == DevicePrefix.Length + 64 && owner[DevicePrefix.Length..].All(Uri.IsHexDigit)
               && owner[DevicePrefix.Length..].All(c => !char.IsUpper(c));
    }

    /// <summary>Whether <paramref name="origin"/> is written as an origin is: <see cref="OpenOrigin"/>, or <c>private:</c> and a guid.</summary>
    public static bool IsOrigin(string? origin)
        => origin == OpenOrigin || (origin is not null && origin.StartsWith(PrivatePrefix, StringComparison.Ordinal) && Guid.TryParseExact(origin[PrivatePrefix.Length..], "N", out _));

    private static bool IsBase64Url(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_';
}
