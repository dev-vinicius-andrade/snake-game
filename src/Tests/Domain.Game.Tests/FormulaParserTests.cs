using Domain.Game.Settings.Formulas;

namespace Domain.Game.Tests;

public sealed class FormulaParserTests
{
    private static readonly string[] Names = ["mass", "a", "b", "shotCostMass"];

    private static readonly Dictionary<string, double> Values = new() { ["mass"] = 400, ["a"] = 3, ["b"] = -2, ["shotCostMass"] = 1 };

    private static double Eval(string text)
    {
        var parsed = Formula.Parse(text, Names);
        Assert.True(parsed.Succeeded, string.Join(" ", parsed.Errors.Select(error => error.Describe())));
        var tree = parsed.Tree!.Evaluate(Values);
        var compiled = FormulaCompiler.Compile(parsed.Tree, Names).Evaluate(Names.Select(name => Values[name]).ToArray());
        Assert.Equal(tree, compiled);
        return tree;
    }

    private static FormulaError Refused(string? text)
    {
        var parsed = Formula.Parse(text, Names);
        Assert.Null(parsed.Tree);
        return Assert.Single(parsed.Errors);
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData("0.5", 0.5)]
    [InlineData("1e-9", 1e-9)]
    [InlineData("2.5E2", 250)]
    [InlineData(".25", 0.25)]
    [InlineData("1 + 2", 3)]
    [InlineData("7 - 2", 5)]
    [InlineData("3 * 4", 12)]
    [InlineData("9 / 2", 4.5)]
    [InlineData("2 ^ 10", 1024)]
    [InlineData("1 + 2 * 3", 7)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("10 - 4 - 3", 3)]
    [InlineData("64 / 4 / 2", 8)]
    [InlineData("2 ^ 3 ^ 2", 512)]
    [InlineData("-2 ^ 2", -4)]
    [InlineData("(-2) ^ 2", 4)]
    [InlineData("2 ^ -1", 0.5)]
    [InlineData("--3", 3)]
    [InlineData("+3", 3)]
    [InlineData("-a * b", 6)]
    [InlineData("2 * 3 ^ 2", 18)]
    [InlineData("mass * 0.005", 2)]
    public void Operators_FollowPrecedenceAndAssociativity(string text, double expected) => Assert.Equal(expected, Eval(text), 12);

    [Theory]
    [InlineData("1 < 2", 1)]
    [InlineData("2 < 1", 0)]
    [InlineData("2 <= 2", 1)]
    [InlineData("3 > 2", 1)]
    [InlineData("2 >= 3", 0)]
    [InlineData("2 == 2", 1)]
    [InlineData("2 != 2", 0)]
    [InlineData("1 + 1 == 2", 1)]
    [InlineData("a > b == 1", 1)]
    public void Comparisons_GiveOneOrZero_BelowArithmetic(string text, double expected) => Assert.Equal(expected, Eval(text));

    [Theory]
    [InlineData("min(3, 1, 2)", 1)]
    [InlineData("max(3, 1, 2)", 3)]
    [InlineData("min(a, b)", -2)]
    [InlineData("clamp(5, 0, 3)", 3)]
    [InlineData("clamp(-5, 0, 3)", 0)]
    [InlineData("clamp(2, 0, 3)", 2)]
    [InlineData("clamp(2, 5, 3)", 3)]
    [InlineData("floor(2.7)", 2)]
    [InlineData("floor(-2.5)", -3)]
    [InlineData("ceil(2.1)", 3)]
    [InlineData("round(2.5)", 3)]
    [InlineData("round(-2.5)", -3)]
    [InlineData("round(2.4)", 2)]
    [InlineData("abs(b)", 2)]
    [InlineData("sqrt(16)", 4)]
    [InlineData("log(1)", 0)]
    [InlineData("exp(0)", 1)]
    [InlineData("pow(2, 5)", 32)]
    [InlineData("if(1, 4, 5)", 4)]
    [InlineData("if(0, 4, 5)", 5)]
    [InlineData("if(mass >= 400, 2, 1)", 2)]
    [InlineData("max(shotCostMass, floor(mass * 0.005 + 1e-9))", 2)]
    public void Functions_WorkAsDocumented(string text, double expected) => Assert.Equal(expected, Eval(text), 12);

    [Fact]
    public void Log_IsNatural() => Assert.Equal(1, Eval("log(exp(1))"), 12);

    [Theory]
    [InlineData("1 / 0", double.PositiveInfinity)]
    [InlineData("sqrt(-1)", double.NaN)]
    [InlineData("log(0)", double.NegativeInfinity)]
    public void BadArithmetic_GivesNanOrInfinity_NotAnError(string text, double expected) => Assert.Equal(expected, Eval(text));

