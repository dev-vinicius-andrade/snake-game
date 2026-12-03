using Domain.Game.Settings.Formulas;

namespace Domain.Game.Tests;

public sealed class FormulaCompilerTests
{
    private static readonly string[] Slots = ["x", "y", "z"];

    public static TheoryData<string> Formulas => new()
    {
        "x + y * z",
        "x - y / z",
        "-x ^ 2 + y ^ 0.5",
        "x ^ y ^ 0.5",
        "min(x, y, z) + max(x, y, z)",
        "clamp(x, y, z)",
        "floor(x / 3) + ceil(y / 3) + round(z / 2)",
        "abs(x - y) + sqrt(abs(z)) + log(abs(x) + 1) + exp(z / 100)",
        "pow(abs(x) + 1, 0.3)",
        "if(x > y, x - y, if(x == y, 0, y - x))",
        "(x < y) + (x <= y) + (x > y) + (x >= y) + (x == y) + (x != y)",
        "max(1, min(0.2, 0.08 * (x / (abs(y) + 1)) ^ 0.5) * z)",
        "1 + 2 * 3 - x",
        "x / (y - y)",
    };

    [Theory]
    [MemberData(nameof(Formulas))]
    public void Compiled_GivesWhatTheTreeGives_OverAGrid(string text)
    {
        var tree = Formula.Parse(text, Slots).Tree!;
        var compiled = FormulaCompiler.Compile(tree, Slots);
        double[] values = [-7, -1, 0, 0.5, 1, 2.5, 3, 40, 1000];

        foreach (var x in values)
        foreach (var y in values)
        foreach (var z in values)
        {
            var expected = tree.Evaluate(new Dictionary<string, double> { ["x"] = x, ["y"] = y, ["z"] = z });
            Assert.Equal(expected, compiled.Evaluate([x, y, z]));
        }
    }

    [Fact]
    public void Compiled_ReadsOnlyTheSlotsItUses()
    {
        var compiled = FormulaCompiler.Compile(Formula.Parse("z * 2 + x", Slots).Tree!, Slots);

        Assert.Equal([0, 2], compiled.UsedSlots);
        Assert.Equal(new HashSet<string> { "x", "z" }, compiled.UsedNames);
    }

    [Fact]
    public void Evaluating_AllocatesNothing()
    {
        var compiled = FormulaCompiler.Compile(Formula.Parse("max(1, min(0.2, 0.08 * (x / y) ^ 0.5) * z) + if(x > 3, floor(z), clamp(y, 0, 9))", Slots).Tree!, Slots);
        Span<double> slots = stackalloc double[3];
        slots[0] = 5;
        slots[1] = 4;
        slots[2] = 100;
        var sum = 0.0;
        for (var index = 0; index < 100_000; index++) sum += compiled.Evaluate(slots);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 100_000; index++)
        {
            slots[2] = index;
            sum += compiled.Evaluate(slots);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.True(sum > 0);
    }

    [Fact]
    public void Cache_CompilesATextOnce_PerFormula()
    {
        var first = FormulaCache.Get("tests.cached", "x * 2", Slots);
        var again = FormulaCache.Get("tests.cached", "x * 2", Slots);
        var other = FormulaCache.Get("tests.other", "x * 2", Slots);

        Assert.Same(first, again);
        Assert.NotSame(first, other);
        Assert.NotNull(first.Compiled);
    }

    [Fact]
    public void Cache_KeepsWhyATextIsRefused()
    {
        var entry = FormulaCache.Get("tests.refused", "x +", Slots);

        Assert.Null(entry.Compiled);
        Assert.Equal(3, entry.Error!.Position);
    }

    [Fact]
    public void Cache_StaysBounded()
    {
        for (var index = 0; index < FormulaCache.Most + 10; index++) FormulaCache.Get("tests.bounded", $"x + {index}", Slots);

        Assert.True(FormulaCache.Count <= FormulaCache.Most);
    }
}
