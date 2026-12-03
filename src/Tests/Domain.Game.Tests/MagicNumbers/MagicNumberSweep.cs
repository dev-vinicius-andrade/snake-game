using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Domain.Game.Tests.MagicNumbers;

/// <summary>A numeric literal found in the source: where, the literal as written, and the line it is on.</summary>
public sealed record MagicNumber(string File, int Line, string Literal, string Code)
{
    public override string ToString() => $"{File}:{Line}: {Literal}    {Code.Trim()}";
}

/// <summary>
/// One exception of the allow-list (<c>MagicNumbers.allow</c>): in <see cref="File"/>, a literal (by value, so <c>3</c> also covers <c>3.0</c>)
/// or, written <c>/regex/</c>, every literal on a line whose code matches it.
/// </summary>
public sealed record MagicNumberException(string File, string Pattern, string Reason, int Line)
{
    private readonly Regex? _line = Pattern.Length > 2 && Pattern.StartsWith('/') && Pattern.EndsWith('/')
        ? new Regex(Pattern[1..^1], RegexOptions.CultureInvariant)
        : null;

    private readonly double? _value = MagicNumberSweep.ValueOf(Pattern);

    public bool Allows(MagicNumber found)
        => string.Equals(found.File, File, StringComparison.Ordinal)
           && (_line is not null ? _line.IsMatch(found.Code) : _value is { } value && MagicNumberSweep.ValueOf(found.Literal) == value);
}

/// <summary>
/// Finds the numeric literals of C# source that are rules hiding in code (docs/research/CONFIG_ENGINE.md, 2.7): everything but comments, strings,
/// the settings records (<c>ISettingsGroup</c>), the defaults of option records (<c>{ get; init; } = 3</c>) and the <c>[Setting]</c>,
/// <c>[Formula]</c> and <c>[property: FormulaInput]</c> attributes, and but the literals that are never a rule (<see cref="AlwaysAllowed"/>, array indices, bit shifts, degrees to radians).
/// </summary>
public static class MagicNumberSweep
{
    /// <summary>0, 1, 2 and a half are arithmetic; 100 is a percent; 1000 is milliseconds in a second.</summary>
    public static readonly IReadOnlySet<double> AlwaysAllowed = new HashSet<double> { 0, 1, 2, 0.5, 100, 1000 };

    private static readonly Regex Literal = new(
        @"(?<![\w.])(?:0[xX][0-9a-fA-F_]+|0[bB][01_]+|(?:\d[\d_]*)?\.?\d[\d_]*(?:[eE][+-]?\d+)?)(?:[uU][lL]?|[lL][uU]?|[fFdDmM])?(?![\w.])",
        RegexOptions.CultureInvariant);

    private static readonly Regex OptionDefault = new(@"\{\s*get;\s*(?:init|set);\s*\}\s*=", RegexOptions.CultureInvariant);
    private static readonly Regex SettingAttribute = new(@"^\s*\[(?:Setting|Formula|property:\s*FormulaInput)\(", RegexOptions.CultureInvariant);
    private static readonly Regex SettingsRecord = new(@"\brecord\s+\w+\s*:\s*[^{]*\bISettingsGroup(?:Within)?\b", RegexOptions.CultureInvariant);

