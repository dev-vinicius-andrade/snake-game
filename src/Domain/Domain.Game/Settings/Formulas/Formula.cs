namespace Domain.Game.Settings.Formulas;

/// <summary>Why a formula was refused, and where: <see cref="Position"/> is the index of the character, 0 based.</summary>
public sealed record FormulaError(int Position, string Message)
{
    /// <summary>The message with the place, the index of the character counted from 0: <c>Unknown name 'mas' at position 4.</c></summary>
    public string Describe() => $"{Message.TrimEnd('.')} at position {Position}.";
}

/// <summary>What <see cref="Formula.Parse"/> made of a text: the tree, or why there is none.</summary>
public sealed record FormulaParseResult(FormulaNode? Tree, IReadOnlyList<FormulaError> Errors)
{
    /// <summary>Whether the text is a formula.</summary>
    public bool Succeeded => Tree is not null;
}

/// <summary>
/// The expression language of the formulas (docs/research/CONFIG_ENGINE.md, 3b): numbers, names, <c>+ - * / ^</c> (<c>^</c> right associative
/// and above unary minus, so <c>-2^2</c> is -4), parentheses, comparisons <c>&lt; &lt;= &gt; &gt;= == !=</c> (1 or 0), and the functions of
/// <see cref="FormulaFunctions"/>. Names are case sensitive. Nothing else: no assignment, no strings, no member access.
/// </summary>
public static class Formula
{
    /// <summary>The longest text a formula may have.</summary>
    public const int MaxLength = 500;

    /// <summary>How deep parentheses and function calls may nest.</summary>
    public const int MaxDepth = 32;

    /// <summary>
    /// The tree of <paramref name="text"/>, or why it is refused: empty, longer than <see cref="MaxLength"/>, nested deeper than
    /// <see cref="MaxDepth"/>, not the grammar, a name not in <paramref name="allowedNames"/>, an unknown function or a wrong number of arguments.
    /// </summary>
    public static FormulaParseResult Parse(string? text, IReadOnlyCollection<string> allowedNames)
    {
        ArgumentNullException.ThrowIfNull(allowedNames);
        if (string.IsNullOrWhiteSpace(text)) return Refused(0, "The formula is empty.");
        if (text.Length > MaxLength) return Refused(MaxLength, $"The formula is longer than {MaxLength} characters.");
        var (tokens, error) = FormulaTokenizer.Tokenize(text);
        if (error is not null) return new FormulaParseResult(null, [error]);
        var allowed = allowedNames as IReadOnlySet<string> ?? new HashSet<string>(allowedNames, StringComparer.Ordinal);
        return new Parser(tokens, allowed).Run();
    }

    private static FormulaParseResult Refused(int position, string message) => new(null, [new FormulaError(position, message)]);

    /// <summary>Thrown inside the parser at the first error; caught by <see cref="Run"/>.</summary>
    private sealed class ParseFailure(FormulaError error) : Exception(error.Message)
    {
        public FormulaError Error { get; } = error;
    }

    /// <summary>
    /// Recursive descent, lowest precedence first: comparison, sum, product, unary minus, power (right associative, its exponent may carry a
    /// sign), primary (number, name, call, parentheses).
    /// </summary>
    private sealed class Parser(IReadOnlyList<FormulaToken> tokens, IReadOnlySet<string> allowed)
    {
        private int _index;
        private int _depth;

        private FormulaToken Current => tokens[_index];

        public FormulaParseResult Run()
        {
            try
            {
                var tree = Comparison();
                if (Current.Kind != FormulaTokenKind.End) throw Fail(Current.Position, Unexpected(Current));
                return new FormulaParseResult(tree, []);
            }
            catch (ParseFailure failure)
            {
                return new FormulaParseResult(null, [failure.Error]);
            }
        }

        private FormulaNode Comparison()
        {
            var left = Sum();
            while (ComparisonOperator(Current.Kind) is { } op)
            {
                var position = Next().Position;
                left = new FormulaBinary(position, op, left, Sum());
            }
            return left;
        }

        private FormulaNode Sum()
        {
            var left = Product();
            while (Current.Kind is FormulaTokenKind.Plus or FormulaTokenKind.Minus)
            {
                var token = Next();
                left = new FormulaBinary(token.Position, token.Kind == FormulaTokenKind.Plus ? FormulaOperator.Add : FormulaOperator.Subtract, left, Product());
            }
            return left;
        }

        private FormulaNode Product()
        {
            var left = Unary();
            while (Current.Kind is FormulaTokenKind.Star or FormulaTokenKind.Slash)
            {
                var token = Next();
                left = new FormulaBinary(token.Position, token.Kind == FormulaTokenKind.Star ? FormulaOperator.Multiply : FormulaOperator.Divide, left, Unary());
            }
            return left;
        }

        private FormulaNode Unary()
        {
            if (Current.Kind == FormulaTokenKind.Minus)
            {
                var position = Next().Position;
                return new FormulaUnary(position, FormulaOperator.Negate, Unary());
            }
            if (Current.Kind == FormulaTokenKind.Plus)
            {
                Next();
                return Unary();
            }
            return Power();
        }

