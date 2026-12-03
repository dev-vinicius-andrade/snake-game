namespace Domain.Game.Settings.Formulas;

/// <summary>Works out a compiled formula from the values in its slots.</summary>
internal delegate double FormulaEvaluator(ReadOnlySpan<double> slots);

/// <summary>
/// A formula compiled to a delegate over a fixed array of slots, one per name it may read (<see cref="FormulaCompiler"/>). Evaluating allocates
/// nothing.
/// </summary>
internal sealed class CompiledFormula
{
    private readonly FormulaEvaluator _evaluate;

    public CompiledFormula(FormulaEvaluator evaluate, int[] usedSlots, IReadOnlySet<string> usedNames)
    {
        _evaluate = evaluate;
        UsedSlots = usedSlots;
        UsedNames = usedNames;
    }

    /// <summary>The slots the formula reads, in ascending order.</summary>
    public int[] UsedSlots { get; }

    /// <summary>The names the formula reads.</summary>
    public IReadOnlySet<string> UsedNames { get; }

    /// <summary>The value of the formula with each name's value in its slot.</summary>
    public double Evaluate(ReadOnlySpan<double> slots) => _evaluate(slots);
}

/// <summary>
/// Compiles a <see cref="FormulaNode"/> into nested closures (one per part of the tree) that read their names from a span of slots. Closures, not
/// <c>System.Linq.Expressions</c>: no code is generated at run time from text an admin typed, nothing stays in memory per formula once it is no longer
/// used, the slots can be a <c>stackalloc</c> span (an expression tree cannot take a span), and a formula of a few dozen parts runs in well under a
/// microsecond, which is plenty for rules evaluated per shot, per hit or per snake per tick. Parts with no names are worked out once.
/// </summary>
internal static class FormulaCompiler
{
    /// <summary>The compiled form of <paramref name="tree"/>, reading the name at index i of <paramref name="slotNames"/> from slot i.</summary>
    public static CompiledFormula Compile(FormulaNode tree, IReadOnlyList<string> slotNames)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(slotNames);
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < slotNames.Count; index++) slots.TryAdd(slotNames[index], index);
        var used = tree.Names().ToHashSet(StringComparer.Ordinal);
        foreach (var name in used)
            if (!slots.ContainsKey(name)) throw new ArgumentException($"The formula reads '{name}', which has no slot.", nameof(tree));
        return new CompiledFormula(Compile(tree, slots), used.Select(name => slots[name]).Order().ToArray(), used);
    }

    private static FormulaEvaluator Compile(FormulaNode node, IReadOnlyDictionary<string, int> slots)
    {
        if (node is not FormulaNumber && !node.Names().Any())
        {
            var constant = node.Evaluate(new Dictionary<string, double>());
            return _ => constant;
        }
        return node switch
        {
            FormulaNumber number => Constant(number.Value),
            FormulaName name => Slot(slots[name.Name]),
            FormulaUnary unary => Negate(Compile(unary.Operand, slots)),
            FormulaBinary binary => Binary(binary.Operator, Compile(binary.Left, slots), Compile(binary.Right, slots)),
            FormulaCall call => Call(call.Function, call.Arguments.Select(argument => Compile(argument, slots)).ToArray()),
            _ => throw new ArgumentException($"Unknown part {node.GetType().Name}.", nameof(node))
        };
    }

    private static FormulaEvaluator Constant(double value) => _ => value;

    private static FormulaEvaluator Slot(int index) => slots => slots[index];

    private static FormulaEvaluator Negate(FormulaEvaluator operand) => slots => -operand(slots);

    private static FormulaEvaluator Binary(FormulaOperator op, FormulaEvaluator left, FormulaEvaluator right) => op switch
    {
        FormulaOperator.Add => slots => left(slots) + right(slots),
        FormulaOperator.Subtract => slots => left(slots) - right(slots),
        FormulaOperator.Multiply => slots => left(slots) * right(slots),
        FormulaOperator.Divide => slots => left(slots) / right(slots),
        FormulaOperator.Power => slots => Math.Pow(left(slots), right(slots)),
        FormulaOperator.Less => slots => left(slots) < right(slots) ? 1 : 0,
        FormulaOperator.LessOrEqual => slots => left(slots) <= right(slots) ? 1 : 0,
        FormulaOperator.Greater => slots => left(slots) > right(slots) ? 1 : 0,
        FormulaOperator.GreaterOrEqual => slots => left(slots) >= right(slots) ? 1 : 0,
        FormulaOperator.Equal => slots => left(slots) == right(slots) ? 1 : 0,
        FormulaOperator.NotEqual => slots => left(slots) != right(slots) ? 1 : 0,
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not a binary operator.")
    };

    private static FormulaEvaluator Call(string function, FormulaEvaluator[] arguments)
    {
        var first = arguments[0];
        return function switch
        {
            FormulaFunctions.Min => Fold(arguments, Math.Min),
            FormulaFunctions.Max => Fold(arguments, Math.Max),
            FormulaFunctions.Clamp => ClampOf(first, arguments[1], arguments[2]),
            FormulaFunctions.Pow => PowOf(first, arguments[1]),
            FormulaFunctions.If => IfOf(first, arguments[1], arguments[2]),
            FormulaFunctions.Floor => slots => Math.Floor(first(slots)),
            FormulaFunctions.Ceil => slots => Math.Ceiling(first(slots)),
            FormulaFunctions.Round => slots => Math.Round(first(slots), MidpointRounding.AwayFromZero),
            FormulaFunctions.Abs => slots => Math.Abs(first(slots)),
            FormulaFunctions.Sqrt => slots => Math.Sqrt(first(slots)),
            FormulaFunctions.Log => slots => Math.Log(first(slots)),
            FormulaFunctions.Exp => slots => Math.Exp(first(slots)),
            _ => throw new ArgumentException($"Unknown function '{function}'.", nameof(function))
        };
    }

    private static FormulaEvaluator Fold(FormulaEvaluator[] arguments, Func<double, double, double> combine) => slots =>
    {
        var value = arguments[0](slots);
        for (var index = 1; index < arguments.Length; index++) value = combine(value, arguments[index](slots));
        return value;
    };

    private static FormulaEvaluator ClampOf(FormulaEvaluator value, FormulaEvaluator least, FormulaEvaluator most)
        => slots => FormulaMath.Clamp(value(slots), least(slots), most(slots));

    private static FormulaEvaluator PowOf(FormulaEvaluator basis, FormulaEvaluator exponent) => slots => Math.Pow(basis(slots), exponent(slots));

    private static FormulaEvaluator IfOf(FormulaEvaluator condition, FormulaEvaluator then, FormulaEvaluator otherwise)
        => slots => condition(slots) != 0 ? then(slots) : otherwise(slots);
}
