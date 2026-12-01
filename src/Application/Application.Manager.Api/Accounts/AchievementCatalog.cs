using System.Text.RegularExpressions;
using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>What an administrator can get wrong when changing an achievement (docs/ACHIEVEMENTS.md), as the codes of the admin api.</summary>
public static class AchievementErrors
{
    public const string InvalidId = "invalidId";
    public const string InvalidIcon = "invalidIcon";
    public const string InvalidStat = "invalidStat";
    public const string InvalidThreshold = "invalidThreshold";
    public const string InvalidText = "invalidText";
    public const string InvalidTier = "invalidTier";
    public const string InvalidScope = "invalidScope";
    /// <summary>More than <see cref="AchievementDefinition.MaxConditions"/> conditions.</summary>
    public const string TooManyConditions = "tooManyConditions";
    /// <summary>The same stat in two conditions.</summary>
    public const string DuplicateStat = "duplicateStat";
    /// <summary>A one-life achievement names a stat that a life does not report for itself (<see cref="StatKeys.PerLife"/>).</summary>
    public const string NotPerLife = "notPerLife";
    /// <summary>A unique achievement is a record of one stat: it cannot be combined, nor be of one life.</summary>
    public const string CombinedUnique = "combinedUnique";
    /// <summary>The database has no table for the conditions yet (the migration AchievementConditions is not applied).</summary>
    public const string NeedsMigration = "needsMigration";
    public const string ReadOnly = "readOnly";
    public const string InUse = "inUse";
    public const string NotFound = "notFound";
}

/// <summary>The name and the line that says how to get an achievement, in one language.</summary>
public sealed record AchievementText(string Name, string Description);

/// <summary>
/// An achievement as the catalog keeps it: what unlocks it, whether it is on, and the texts an administrator gave it, by language. The built-in
/// achievements have no texts here: the site has them (and they are what is shown when none is given for a language).
/// </summary>
/// <param name="Tier">
/// The tier an administrator gave it (<see cref="AchievementTiers"/>); null when none was given, and then it is the one the game has
/// for that id, or common (<see cref="EffectiveTier"/>).
/// </param>
/// <param name="Title">For the unique tier: held by the record holder (see <see cref="AchievementDefinition"/>).</param>
/// <param name="Scope">One of <see cref="AchievementScopes"/>: where the conditions are checked.</param>
/// <param name="Also">The conditions after the first, which is <paramref name="Stat"/> at <paramref name="Threshold"/>; all must hold.</param>
public sealed record AchievementEntry(string Id, string Icon, string Stat, long Threshold, bool Enabled = true,
    IReadOnlyDictionary<string, AchievementText>? Texts = null, string? Tier = null, bool Title = false,
    string Scope = AchievementScopes.Lifetime, IReadOnlyList<AchievementCondition>? Also = null)
{
    /// <summary>Every condition, the first one first.</summary>
    public IReadOnlyList<AchievementCondition> Conditions => ToDefinition().Conditions;

    /// <summary>More than one thing is asked for, or it is asked of one single life: what the database holds apart from the row (<c>achievement_conditions</c>).</summary>
    public bool NeedsConditionsTable => Also is { Count: > 0 } || Scope != AchievementScopes.Lifetime;

    /// <summary>The tier it has: the one given, else the one of the game for its id, else common.</summary>
    public string EffectiveTier => Tier ?? Achievements.TierOf(Id) ?? AchievementTiers.Common;

    public bool IsUnique => EffectiveTier == AchievementTiers.Unique;

    public AchievementDefinition ToDefinition() => new(Id, Icon, Stat, Threshold, EffectiveTier, Title && IsUnique, Scope, Also);

    public static AchievementEntry From(AchievementDefinition definition)
        => new(definition.Id, definition.Icon, definition.Stat, definition.Threshold, Tier: definition.Tier, Title: definition.Title,
            Scope: definition.Scope, Also: definition.Also);
}

public enum AchievementChange
{
    Saved,
    Deleted,
    NotFound,
    /// <summary>Somebody has unlocked it, so it cannot be deleted (it can be switched off).</summary>
    InUse,
    /// <summary>The catalog is the code, and the code cannot be changed from here.</summary>
    ReadOnly,
    /// <summary>The achievement asks for several things, or for one life, and the database does not have the table for that yet (<see cref="AchievementErrors.NeedsMigration"/>).</summary>
    NeedsMigration,
}

/// <summary>Where the achievements of the game are kept: the database (changeable from the admin page), or the code when there is no database.</summary>
public interface IAchievementCatalog
{
    /// <summary>False when the achievements are the code's and nothing can be saved.</summary>
    bool IsWritable { get; }

    /// <summary>Every achievement, switched off ones too, in the order of the game.</summary>
    IReadOnlyList<AchievementEntry> All();

    /// <summary>Adds the achievement, or changes the one with that id (it keeps its place). The entry must have passed <see cref="AchievementRules"/>.</summary>
    AchievementChange Save(AchievementEntry entry);

    AchievementChange Delete(string id);
}

public static class AchievementCatalogExtensions
{
    /// <summary>What can be unlocked now: the ones that are on.</summary>
    public static IReadOnlyList<AchievementDefinition> Definitions(this IAchievementCatalog catalog)
        => catalog.All().Where(entry => entry.Enabled).Select(entry => entry.ToDefinition()).ToList().AsReadOnly();
}

