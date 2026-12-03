using System.Collections.Concurrent;

namespace Domain.Game.Settings.Formulas;

/// <summary>A formula's text parsed and compiled, or why it is refused.</summary>
internal sealed record FormulaEntry(string Text, CompiledFormula? Compiled, FormulaError? Error);

/// <summary>
/// Compiled formulas by (formula, text), so an options record keeps holding plain strings and a text is parsed and compiled once. Texts an admin only
/// tried (check, calculator) are cached too; the cache is emptied when it holds <see cref="Most"/>, so it cannot grow without end.
/// </summary>
internal static class FormulaCache
{
    /// <summary>How many entries the cache holds before it starts over.</summary>
    public const int Most = 512;

    private static readonly ConcurrentDictionary<(string Formula, string Text), FormulaEntry> Entries = new();

    /// <summary>How many entries the cache holds now.</summary>
    public static int Count => Entries.Count;

    /// <summary>The entry of <paramref name="text"/> for the formula <paramref name="formula"/>, parsed and compiled the first time it is asked for.</summary>
    /// <param name="formula">What tells the formulas apart: its group and property.</param>
    /// <param name="text">The formula.</param>
    /// <param name="slotNames">The names the formula may read, in the order of their slots.</param>
    public static FormulaEntry Get(string formula, string text, IReadOnlyList<string> slotNames)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(slotNames);
        if (Entries.TryGetValue((formula, text), out var entry)) return entry;
        if (Entries.Count >= Most) Entries.Clear();
        return Entries.GetOrAdd((formula, text), Build(text, slotNames));
    }

    private static FormulaEntry Build(string text, IReadOnlyList<string> slotNames)
    {
        var parsed = Formula.Parse(text, slotNames.ToHashSet(StringComparer.Ordinal));
        return parsed.Tree is null
            ? new FormulaEntry(text, null, parsed.Errors[0])
            : new FormulaEntry(text, FormulaCompiler.Compile(parsed.Tree, slotNames), null);
    }
}