        private FormulaNode Power()
        {
            var basis = Primary();
            if (Current.Kind != FormulaTokenKind.Caret) return basis;
            var position = Next().Position;
            return new FormulaBinary(position, FormulaOperator.Power, basis, Unary());
        }

        private FormulaNode Primary()
        {
            var token = Current;
            switch (token.Kind)
            {
                case FormulaTokenKind.Number:
                    Next();
                    return new FormulaNumber(token.Position, token.Number);
                case FormulaTokenKind.Name:
                    Next();
                    return Current.Kind == FormulaTokenKind.LeftParenthesis ? Call(token) : Name(token);
                case FormulaTokenKind.LeftParenthesis:
                    Enter(token);
                    Next();
                    var inner = Comparison();
                    Expect(FormulaTokenKind.RightParenthesis, "A ')' is missing");
                    _depth--;
                    return inner;
                default:
                    throw Fail(token.Position, Unexpected(token));
            }
        }

        private FormulaNode Name(FormulaToken token)
        {
            var name = token.Name!;
            if (allowed.Contains(name)) return new FormulaName(token.Position, name);
            if (FormulaFunctions.Arity.ContainsKey(name)) throw Fail(token.Position, $"'{name}' is a function: write {name}(...)");
            throw Fail(token.Position, $"Unknown name '{name}'");
        }

        private FormulaNode Call(FormulaToken token)
        {
            var name = token.Name!;
            if (!FormulaFunctions.Arity.TryGetValue(name, out var arity)) throw Fail(token.Position, $"Unknown function '{name}'");
            Enter(Current);
            Next();
            var arguments = new List<FormulaNode>();
            if (Current.Kind != FormulaTokenKind.RightParenthesis)
            {
                arguments.Add(Comparison());
                while (Current.Kind == FormulaTokenKind.Comma)
                {
                    Next();
                    arguments.Add(Comparison());
                }
            }
            Expect(FormulaTokenKind.RightParenthesis, $"A ')' or ',' is missing in {name}(...)");
            _depth--;
            if (arguments.Count < arity.Least || arguments.Count > arity.Most)
                throw Fail(token.Position, $"{name} takes {ArityText(arity)}, not {arguments.Count}");
            return new FormulaCall(token.Position, name, arguments);
        }

        private void Enter(FormulaToken token)
        {
            if (++_depth > MaxDepth) throw Fail(token.Position, $"The formula nests deeper than {MaxDepth}");
        }

        private void Expect(FormulaTokenKind kind, string message)
        {
            if (Current.Kind != kind) throw Fail(Current.Position, Current.Kind == FormulaTokenKind.End ? message : $"{message}; found {Describe(Current)}");
            Next();
        }

        private FormulaToken Next() => tokens[_index++];

        private static FormulaOperator? ComparisonOperator(FormulaTokenKind kind) => kind switch
        {
            FormulaTokenKind.Less => FormulaOperator.Less,
            FormulaTokenKind.LessOrEqual => FormulaOperator.LessOrEqual,
            FormulaTokenKind.Greater => FormulaOperator.Greater,
            FormulaTokenKind.GreaterOrEqual => FormulaOperator.GreaterOrEqual,
            FormulaTokenKind.Equal => FormulaOperator.Equal,
            FormulaTokenKind.NotEqual => FormulaOperator.NotEqual,
            _ => null
        };

        private static string ArityText((int Least, int Most) arity) => arity switch
        {
            (1, 1) => "1 argument",
            var (least, most) when least == most => $"{least} arguments",
            var (least, _) => $"{least} or more arguments"
        };

        private static string Unexpected(FormulaToken token)
            => token.Kind == FormulaTokenKind.End ? "The formula ends too soon" : $"Unexpected {Describe(token)}";

        private static string Describe(FormulaToken token) => token.Kind switch
        {
            FormulaTokenKind.Number => "number",
            FormulaTokenKind.Name => $"'{token.Name}'",
            FormulaTokenKind.End => "end",
            FormulaTokenKind.Plus => "'+'",
            FormulaTokenKind.Minus => "'-'",
            FormulaTokenKind.Star => "'*'",
            FormulaTokenKind.Slash => "'/'",
            FormulaTokenKind.Caret => "'^'",
            FormulaTokenKind.LeftParenthesis => "'('",
            FormulaTokenKind.RightParenthesis => "')'",
            FormulaTokenKind.Comma => "','",
            FormulaTokenKind.Less => "'<'",
            FormulaTokenKind.LessOrEqual => "'<='",
            FormulaTokenKind.Greater => "'>'",
            FormulaTokenKind.GreaterOrEqual => "'>='",
            FormulaTokenKind.Equal => "'=='",
            _ => "'!='"
        };

        private static ParseFailure Fail(int position, string message) => new(new FormulaError(position, message + "."));
    }
}
