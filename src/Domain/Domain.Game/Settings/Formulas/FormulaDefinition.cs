using System.Globalization;
using System.Reflection;

namespace Domain.Game.Settings.Formulas;

/// <summary>One point a formula was worked out at: the inputs it was given and what it gave.</summary>
public sealed record FormulaPoint(IReadOnlyDictionary<string, double> Inputs, double Output);

/// <summary>What checking a formula's text found: why it does not parse, or where on the sample grid it fails; neither when it is fine.</summary>
internal sealed record FormulaCheck(FormulaError? ParseError, string? Problem, IReadOnlySet<string> UsedNames)
{
    public bool Passed => ParseError is null && Problem is null;
}

/// <summary>A formula of a settings group, without the type of its group, for <see cref="GameSettings"/>.</summary>
internal interface IFormulaDefinition
{
    /// <summary>The property in camel case: the part of the key after the group.</summary>
    string Name { get; }

    /// <summary>The property that holds the formula's text.</summary>
    PropertyInfo Property { get; }

    /// <summary>How the formula is described.</summary>
    FormulaAttribute Attribute { get; }

    /// <summary>The run-time inputs, in the order of their slots.</summary>
    IReadOnlyList<FormulaInputDescriptor> Inputs { get; }

    /// <summary>The number settings of the group the formula may read, in the order they are declared.</summary>
    IReadOnlyList<string> Names { get; }

    /// <summary>The default formula.</summary>
    string DefaultText { get; }

    /// <summary>The formula's text in <paramref name="options"/>.</summary>
    string? TextOf(object options);

    /// <summary>Whether <paramref name="text"/> parses with the names the formula may read and, on the sample grid with the settings of <paramref name="options"/>, stays finite and in range.</summary>
    FormulaCheck Check(object options, string? text);

    /// <summary>What the game makes of <paramref name="text"/> (the one in <paramref name="options"/> when null) for these inputs, in the order of <see cref="Inputs"/>.</summary>
    double Evaluate(object options, string? text, ReadOnlySpan<double> inputs);
}

/// <summary>
/// A formula of the settings group <typeparamref name="TOptions"/>, read from its <see cref="FormulaAttribute"/> once. Slots: the inputs first, then
/// every number setting of the group. At run time the inputs are kept inside their ranges, a text that does not parse or a result that is not finite
/// falls back to the default formula, and the result is kept inside the formula's range and rounded when it is a whole number.
/// </summary>
internal sealed class FormulaDefinition<TOptions> : IFormulaDefinition where TOptions : class, ISettingsGroup, new()
{
    /// <summary>The most evaluations the sample grid of one check takes.</summary>
    public const int MostGridEvaluations = 2000;

    /// <summary>The most values the grid takes for one input.</summary>
    private const int MostValuesPerInput = 64;

    private readonly string _id;
    private readonly Type _inputsType;
    private readonly FormulaInputDescriptor[] _inputs;
    private readonly Func<TOptions, string?> _text;
    private readonly Func<TOptions, double>[] _settings;
    private readonly string[] _slotNames;
    private readonly double[][] _grid;
    private readonly FormulaEntry _default;
    /// <summary>The entry the game ran last; only the game's path sets it, so a calculator or a check cannot make a tick parse again.</summary>
    private volatile FormulaEntry? _live;

