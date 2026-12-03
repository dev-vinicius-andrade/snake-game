namespace Domain.Game.Settings.Formulas;

/// <summary>The operators of the formula language.</summary>
public enum FormulaOperator
{
    Add,
    Subtract,
    Multiply,
    Divide,
    Power,
    Negate,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    Equal,
    NotEqual
}

/// <summary>
/// A parsed formula (<see cref="Formula.Parse"/>): a tree of numbers, names, operators and function calls. <see cref="Evaluate"/> walks the tree; the game
/// runs the compiled form (<see cref="FormulaCompiler"/>), which gives the same numbers.
/// </summary>
/// <param name="Position">Where the part starts in the text, 0 based.</param>
public abstract record FormulaNode(int Position)
{
    /// <summary>The value of this part with every name read from <paramref name="values"/>.</summary>
    public abstract double Evaluate(IReadOnlyDictionary<string, double> values);

    /// <summary>The names this part reads.</summary>
    public abstract IEnumerable<string> Names();
}

/// <summary>A number written in the formula.</summary>
public sealed record FormulaNumber(int Position, double Value) : FormulaNode(Position)
{
    /// <inheritdoc />
    public override double Evaluate(IReadOnlyDictionary<string, double> values) => Value;

    /// <inheritdoc />
    public override IEnumerable<string> Names() => [];
}

/// <summary>A name: an input of the formula or a setting of its group.</summary>
public sealed record FormulaName(int Position, string Name) : FormulaNode(Position)
{
    /// <inheritdoc />
    public override double Evaluate(IReadOnlyDictionary<string, double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.TryGetValue(Name, out var value) ? value : throw new KeyNotFoundException($"No value for '{Name}'.");
    }

    /// <inheritdoc />
    public override IEnumerable<string> Names() => [Name];
}

/// <summary>A minus in front of a part.</summary>
public sealed record FormulaUnary(int Position, FormulaOperator Operator, FormulaNode Operand) : FormulaNode(Position)
{
    /// <inheritdoc />
    public override double Evaluate(IReadOnlyDictionary<string, double> values) => -Operand.Evaluate(values);

    /// <inheritdoc />
    public override IEnumerable<string> Names() => Operand.Names();
}

/// <summary>Two parts and the operator between them.</summary>
public sealed record FormulaBinary(int Position, FormulaOperator Operator, FormulaNode Left, FormulaNode Right) : FormulaNode(Position)
{
    /// <inheritdoc />
    public override double Evaluate(IReadOnlyDictionary<string, double> values)
        => FormulaMath.Binary(Operator, Left.Evaluate(values), Right.Evaluate(values));

    /// <inheritdoc />
    public override IEnumerable<string> Names() => Left.Names().Concat(Right.Names());
}

/// <summary>A call of one of the functions of the language (<see cref="FormulaFunctions"/>).</summary>
public sealed record FormulaCall(int Position, string Function, IReadOnlyList<FormulaNode> Arguments) : FormulaNode(Position)
{
    /// <inheritdoc />
    public override double Evaluate(IReadOnlyDictionary<string, double> values)
    {
        if (Function == FormulaFunctions.If)
            return Arguments[0].Evaluate(values) != 0 ? Arguments[1].Evaluate(values) : Arguments[2].Evaluate(values);
        var arguments = Arguments.Select(argument => argument.Evaluate(values)).ToArray();
        return Function switch
        {
            FormulaFunctions.Min => arguments.Skip(1).Aggregate(arguments[0], Math.Min),
            FormulaFunctions.Max => arguments.Skip(1).Aggregate(arguments[0], Math.Max),
            FormulaFunctions.Clamp => FormulaMath.Clamp(arguments[0], arguments[1], arguments[2]),
            FormulaFunctions.Pow => Math.Pow(arguments[0], arguments[1]),
            _ => FormulaMath.Unary(Function, arguments[0])
        };
    }

    /// <inheritdoc />
    public override IEnumerable<string> Names() => Arguments.SelectMany(argument => argument.Names());
}

/// <summary>The functions of the language and how many arguments each takes.</summary>
public static class FormulaFunctions
{
    public const string Min = "min";
    public const string Max = "max";
    public const string Clamp = "clamp";
    public const string Floor = "floor";
    public const string Ceil = "ceil";
    public const string Round = "round";
    public const string Abs = "abs";
    public const string Sqrt = "sqrt";
    public const string Log = "log";
    public const string Exp = "exp";
    public const string Pow = "pow";
    public const string If = "if";

    /// <summary>Every function with the least and the most arguments it takes.</summary>
    public static IReadOnlyDictionary<string, (int Least, int Most)> Arity { get; } = new Dictionary<string, (int, int)>(StringComparer.Ordinal)
    {
        [Min] = (2, int.MaxValue),
        [Max] = (2, int.MaxValue),
        [Clamp] = (3, 3),
        [Floor] = (1, 1),
        [Ceil] = (1, 1),
        [Round] = (1, 1),
        [Abs] = (1, 1),
        [Sqrt] = (1, 1),
        [Log] = (1, 1),
        [Exp] = (1, 1),
        [Pow] = (2, 2),
        [If] = (3, 3),
    };
}

/// <summary>The arithmetic both the tree and the compiled formula use, so they give the same numbers.</summary>
internal static class FormulaMath
{
    public static double Binary(FormulaOperator op, double left, double right) => op switch
    {
        FormulaOperator.Add => left + right,
        FormulaOperator.Subtract => left - right,
        FormulaOperator.Multiply => left * right,
        FormulaOperator.Divide => left / right,
        FormulaOperator.Power => Math.Pow(left, right),
        FormulaOperator.Less => left < right ? 1 : 0,
        FormulaOperator.LessOrEqual => left <= right ? 1 : 0,
        FormulaOperator.Greater => left > right ? 1 : 0,
        FormulaOperator.GreaterOrEqual => left >= right ? 1 : 0,
        FormulaOperator.Equal => left == right ? 1 : 0,
        FormulaOperator.NotEqual => left != right ? 1 : 0,
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not a binary operator.")
    };

    public static double Unary(string function, double value) => function switch
    {
        FormulaFunctions.Floor => Math.Floor(value),
        FormulaFunctions.Ceil => Math.Ceiling(value),
        FormulaFunctions.Round => Math.Round(value, MidpointRounding.AwayFromZero),
        FormulaFunctions.Abs => Math.Abs(value),
        FormulaFunctions.Sqrt => Math.Sqrt(value),
        FormulaFunctions.Log => Math.Log(value),
        FormulaFunctions.Exp => Math.Exp(value),
        _ => throw new ArgumentOutOfRangeException(nameof(function), function, "Not a function of one argument.")
    };

    /// <summary>x kept between lo and hi; never throws, even when lo is above hi (then hi wins).</summary>
    public static double Clamp(double value, double least, double most) => Math.Min(Math.Max(value, least), most);
}