    [Fact]
    public void If_EvaluatesOnlyTheBranchItTakes()
    {
        var parsed = Formula.Parse("if(a > 0, 1, missing)", ["a", "missing"]);
        var values = new Dictionary<string, double> { ["a"] = 1 };

        Assert.Equal(1, parsed.Tree!.Evaluate(values));
    }

    [Fact]
    public void WhitespaceAndNewlines_AreIgnored() => Assert.Equal(7, Eval(" 1 +\n\t2 *  3 "));

    [Theory]
    [InlineData("mas + 1", 0, "Unknown name 'mas'")]
    [InlineData("1 + Mass", 4, "Unknown name 'Mass'")]
    [InlineData("foo(1)", 0, "Unknown function 'foo'")]
    [InlineData("Min(1, 2)", 0, "Unknown function 'Min'")]
    [InlineData("1 + min", 4, "'min' is a function")]
    [InlineData("min(1)", 0, "min takes 2 or more arguments, not 1")]
    [InlineData("clamp(1, 2)", 0, "clamp takes 3 arguments, not 2")]
    [InlineData("sqrt(1, 2)", 0, "sqrt takes 1 argument, not 2")]
    [InlineData("if(1, 2)", 0, "if takes 3 arguments, not 2")]
    [InlineData("pow()", 0, "pow takes 2 arguments, not 0")]
    [InlineData("1 +", 3, "The formula ends too soon")]
    [InlineData("(1 + 2", 6, "A ')' is missing")]
    [InlineData("1 + 2)", 5, "Unexpected ')'")]
    [InlineData("1 2", 2, "Unexpected number")]
    [InlineData("a = 1", 2, "A single = is not allowed")]
    [InlineData("a ! 1", 2, "'!' is not part of a formula")]
    [InlineData("\"x\"", 0, "'\"' is not part of a formula")]
    // A dotted name is one name (rule mechanics read settings by key): unknown unless declared. A dot anywhere else is still not part of a formula.
    [InlineData("a.b", 0, "Unknown name 'a.b'")]
    [InlineData("a. b", 1, "'.' is not part of a formula")]
    [InlineData("a.", 1, "'.' is not part of a formula")]
    [InlineData("1e", 1, "exponent")]
    [InlineData("1e999", 0, "too large")]
    [InlineData("min(1, 2,)", 9, "Unexpected ')'")]
    [InlineData("*2", 0, "Unexpected '*'")]
    public void Errors_SayWhatAndWhere(string text, int position, string message)
    {
        var error = Refused(text);

        Assert.Equal(position, error.Position);
        Assert.Contains(message, error.Message);
        Assert.Contains($"at position {position}.", error.Describe());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_IsRefused(string? text) => Assert.Contains("empty", Refused(text).Message);

    [Fact]
    public void Length_IsLimitedTo500()
    {
        var longest = "1" + string.Concat(Enumerable.Repeat(" + 1", 124)) + "   ";
        Assert.Equal(Formula.MaxLength, longest.Length);
        Assert.True(Formula.Parse(longest, Names).Succeeded);

        var error = Refused(longest + " ");

        Assert.Contains("longer than 500", error.Message);
    }

    [Fact]
    public void Nesting_IsLimitedTo32()
    {
        var deepest = new string('(', 32) + "1" + new string(')', 32);
        Assert.Equal(1, Eval(deepest));
        Assert.Equal(1, Eval(string.Concat(Enumerable.Repeat("abs(", 32)) + "1" + new string(')', 32)));

        var error = Refused(new string('(', 33) + "1" + new string(')', 33));

        Assert.Equal(32, error.Position);
        Assert.Contains("deeper than 32", error.Message);
        Assert.Contains("deeper than 32", Refused(string.Concat(Enumerable.Repeat("abs(", 33)) + "1" + new string(')', 33)).Message);
    }

    [Fact]
    public void Names_AreCaseSensitive_AndOnlyTheAllowedOnes()
    {
        Assert.True(Formula.Parse("mass", ["mass"]).Succeeded);
        Assert.False(Formula.Parse("mass", ["Mass"]).Succeeded);
        Assert.False(Formula.Parse("mass", []).Succeeded);
    }

    [Fact]
    public void Tree_ListsTheNamesItReads()
    {
        var tree = Formula.Parse("max(shotCostMass, mass * a) + 1", Names).Tree!;

        Assert.Equal(["shotCostMass", "mass", "a"], tree.Names());
    }
}