/// <summary>What makes an achievement acceptable. The admin api refuses anything else, and says which part.</summary>
public static partial class AchievementRules
{
    public const int MaxThreshold = 1_000_000_000;
    public const int MaxName = 40;
    public const int MaxDescription = 200;

    /// <summary>The languages the site has texts for.</summary>
    public static IReadOnlyList<string> Locales { get; } = ["en", "pt"];

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex Slug();

    /// <summary>The same as <see cref="Validate"/> says, in plain words, for whoever shows it to a person (the admin api's <c>message</c>, the MCP tools).</summary>
    public static string Explain(string error) => error switch
    {
        AchievementErrors.InvalidId => "The id is lower case letters, digits and dashes, 2 to 40 long (big-eater).",
        AchievementErrors.InvalidIcon => "The icon is one the site can draw: game-icons:trophy, pixelarticons:trophy, ph:trophy-fill, or a Material Design icon such as mdi-trophy.",
        AchievementErrors.InvalidStat => "A condition names a stat the game does not keep.",
        AchievementErrors.InvalidThreshold => $"Every number asked for is from 1 to {MaxThreshold:N0}.",
        AchievementErrors.InvalidText => "A name needs words (up to 40 letters) and a description is up to 200 letters, in en or pt.",
        AchievementErrors.InvalidTier => "The tier is common, uncommon, rare, epic, legendary or unique; a title is only for a unique one on a maximum.",
        AchievementErrors.InvalidScope => "The scope is lifetime (the totals of the account) or oneLife (all in one single life).",
        AchievementErrors.TooManyConditions => $"An achievement asks for at most {AchievementDefinition.MaxConditions} things.",
        AchievementErrors.DuplicateStat => "Two conditions ask for the same stat: keep the higher one.",
        AchievementErrors.NotPerLife => "In one life, every condition needs a stat that one life reports for itself: not games or deaths.",
        AchievementErrors.CombinedUnique => "A unique achievement is a record of one stat over all lives: it cannot have several conditions nor be of one life.",
        AchievementErrors.NeedsMigration => "The database does not have the table for several conditions yet (the migration AchievementConditions): only an achievement with one condition over all lives can be saved for now.",
        AchievementErrors.ReadOnly => "The achievements are the game's own list here, with no database to change.",
        AchievementErrors.InUse => "Somebody has unlocked it, so it cannot be removed: switch it off instead.",
        AchievementErrors.NotFound => "There is no achievement with that id.",
        _ => error,
    };

    /// <summary>The <see cref="AchievementErrors"/> code of the first thing wrong, or null.</summary>
    public static string? Validate(AchievementEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Id is not { Length: >= 2 and <= 40 } || !Slug().IsMatch(entry.Id)) return AchievementErrors.InvalidId;
        if (entry.Icon is not { Length: > 0 and <= 128 } || !IconNames.IsValid(entry.Icon)) return AchievementErrors.InvalidIcon;
        if (!AchievementScopes.IsKnown(entry.Scope)) return AchievementErrors.InvalidScope;
        var conditions = entry.Conditions;
        if (conditions.Count > AchievementDefinition.MaxConditions) return AchievementErrors.TooManyConditions;
        if (conditions.Any(condition => !StatKeys.IsCounter(condition.Stat ?? "") && !StatKeys.IsMaximum(condition.Stat ?? ""))) return AchievementErrors.InvalidStat;
        if (conditions.Any(condition => condition.Threshold is < 1 or > MaxThreshold)) return AchievementErrors.InvalidThreshold;
        if (conditions.Select(condition => condition.Stat).Distinct(StringComparer.Ordinal).Count() != conditions.Count) return AchievementErrors.DuplicateStat;
        if (entry.Scope == AchievementScopes.OneLife && conditions.Any(condition => !StatKeys.IsPerLife(condition.Stat))) return AchievementErrors.NotPerLife;
        if (entry.Tier is not null && !AchievementTiers.IsKnown(entry.Tier)) return AchievementErrors.InvalidTier;
        // A record is of one stat over all lives: a unique achievement is never combined, nor of one life.
        if (entry.IsUnique && (conditions.Count > 1 || entry.Scope != AchievementScopes.Lifetime)) return AchievementErrors.CombinedUnique;
        // A title goes to whoever has the record, and only a maximum has one; and only one player holds a unique achievement.
        if (entry.Title && (!entry.IsUnique || !StatKeys.IsMaximum(entry.Stat))) return AchievementErrors.InvalidTier;
        return entry.Texts is null || entry.Texts.All(text => TextIsValid(text.Key, text.Value)) ? null : AchievementErrors.InvalidText;
    }

    private static bool TextIsValid(string locale, AchievementText? text)
        => Locales.Contains(locale)
           && text is not null
           && !string.IsNullOrWhiteSpace(text.Name) && text.Name.Trim().Length <= MaxName
           && (text.Description ?? "").Trim().Length <= MaxDescription;
}

/// <summary>The achievements of the code, with no way to change them: what a manager without a database has.</summary>
public sealed class CodeAchievementCatalog : IAchievementCatalog
{
    private static readonly IReadOnlyList<AchievementEntry> Entries = Achievements.Defaults
        .Select(AchievementEntry.From)
        .ToList()
        .AsReadOnly();

    public bool IsWritable => false;

    public IReadOnlyList<AchievementEntry> All() => Entries;

    public AchievementChange Save(AchievementEntry entry) => AchievementChange.ReadOnly;

    public AchievementChange Delete(string id) => AchievementChange.ReadOnly;
}
