using System.Globalization;

namespace Domain.Game.Settings.Formulas;

/// <summary>The kinds of words a formula is made of.</summary>
internal enum FormulaTokenKind
{
    Number,
    Name,
    Plus,
    Minus,
    Star,
    Slash,
    Caret,
    LeftParenthesis,
    RightParenthesis,
    Comma,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    Equal,
    NotEqual,
    End
}

/// <summary>One word of a formula: its kind, where it starts (0 based) and, for a number or a name, what it says.</summary>
internal readonly record struct FormulaToken(FormulaTokenKind Kind, int Position, double Number = 0, string? Name = null);

/// <summary>Splits the text of a formula into <see cref="FormulaToken"/>s, ending with <see cref="FormulaTokenKind.End"/>.</summary>
internal static class FormulaTokenizer
{
    /// <summary>The tokens of <paramref name="text"/>, or the first character that is not part of the language.</summary>
    public static (IReadOnlyList<FormulaToken> Tokens, FormulaError? Error) Tokenize(string text)
    {
        var tokens = new List<FormulaToken>();
        var index = 0;
        while (index < text.Length)
        {
            var character = text[index];
            if (char.IsWhiteSpace(character))
            {
                index++;
                continue;
            }
            if (char.IsAsciiDigit(character) || (character == '.' && index + 1 < text.Length && char.IsAsciiDigit(text[index + 1])))
            {
                var (token, error) = Number(text, ref index);
                if (error is not null) return ([], error);
                tokens.Add(token);
                continue;
            }
            if (char.IsAsciiLetter(character) || character == '_')
            {
                var start = index;
                while (index < text.Length && (char.IsAsciiLetterOrDigit(text[index]) || text[index] == '_')) index++;
                // A dotted name (a setting's key, as rule mechanics read it: snakeRules.shotCostMass) is one name: a dot right after a name and before a
                // letter. It means anything only where it is declared; anywhere else it is an unknown name, as before.
                while (index + 1 < text.Length && text[index] == '.' && (char.IsAsciiLetter(text[index + 1]) || text[index + 1] == '_'))
                {
                    index++;
                    while (index < text.Length && (char.IsAsciiLetterOrDigit(text[index]) || text[index] == '_')) index++;
                }
                tokens.Add(new FormulaToken(FormulaTokenKind.Name, start, Name: text[start..index]));
                continue;
            }
            var (kind, length, problem) = Symbol(text, index);
            if (problem is not null) return ([], new FormulaError(index, problem));
            tokens.Add(new FormulaToken(kind, index));
            index += length;
        }
        tokens.Add(new FormulaToken(FormulaTokenKind.End, text.Length));
        return (tokens, null);
    }

    private static (FormulaToken Token, FormulaError? Error) Number(string text, ref int index)
    {
        var start = index;
        while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
        if (index < text.Length && text[index] == '.')
        {
            index++;
            while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
        }
        if (index < text.Length && text[index] is 'e' or 'E')
        {
            var exponent = index + 1;
            if (exponent < text.Length && text[exponent] is '+' or '-') exponent++;
            if (exponent >= text.Length || !char.IsAsciiDigit(text[exponent]))
                return (default, new FormulaError(index, "A number's exponent needs digits after the e."));
            index = exponent;
            while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
        }
        var value = double.Parse(text.AsSpan(start, index - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        return double.IsFinite(value)
            ? (new FormulaToken(FormulaTokenKind.Number, start, value), null)
            : (default, new FormulaError(start, "The number is too large."));
    }

    private static (FormulaTokenKind Kind, int Length, string? Problem) Symbol(string text, int index)
    {
        var next = index + 1 < text.Length ? text[index + 1] : '\0';
        return text[index] switch
        {
            '+' => (FormulaTokenKind.Plus, 1, null),
            '-' => (FormulaTokenKind.Minus, 1, null),
            '*' => (FormulaTokenKind.Star, 1, null),
            '/' => (FormulaTokenKind.Slash, 1, null),
            '^' => (FormulaTokenKind.Caret, 1, null),
            '(' => (FormulaTokenKind.LeftParenthesis, 1, null),
            ')' => (FormulaTokenKind.RightParenthesis, 1, null),
            ',' => (FormulaTokenKind.Comma, 1, null),
            '<' when next == '=' => (FormulaTokenKind.LessOrEqual, 2, null),
            '<' => (FormulaTokenKind.Less, 1, null),
            '>' when next == '=' => (FormulaTokenKind.GreaterOrEqual, 2, null),
            '>' => (FormulaTokenKind.Greater, 1, null),
            '=' when next == '=' => (FormulaTokenKind.Equal, 2, null),
            '=' => (FormulaTokenKind.End, 0, "A single = is not allowed; compare with ==."),
            '!' when next == '=' => (FormulaTokenKind.NotEqual, 2, null),
            var other => (FormulaTokenKind.End, 0, $"'{other}' is not part of a formula.")
        };
    }
}
