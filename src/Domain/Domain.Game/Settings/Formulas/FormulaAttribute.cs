namespace Domain.Game.Settings.Formulas;

/// <summary>
/// Marks a <see cref="string"/> property of a settings record as a formula (docs/research/CONFIG_ENGINE.md, 3b). The property's default is the default
/// formula. A formula reads its <see cref="Inputs"/> and every number setting of its group by name; its result is kept inside [<see cref="Min"/>,
/// <see cref="Max"/>] and rounded when <see cref="Integer"/>.
/// </summary>
/// <param name="label">A short English name for the formula.</param>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class FormulaAttribute(string label) : Attribute
{
    /// <summary>A short English name for the formula.</summary>
    public string Label { get; } = label;

    /// <summary>Where the formula is listed: one of <see cref="SettingCategories.All"/>. Required.</summary>
    public string Category { get; set; } = "";

    /// <summary>A sentence or two on what the formula works out.</summary>
    public string Description { get; set; } = "";

    /// <summary>The least result; a smaller one is raised to it at run time. Required.</summary>
    public double Min { get; set; } = double.NaN;

    /// <summary>The largest result; a larger one is lowered to it at run time. Required.</summary>
    public double Max { get; set; } = double.NaN;

    /// <summary>The result is rounded half away from zero, after it is kept inside the range.</summary>
    public bool Integer { get; set; }

    /// <summary>Shown in a collapsed Advanced group.</summary>
    public bool Advanced { get; set; }

    /// <summary>Shown to and changed by the owner only.</summary>
    public bool OwnerOnly { get; set; }

    /// <summary>
    /// The record struct of the formula's run-time inputs: it implements <see cref="IFormulaInputs"/> and each of its properties carries a
    /// <see cref="FormulaInputAttribute"/>. Required.
    /// </summary>
    public Type? Inputs { get; set; }
}

/// <summary>Describes one run-time input of a formula: a property of its inputs record. The name is the property in camel case.</summary>
/// <param name="label">A short English name for the input.</param>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class FormulaInputAttribute(string label) : Attribute
{
    /// <summary>A short English name for the input.</summary>
    public string Label { get; } = label;

    /// <summary>The least value the input takes; a smaller one is raised to it before the formula runs.</summary>
    public double Min { get; set; } = double.NaN;

    /// <summary>The largest value the input takes; a larger one is lowered to it before the formula runs.</summary>
    public double Max { get; set; } = double.NaN;

    /// <summary>A typical value: where the calculator starts and where samples hold the input while another moves.</summary>
    public double Example { get; set; } = double.NaN;
}

/// <summary>The run-time inputs of a formula, a record struct whose properties carry <see cref="FormulaInputAttribute"/>.</summary>
public interface IFormulaInputs
{
    /// <summary>Writes each input into its slot, in the order the properties are declared.</summary>
    void Write(Span<double> slots);
}

/// <summary>One run-time input of a formula as the schema gives it.</summary>
public sealed record FormulaInputDescriptor(string Name, string Label, double Min, double Max, double Example);
