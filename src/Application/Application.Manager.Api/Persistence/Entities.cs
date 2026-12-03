namespace Application.Manager.Api.Persistence;

/// <summary>An account as a row. The username is kept as typed (<see cref="Username"/>) and lowered (<see cref="UsernameKey"/>), which is what must be unique with the tag.</summary>
public sealed class AccountRow
{
    public Guid Id { get; set; }

    public string Username { get; set; } = "";

    public string UsernameKey { get; set; } = "";

    public int Tag { get; set; }

    public string PhraseHash { get; set; } = "";

    public string? DisplayName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The account of a bot snake. Never told to a browser.</summary>
    public bool IsBot { get; set; }

    /// <summary>When the career of a bot ended; null for a person and for a bot still playing. Never told to a browser.</summary>
    public DateTimeOffset? BotRetiredAt { get; set; }

    public List<DeviceRow> Devices { get; set; } = [];

    public List<ExternalLoginRow> Logins { get; set; } = [];
}

/// <summary>A signed in browser. Only the hash of its token, which is unique over all accounts.</summary>
public sealed class DeviceRow
{
    public string Hash { get; set; } = "";

    public Guid AccountId { get; set; }

    public string? Label { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A linked social account: the provider (lower case) and the keyed hash of its id, which together belong to one account only.</summary>
public sealed class ExternalLoginRow
{
    public Guid AccountId { get; set; }

    public string Provider { get; set; } = "";

    public string IdHash { get; set; } = "";

    public DateTimeOffset LinkedAt { get; set; }
}

/// <summary>
/// One row per account that ever had a report. <see cref="Version"/> is bumped by every report and is a concurrency token, so two game servers
/// reporting for the same account at once cannot overwrite each other's numbers: the second one starts again from what the first saved.
/// </summary>
public sealed class StatsHeadRow
{
    public Guid AccountId { get; set; }

    public int Version { get; set; }
}

public enum StatKind
{
    Counter = 0,
    Maximum = 1,
}

/// <summary>A counter total or a highest maximum, by key.</summary>
public sealed class StatValueRow
{
    public Guid AccountId { get; set; }

    public StatKind Kind { get; set; }

    public string Key { get; set; } = "";

    public long Value { get; set; }
}

/// <summary>A report already applied. <see cref="Sequence"/> says which came last: only the newest 200 per account are kept.</summary>
public sealed class AppliedReportRow
{
    public Guid AccountId { get; set; }

    public Guid ReportId { get; set; }

    public long Sequence { get; set; }
}

/// <summary>
/// An achievement of the game: what unlocks it (a stat reaching a threshold) and its icon. The texts are in the client, by <see cref="Id"/>.
/// Made from the definitions in the code (<see cref="AchievementCatalog"/>), so the database can be read without knowing the code.
/// </summary>
public sealed class AchievementRow
{
    public string Id { get; set; } = "";

    public string Icon { get; set; } = "";

    public string Stat { get; set; } = "";

    public long Threshold { get; set; }

    /// <summary>Where it is in the list of the game.</summary>
    public int SortOrder { get; set; }

    /// <summary>Off: it cannot be unlocked and is not listed. Kept, because players may have unlocked it.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The tier an administrator gave it; null when none was given (then it is the one the game has for the id, or common).</summary>
    public string? Tier { get; set; }

    /// <summary>For the unique tier: held by the record holder, not by the first to get there.</summary>
    public bool Title { get; set; }
}

/// <summary>
/// What an achievement asks for beyond the one stat and threshold of its row (docs/ACHIEVEMENTS.md, Combined achievements): where the conditions are checked
/// (<see cref="Scope"/>) and the other conditions (<see cref="Also"/>, a JSON list of <c>{ "stat", "threshold" }</c>). Only an achievement that needs it has a row
/// here; every other one is one stat and one threshold, over all lives, as before. Its own table so that a database without it still reads every achievement.
/// </summary>
public sealed class AchievementConditionRow
{
    public string AchievementId { get; set; } = "";

    /// <summary>One of <see cref="Library.Commons.Game.Domain.Entities.AchievementScopes"/>.</summary>
    public string Scope { get; set; } = Library.Commons.Game.Domain.Entities.AchievementScopes.Lifetime;

    /// <summary>The conditions after the one in the achievement's row, as JSON; <c>[]</c> when there are none.</summary>
    public string Also { get; set; } = "[]";
}

/// <summary>The name and description of an achievement in one language (<c>en</c>, <c>pt</c>), as an administrator wrote them.</summary>
public sealed class AchievementTextRow
{
    public string AchievementId { get; set; } = "";

    public string Locale { get; set; } = "";

    public string Name { get; set; } = "";

    public string Description { get; set; } = "";
}

/// <summary>
/// A place on a score board (docs/ACHIEVEMENTS.md): the best score under one key in one period. The period is <c>all</c> or a UTC day
/// (<c>2026-11-29</c>); the key is <c>a:</c> and an account id, or <c>n:</c> and the lowered name of a snake without an account.
/// </summary>
public sealed class ScoreRow
{
    public string Period { get; set; } = "";

    public string Key { get; set; } = "";

    public string Name { get; set; } = "";

    public long Score { get; set; }

    public DateTimeOffset ReachedAt { get; set; }
}

/// <summary>The coins of an account (docs/COSMETICS.md). <see cref="Version"/> is bumped by every change and is a concurrency token, as for the stats.</summary>
public sealed class WalletRow
{
    public Guid AccountId { get; set; }

    public long Coins { get; set; }

    /// <summary>The UTC day the account last got the daily coins, as <c>2026-11-29</c>; null when it never did.</summary>
    public string? LastDailyOn { get; set; }

    /// <summary>The UTC day <see cref="RuleCoinsToday"/> is of, as <c>2026-12-03</c>; null when rule mechanics never paid the account (docs/RULE_MECHANICS.md).</summary>
    public string? RuleCoinsOn { get; set; }

    /// <summary>The coins rule mechanics paid the account on <see cref="RuleCoinsOn"/>: held to the cap of a day.</summary>
    public long RuleCoinsToday { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// The experience of an account (docs/PROGRESSION.md); its level follows from it. <see cref="Version"/> is bumped by every change and is
/// a concurrency token, as for the wallet.
/// </summary>
public sealed class ProgressRow
{
    public Guid AccountId { get; set; }

    public long Xp { get; set; }

    /// <summary>The UTC day the account last got the daily experience, as <c>2026-11-30</c>; null when it never did.</summary>
    public string? LastDailyOn { get; set; }

    /// <summary>The UTC day <see cref="RuleXpToday"/> is of; null when rule mechanics never paid the account (docs/RULE_MECHANICS.md).</summary>
    public string? RuleXpOn { get; set; }

    /// <summary>The experience rule mechanics paid the account on <see cref="RuleXpOn"/>: held to the cap of a day.</summary>
    public long RuleXpToday { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// The skills an account put its points in (docs/PROGRESSION.md), as <c>aim:2,range:1</c>. <see cref="Version"/> is bumped by every change and
/// is a concurrency token, so two points spent at once never spend one point twice.
/// </summary>
public sealed class SkillAllocationRow
{
    public Guid AccountId { get; set; }

    public string Ranks { get; set; } = "";

    public int Version { get; set; }
}

/// <summary>
/// The control preferences of an account (docs/ACCOUNTS.md): one small JSON document. <see cref="Steering"/> and <see cref="UpdatedAt"/> are copies of two of its
/// fields, so the summary counts without reading every document. <see cref="Version"/> is bumped by every change and is a concurrency token.
/// </summary>
public sealed class AccountPreferencesRow
{
    public Guid AccountId { get; set; }

    public string Document { get; set; } = "";

    public string Steering { get; set; } = "";

    /// <summary>When the player changed it, in milliseconds since 1970 (UTC), by the clock of the device.</summary>
    public long UpdatedAt { get; set; }

    public int Version { get; set; }
}

/// <summary>A cosmetic of the game: its kind, price and colours (<c>#rrggbb</c>, separated by commas). Changed from the admin page.</summary>
public sealed class CosmeticRow
{
    public string Id { get; set; } = "";

    public string Kind { get; set; } = "";

    public int Price { get; set; }

    public string Colors { get; set; } = "";

    public int Step { get; set; } = 1;

    /// <summary>Off: it is not in the shop. Kept, because players may own it.</summary>
    public bool Enabled { get; set; } = true;

    public int SortOrder { get; set; }

    /// <summary>How it is drawn, when its kind has more than one way; null for the plain one.</summary>
    public string? Style { get; set; }

    /// <summary>The achievement that gives it; null for one that is sold.</summary>
    public string? UnlockedBy { get; set; }

    /// <summary>When it leaves the shop; null for one that stays. Who owns it keeps it.</summary>
    public DateTimeOffset? AvailableUntil { get; set; }

    /// <summary>Only one account can own it (<see cref="CosmeticClaimRow"/>).</summary>
    public bool IsUnique { get; set; }
}

/// <summary>Which account has the only copy of a cosmetic. The cosmetic is the key, so the database lets one account have it.</summary>
public sealed class CosmeticClaimRow
{
    public string CosmeticId { get; set; } = "";

    public Guid AccountId { get; set; }

    public DateTimeOffset ClaimedAt { get; set; }
}

/// <summary>The name of a cosmetic in one language, as an administrator wrote it.</summary>
public sealed class CosmeticTextRow
{
    public string CosmeticId { get; set; } = "";

    public string Locale { get; set; } = "";

    public string Name { get; set; } = "";
}

public sealed class OwnedCosmeticRow
{
    public Guid AccountId { get; set; }

    public string CosmeticId { get; set; } = "";

    public DateTimeOffset BoughtAt { get; set; }
}

/// <summary>The cosmetic an account wears of one kind.</summary>
public sealed class EquippedCosmeticRow
{
    public Guid AccountId { get; set; }

    public string Kind { get; set; } = "";

    public string CosmeticId { get; set; } = "";
}

public sealed class UnlockedAchievementRow
{
    public Guid AccountId { get; set; }

    public string AchievementId { get; set; } = "";

    public DateTimeOffset UnlockedAt { get; set; }
}

/// <summary>A life in keeping (docs/DATABASE.md, <c>kept_lives</c>; docs/GAME_DESIGN.md, 5c). Kept a while after it ended, for the counts of the MCP tool.</summary>
public sealed class KeptLifeRow
{
    public Guid Id { get; set; }

    /// <summary><c>a:</c> and an account id, or <c>d:</c> and the hash of a device key: never the key.</summary>
    public string OwnerKey { get; set; } = "";

    /// <summary>Where it may come back: <c>open</c>, or <c>private:</c> and a room id.</summary>
    public string Origin { get; set; } = "";

    /// <summary><c>dropped</c>, <c>restart</c> or <c>paused</c>.</summary>
    public string Kind { get; set; } = "";

    /// <summary>The kept life as the game server wrote it (versioned JSON, at most 8 KiB).</summary>
    public string Document { get; set; } = "";

    public Guid? AccountId { get; set; }

    /// <summary>The report of the life for its account, applied only if the life never comes back.</summary>
    public string? AbandonReport { get; set; }

    public DateTimeOffset KeptAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>0 kept, 1 taken, 2 expired, 3 replaced, 4 discarded.</summary>
    public int Outcome { get; set; }

    public int Version { get; set; }
}