    /// <summary>Every literal that may be a rule in the C# files under <paramref name="directory"/>, with paths relative to <paramref name="root"/>.</summary>
    public static IReadOnlyList<MagicNumber> Scan(string root, string directory)
    {
        var found = new List<MagicNumber>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root, directory), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var text = File.ReadAllText(path);
            if (SettingsRecord.IsMatch(text)) continue;
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            found.AddRange(ScanText(relative, text));
        }
        return found;
    }

    /// <summary>The literals of one file's text that may be a rule.</summary>
    public static IReadOnlyList<MagicNumber> ScanText(string file, string text)
    {
        var found = new List<MagicNumber>();
        var code = CodeOnly(text).Split('\n');
        for (var index = 0; index < code.Length; index++)
        {
            var line = code[index].TrimEnd('\r');
            if (SettingAttribute.IsMatch(line) || OptionDefault.IsMatch(line)) continue;
            foreach (Match match in Literal.Matches(line))
            {
                if (ValueOf(match.Value) is not { } value || AlwaysAllowed.Contains(value) || IsTolerance(match.Value) || IsIndex(line, match)
                    || IsShift(line, match) || IsAngle(line, value)) continue;
                found.Add(new MagicNumber(file, index + 1, match.Value, line));
            }
        }
        return found;
    }

    /// <summary>The value of a literal as written (<c>1_000</c>, <c>0.5d</c>, <c>0x10</c>); null when it is not one.</summary>
    public static double? ValueOf(string literal)
    {
        var plain = literal.Replace("_", "", StringComparison.Ordinal).TrimEnd('u', 'U', 'l', 'L', 'f', 'F', 'd', 'D', 'm', 'M');
        if (plain.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return long.TryParse(plain[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex) ? hex : null;
        if (plain.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
        {
            try { return Convert.ToInt64(plain[2..], 2); }
            catch (FormatException) { return null; }
        }
        return double.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    /// <summary>A rounding tolerance, written with a negative exponent: <c>1e-9</c>.</summary>
    private static bool IsTolerance(string literal) => literal.Contains("e-", StringComparison.OrdinalIgnoreCase);

    /// <summary>An index into an array or a list: <c>[3]</c>, <c>[^1]</c>.</summary>
    private static bool IsIndex(string line, Match match)
    {
        var before = line[..match.Index].TrimEnd();
        var after = line[(match.Index + match.Length)..].TrimStart();
        return (before.EndsWith('[') || before.EndsWith("[^", StringComparison.Ordinal)) && after.StartsWith(']');
    }

    /// <summary>The count of a bit shift: <c>1 &lt;&lt; 8</c>.</summary>
    private static bool IsShift(string line, Match match)
    {
        var before = line[..match.Index].TrimEnd();
        return before.EndsWith("<<", StringComparison.Ordinal) || before.EndsWith(">>", StringComparison.Ordinal);
    }

    /// <summary>Degrees to radians and back: 180 or 360 on a line that uses <c>Math.PI</c>.</summary>
    private static bool IsAngle(string line, double value) => value is 180 or 360 && line.Contains("Math.PI", StringComparison.Ordinal);

    /// <summary>The text with comments, strings and characters blanked out, so the lines keep their numbers.</summary>
    public static string CodeOnly(string text)
    {
        var code = new StringBuilder(text.Length);
        var index = 0;
        while (index < text.Length)
        {
            var c = text[index];
            var next = index + 1 < text.Length ? text[index + 1] : '\0';
            if (c == '/' && next == '/')
            {
                while (index < text.Length && text[index] != '\n') index++;
                continue;
            }
            if (c == '/' && next == '*')
            {
                index += 2;
                while (index < text.Length && !(text[index] == '*' && index + 1 < text.Length && text[index + 1] == '/'))
                {
                    if (text[index] == '\n') code.Append('\n');
                    index++;
                }
                index += 2;
                continue;
            }
            if (c == '"' || (c is '@' or '$' && (next == '"' || (next is '@' or '$' && index + 2 < text.Length && text[index + 2] == '"'))))
            {
                index = SkipString(text, index, code);
                code.Append("\"\"");
                continue;
            }
            if (c == '\'')
            {
                index++;
                while (index < text.Length && text[index] != '\'')
                {
                    if (text[index] == '\\') index++;
                    index++;
                }
                index++;
                code.Append("' '");
                continue;
            }
            code.Append(c);
            index++;
        }
        return code.ToString();
    }

    /// <summary>Moves past a string literal (plain, verbatim, interpolated or raw) starting at <paramref name="start"/>, keeping its line breaks.</summary>
    private static int SkipString(string text, int start, StringBuilder code)
    {
        var index = start;
        var verbatim = false;
        while (text[index] is '@' or '$')
        {
            verbatim |= text[index] == '@';
            index++;
        }
        var quotes = 0;
        while (index < text.Length && text[index] == '"')
        {
            quotes++;
            index++;
        }
        if (quotes >= 3)
        {
            var close = new string('"', quotes);
            var end = text.IndexOf(close, index, StringComparison.Ordinal);
            end = end < 0 ? text.Length : end + quotes;
            code.Append('\n', text[index..Math.Min(end, text.Length)].Count(ch => ch == '\n'));
            return end;
        }
        if (quotes == 2) return index;
        while (index < text.Length)
        {
            var c = text[index];
            if (c == '\n') code.Append('\n');
            if (!verbatim && c == '\\')
            {
                index += 2;
                continue;
            }
            if (c == '"')
            {
                if (verbatim && index + 1 < text.Length && text[index + 1] == '"')
                {
                    index += 2;
                    continue;
                }
                return index + 1;
            }
            index++;
        }
        return index;
    }

    /// <summary>
    /// The exceptions of an allow-list: <c>file | literal or /regex/ | reason</c> a line, the three parts apart by a space, a bar and a space (a
    /// regex may hold a bar without spaces round it), <c>#</c> for comments.
    /// </summary>
    public static IReadOnlyList<MagicNumberException> ReadAllowList(string path)
    {
        var exceptions = new List<MagicNumberException>();
        var lines = File.ReadAllLines(path);
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split(" | ", 3, StringSplitOptions.TrimEntries);
            if (parts.Length != 3 || parts.Any(part => part.Length == 0))
                throw new FormatException($"{path}:{index + 1}: write 'file | literal or /regex/ | reason'.");
            exceptions.Add(new MagicNumberException(parts[0], parts[1], parts[2], index + 1));
        }
        return exceptions;
    }
}
