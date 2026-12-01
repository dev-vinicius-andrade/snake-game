namespace Application.Manager.Api.Accounts;

/// <summary>
/// What an administrator may do with the cosmetics catalogue (docs/COSMETICS.md), in one place: the admin page (<c>PUT /admin/cosmetics/{id}</c>) and the MCP tool
/// <c>save_cosmetic</c> both build the item and check it here, so they can never disagree about what is acceptable.
/// </summary>
public static class CosmeticAdmin
{
    /// <summary>
    /// The item an administrator asked for. The kind of a cosmetic that exists is kept when none is given; when it was made for a day and whether it has one
    /// copy are how it was made, so a change keeps them. Names with no text are left out and the rest trimmed.
    /// </summary>
    public static CosmeticItem ToItem(ICosmeticCatalog catalog, string id, string? kind, int price, IReadOnlyList<string>? colors, int step, bool enabled,
        IReadOnlyDictionary<string, string>? names, string? style, string? unlockedBy)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var known = catalog.All().FirstOrDefault(existing => existing.Id == id);
        return new CosmeticItem(id, kind ?? known?.Kind ?? "", price, colors ?? [], step, enabled,
            names?.Where(name => !string.IsNullOrWhiteSpace(name.Value)).ToDictionary(name => name.Key, name => name.Value.Trim()),
            string.IsNullOrWhiteSpace(style) ? null : style.Trim(),
            string.IsNullOrWhiteSpace(unlockedBy) ? null : unlockedBy.Trim(),
            known?.AvailableUntil, known?.Unique ?? false);
    }

    /// <summary>The <see cref="CosmeticErrors"/> code of the first thing wrong with the item (the rules, and that the kind of one that exists cannot change), or null.</summary>
    public static string? Check(ICosmeticCatalog catalog, CosmeticItem item)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(item);
        if (CosmeticRules.Validate(item) is { } invalid) return invalid;
        var known = catalog.All().FirstOrDefault(existing => existing.Id == item.Id);
        return known is not null && known.Kind != item.Kind ? CosmeticErrors.InvalidKind : null;
    }

    /// <summary>Plain words for a code of <see cref="CosmeticErrors"/> that an administrator can meet here.</summary>
    public static string Explain(string error) => error switch
    {
        CosmeticErrors.InvalidId => "the id is lower case letters, digits and dashes, 2 to 40 long",
        CosmeticErrors.InvalidKind => "the kind is not one of " + string.Join(", ", CosmeticKinds.All) + ", and the kind of a cosmetic that exists cannot change",
        CosmeticErrors.InvalidPrice => $"the price is from 0 to {CosmeticRules.MaxPrice}",
        CosmeticErrors.InvalidColors => $"the colours are 1 to {CosmeticRules.MaxColors} of #rrggbb (a background has two: the floor, dark, and its marks), bright enough to be seen; a sound ({string.Join(", ", CosmeticKinds.Sound)}) has none",
        CosmeticErrors.InvalidStep => $"the step is from 1 to {CosmeticRules.MaxStep}",
        CosmeticErrors.InvalidStyle => "the style is not one this kind has (a sound always needs one: the name of its recipe of notes)",
        CosmeticErrors.InvalidUnlock => "the achievement that gives it is an id (lower case letters, digits and dashes)",
        CosmeticErrors.InvalidText => $"a name is in en or pt and up to {CosmeticRules.MaxName} letters",
        CosmeticErrors.ReadOnly => "the cosmetics are the code's and cannot be changed (the manager has no database)",
        _ => error,
    };
}