    private FormulaDefinition(PropertyInfo property, FormulaAttribute attribute, Type inputsType, IReadOnlyList<FormulaInputDescriptor> inputs,
        IReadOnlyList<(string Name, Func<TOptions, double> Get)> settings, string defaultText)
    {
        Property = property;
        Attribute = attribute;
        Name = GameSettings.CamelCase(property.Name);
        Inputs = inputs;
        _inputs = inputs.ToArray();
        Names = settings.Select(setting => setting.Name).ToArray();
        DefaultText = defaultText;
        _id = $"{typeof(TOptions).Name}.{Name}";
        _inputsType = inputsType;
        _text = property.GetMethod!.CreateDelegate<Func<TOptions, string?>>();
        _settings = settings.Select(setting => setting.Get).ToArray();
        _slotNames = inputs.Select(input => input.Name).Concat(Names).ToArray();
        _grid = Grid(inputs);
        _default = FormulaCache.Get(_id, defaultText, _slotNames);
        if (_default.Error is { } error) throw new InvalidOperationException($"{_id}: the default formula does not parse: {error.Describe()}");
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public PropertyInfo Property { get; }

    /// <inheritdoc />
    public FormulaAttribute Attribute { get; }

    /// <inheritdoc />
    public IReadOnlyList<FormulaInputDescriptor> Inputs { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> Names { get; }

    /// <inheritdoc />
    public string DefaultText { get; }

    /// <summary>The formula's text in <paramref name="options"/>.</summary>
    public string? TextOf(TOptions options) => _text(options);

    /// <inheritdoc />
    public string? TextOf(object options) => _text((TOptions)options);

    /// <summary>
    /// What the formula in <paramref name="options"/> gives for <paramref name="inputs"/>, as the game uses it: inputs kept in their ranges, the default
    /// formula's result when it is not finite, then kept in the formula's range and rounded when it is a whole number. Allocates nothing.
    /// </summary>
    public double Evaluate<TInputs>(TOptions options, in TInputs inputs) where TInputs : struct, IFormulaInputs
    {
        ArgumentNullException.ThrowIfNull(options);
        if (typeof(TInputs) != _inputsType) throw new ArgumentException($"{_id} takes {_inputsType.Name}, not {typeof(TInputs).Name}.", nameof(inputs));
        Span<double> slots = stackalloc double[_slotNames.Length];
        inputs.Write(slots);
        return Run(options, LiveEntry(_text(options)), slots);
    }

    /// <inheritdoc />
    public double Evaluate(object options, string? text, ReadOnlySpan<double> inputs)
    {
        var typed = (TOptions)options;
        if (inputs.Length != Inputs.Count) throw new ArgumentException($"{_id} takes {Inputs.Count} inputs, not {inputs.Length}.", nameof(inputs));
        Span<double> slots = stackalloc double[_slotNames.Length];
        inputs.CopyTo(slots);
        return Run(typed, Entry(text ?? _text(typed)), slots);
    }

    /// <summary>Whether <paramref name="text"/> parses with the names this formula may read.</summary>
    public FormulaError? ParseError(string? text) => text is null ? new FormulaError(0, "The formula is empty.") : Entry(text).Error;

    /// <inheritdoc />
    public FormulaCheck Check(object options, string? text)
    {
        var typed = (TOptions)options;
        if (text is null) return new FormulaCheck(new FormulaError(0, "The formula is empty."), null, new HashSet<string>());
        var entry = Entry(text);
        if (entry.Compiled is not { } compiled) return new FormulaCheck(entry.Error, null, new HashSet<string>());
        return new FormulaCheck(null, GridProblem(typed, compiled), compiled.UsedNames);
    }

    /// <summary>The first point of the sample grid where <paramref name="compiled"/> is not finite or out of range, described; null when there is none.</summary>
    private string? GridProblem(TOptions options, CompiledFormula compiled)
    {
        var slots = new double[_slotNames.Length];
        FillSettings(compiled, options, slots);
        var position = new int[_grid.Length];
        while (true)
        {
            for (var input = 0; input < _grid.Length; input++) slots[input] = _grid[input][position[input]];
            var result = compiled.Evaluate(slots);
            if (!double.IsFinite(result)) return $"Gives {Text(result)} at {InputsText(slots)}; it must give a number.";
            if (result < Attribute.Min || result > Attribute.Max)
                return $"Gives {Text(result)} at {InputsText(slots)}; it must give {Text(Attribute.Min)} to {Text(Attribute.Max)}.";
            if (!Advance(position)) return null;
        }
    }

    private bool Advance(int[] position)
    {
        for (var input = 0; input < position.Length; input++)
        {
            if (++position[input] < _grid[input].Length) return true;
            position[input] = 0;
        }
        return false;
    }

    private string InputsText(double[] slots)
        => string.Join(", ", Inputs.Select((input, index) => $"{input.Name} = {Text(slots[index])}"));

    private static string Text(double value) => double.IsNaN(value) ? "NaN" : double.IsInfinity(value) ? "infinity" : value.ToString("G10", CultureInfo.InvariantCulture);

    private FormulaEntry Entry(string? text) => IsDefault(text) ? _default : FormulaCache.Get(_id, text!, _slotNames);

    private bool IsDefault(string? text) => text is null || string.Equals(text, DefaultText, StringComparison.Ordinal);

    private FormulaEntry LiveEntry(string? text)
    {
        if (IsDefault(text)) return _default;
        var live = _live;
        if (live is not null && string.Equals(live.Text, text, StringComparison.Ordinal)) return live;
        var entry = FormulaCache.Get(_id, text, _slotNames);
        _live = entry;
        return entry;
    }

    private double Run(TOptions options, FormulaEntry entry, Span<double> slots)
    {
        for (var index = 0; index < _inputs.Length; index++)
        {
            var input = _inputs[index];
            slots[index] = double.IsNaN(slots[index]) ? input.Min : Math.Clamp(slots[index], input.Min, input.Max);
        }
        var result = entry.Compiled is { } compiled ? Compute(compiled, options, slots) : double.NaN;
        if (!double.IsFinite(result) && _default.Compiled is { } fallback) result = Compute(fallback, options, slots);
        if (!double.IsFinite(result)) result = Attribute.Min;
        result = Math.Clamp(result, Attribute.Min, Attribute.Max);
        return Attribute.Integer ? Math.Round(result, MidpointRounding.AwayFromZero) : result;
    }

    private double Compute(CompiledFormula compiled, TOptions options, Span<double> slots)
    {
        FillSettings(compiled, options, slots);
        return compiled.Evaluate(slots);
    }

    private void FillSettings(CompiledFormula compiled, TOptions options, Span<double> slots)
    {
        foreach (var slot in compiled.UsedSlots)
            if (slot >= _inputs.Length) slots[slot] = _settings[slot - _inputs.Length](options);
    }

    /// <summary>
    /// The values the sample grid takes for each input: its least, its largest, its example and points between, closer together near the least (where
    /// most rules bend), as many as fit in <see cref="MostGridEvaluations"/> over all inputs.
    /// </summary>
    private static double[][] Grid(IReadOnlyList<FormulaInputDescriptor> inputs)
    {
        if (inputs.Count == 0) return [];
        var count = Math.Min(MostValuesPerInput, (int)Math.Floor(Math.Pow(MostGridEvaluations, 1.0 / inputs.Count) + 1e-9));
        return inputs.Select(input =>
        {
            var between = Math.Max(0, count - 3);
            var values = Enumerable.Range(1, between).Select(step => input.Min + (input.Max - input.Min) * Math.Pow((double)step / (between + 1), 3));
            return values.Append(input.Min).Append(input.Max).Append(input.Example).Distinct().Order().ToArray();
        }).ToArray();
    }

    /// <summary>The formula on <paramref name="property"/> of <typeparamref name="TOptions"/>; throws when it is not described as one.</summary>
    internal static FormulaDefinition<TOptions> Of(PropertyInfo property, TOptions defaults, IReadOnlyList<(string Name, Func<TOptions, double> Get)> settings)
    {
        var where = $"{typeof(TOptions).Name}.{property.Name}";
        var attribute = property.GetCustomAttribute<FormulaAttribute>() ?? throw new InvalidOperationException($"{where} is not a formula.");
        if (property.PropertyType != typeof(string)) throw new InvalidOperationException($"{where}: a formula must be a string.");
        if (!SettingCategories.All.Contains(attribute.Category)) throw new InvalidOperationException($"{where}: '{attribute.Category}' is not a category.");
        if (!double.IsFinite(attribute.Min) || !double.IsFinite(attribute.Max) || attribute.Min > attribute.Max)
            throw new InvalidOperationException($"{where}: a formula needs a finite range, its least not above its largest.");
        var inputsType = attribute.Inputs ?? throw new InvalidOperationException($"{where}: say the formula's inputs.");
        var inputs = InputsOf(where, inputsType);
        var clash = inputs.Select(input => input.Name).Intersect(settings.Select(setting => setting.Name)).FirstOrDefault();
        if (clash is not null) throw new InvalidOperationException($"{where}: the input {clash} has the name of a setting.");
        var defaultText = (string?)property.GetValue(defaults) ?? throw new InvalidOperationException($"{where}: the default formula is missing.");
        return new FormulaDefinition<TOptions>(property, attribute, inputsType, inputs, settings, defaultText);
    }

    private static IReadOnlyList<FormulaInputDescriptor> InputsOf(string where, Type type)
    {
        if (!type.IsValueType || !typeof(IFormulaInputs).IsAssignableFrom(type))
            throw new InvalidOperationException($"{where}: {type.Name} must be a struct that implements {nameof(IFormulaInputs)}.");
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(property => property.MetadataToken).ToArray();
        var inputs = properties.Select(property =>
        {
            var attribute = property.GetCustomAttribute<FormulaInputAttribute>()
                            ?? throw new InvalidOperationException($"{where}: {type.Name}.{property.Name} needs a {nameof(FormulaInputAttribute)}.");
            if (property.PropertyType != typeof(double)) throw new InvalidOperationException($"{where}: {type.Name}.{property.Name} must be a double.");
            if (!double.IsFinite(attribute.Min) || !double.IsFinite(attribute.Max) || attribute.Min > attribute.Max
                || !(attribute.Example >= attribute.Min && attribute.Example <= attribute.Max))
                throw new InvalidOperationException($"{where}: {type.Name}.{property.Name} needs a finite range with its example inside.");
            return new FormulaInputDescriptor(GameSettings.CamelCase(property.Name), attribute.Label, attribute.Min, attribute.Max, attribute.Example);
        }).ToArray();
        EnsureWrittenInOrder(where, type, properties);
        return inputs;
    }

    /// <summary>Throws unless <see cref="IFormulaInputs.Write"/> of <paramref name="type"/> puts each property in its slot, in the order they are declared.</summary>
    private static void EnsureWrittenInOrder(string where, Type type, PropertyInfo[] properties)
    {
        var constructor = type.GetConstructor(properties.Select(_ => typeof(double)).ToArray())
                          ?? throw new InvalidOperationException($"{where}: {type.Name} needs a constructor that takes each input in order.");
        var values = properties.Select((_, index) => (object)(index + 1.5)).ToArray();
        var instance = (IFormulaInputs)constructor.Invoke(values);
        var slots = new double[properties.Length];
        instance.Write(slots);
        for (var index = 0; index < properties.Length; index++)
            if (slots[index] != (double)properties[index].GetValue(instance)!)
                throw new InvalidOperationException($"{where}: {type.Name}.Write does not put {properties[index].Name} in slot {index}.");
    }
}

/// <summary>The formulas of the settings group <typeparamref name="TOptions"/>, read from its properties once.</summary>
internal static class FormulaDefinitions<TOptions> where TOptions : class, ISettingsGroup, new()
{
    /// <summary>Every formula of the group, in the order the properties are declared.</summary>
    public static IReadOnlyList<FormulaDefinition<TOptions>> All { get; } = Build();

    /// <summary>The formula on the property <paramref name="propertyName"/>.</summary>
    public static FormulaDefinition<TOptions> Get(string propertyName)
        => All.FirstOrDefault(definition => definition.Property.Name == propertyName)
           ?? throw new InvalidOperationException($"{typeof(TOptions).Name}.{propertyName} is not a formula.");

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first formula property whose text is missing or does not parse.</summary>
    public static void EnsureParsed(TOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        foreach (var definition in All)
            if (definition.ParseError(definition.TextOf(options)) is { } error)
                throw new ArgumentException(error.Describe(), definition.Property.Name);
    }

    /// <summary>
    /// Throws an <see cref="ArgumentException"/> naming the first formula property whose text is missing, does not parse or, on its sample grid with the
    /// group's settings at the values of <paramref name="options"/>, gives a value that is not finite or is out of the formula's range: the check a change
    /// through <see cref="GameSettings"/> makes, for a record read whole.
    /// </summary>
    public static void EnsureHold(TOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        foreach (var definition in All)
        {
            var check = definition.Check(options, definition.TextOf(options));
            if (check.ParseError is { } error) throw new ArgumentException(error.Describe(), definition.Property.Name);
            if (check.Problem is { } problem) throw new ArgumentException(problem, definition.Property.Name);
        }
    }

    private static IReadOnlyList<FormulaDefinition<TOptions>> Build()
    {
        var properties = typeof(TOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(property => property.MetadataToken).ToArray();
        var settings = properties
            .Where(property => property.GetCustomAttribute<SettingAttribute>() is not null && IsNumber(property.PropertyType))
            .Select(property => (GameSettings.CamelCase(property.Name), Getter(property)))
            .ToArray();
        var defaults = new TOptions();
        return properties.Where(property => property.GetCustomAttribute<FormulaAttribute>() is not null)
            .Select(property => FormulaDefinition<TOptions>.Of(property, defaults, settings))
            .ToArray();
    }

    private static bool IsNumber(Type type) => type == typeof(double) || type == typeof(int) || type == typeof(long);

    private static Func<TOptions, double> Getter(PropertyInfo property)
    {
        var getter = property.GetMethod!;
        if (property.PropertyType == typeof(double)) return getter.CreateDelegate<Func<TOptions, double>>();
        if (property.PropertyType == typeof(int))
        {
            var read = getter.CreateDelegate<Func<TOptions, int>>();
            return options => read(options);
        }
        var readLong = getter.CreateDelegate<Func<TOptions, long>>();
        return options => readLong(options);
    }
}

/// <summary>The formulas of any settings group, for code that knows the group only by its type.</summary>
internal static class FormulaDefinitions
{
    /// <summary>Every formula of the settings group <paramref name="optionsType"/>.</summary>
    public static IReadOnlyList<IFormulaDefinition> Of(Type optionsType)
    {
        ArgumentNullException.ThrowIfNull(optionsType);
        var holder = typeof(FormulaDefinitions<>).MakeGenericType(optionsType);
        var all = holder.GetProperty(nameof(FormulaDefinitions<Rules.SnakeRulesOptions>.All), BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        return ((IEnumerable<IFormulaDefinition>)all).ToArray();
    }
}
