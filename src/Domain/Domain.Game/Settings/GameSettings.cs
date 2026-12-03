using System.Reflection;
using System.Text.Json;
using Domain.Game.Rules;
using Domain.Game.Settings.Formulas;

namespace Domain.Game.Settings;

/// <summary>
/// The tunable settings of <see cref="GameplayConfig"/>, described by the <see cref="SettingAttribute"/> and <see cref="FormulaAttribute"/> on the
/// properties of its groups (docs/research/CONFIG_ENGINE.md, 3a and 3b). A key is the group name, a dot and the property in camel case:
/// <c>snakeRules.shotCostMass</c>. Values are <see cref="long"/> for integers, <see cref="double"/> for numbers, <see cref="bool"/> for switches and
/// <see cref="string"/> for formulas.
/// </summary>
public static class GameSettings
{
    /// <summary>The groups whose settings are in the schema: a key's prefix and the property of <see cref="GameplayConfig"/> that holds it.</summary>
    private static readonly IReadOnlyList<(string Name, string Property)> Registered =
    [
        ("snakeRules", nameof(GameplayConfig.SnakeRules)),
        ("massDamage", nameof(GameplayConfig.MassDamage)),
        ("food", nameof(GameplayConfig.Food)),
        ("roomMap", nameof(GameplayConfig.RoomMap)),
        ("spawn", nameof(GameplayConfig.Spawn)),
        ("survival", nameof(GameplayConfig.Survival)),
        // Manager-side groups (docs/research/CONFIG_ENGINE.md, 2.2): the manager reads them from the same config; keptLives is read by the game servers too.
        ("progression", nameof(GameplayConfig.Progression)),
        ("coins", nameof(GameplayConfig.Coins)),
        ("keptLives", nameof(GameplayConfig.KeptLives)),
        ("botCareer", nameof(GameplayConfig.BotCareer)),
        ("cosmeticDrops", nameof(GameplayConfig.CosmeticDrops)),
        ("perkTuning", nameof(GameplayConfig.PerkTuning)),
        ("worldEventTuning", nameof(GameplayConfig.WorldEventTuning)),
        ("skillTree", nameof(GameplayConfig.SkillTree)),
        // Owner only, read by the game servers (IGameServerSettingsGroup): the bots and their brain (docs/research/CONFIG_ENGINE.md, section 4).
        ("bots", nameof(GameplayConfig.Bots)),
        ("botBrain", nameof(GameplayConfig.BotBrain)),
    ];

    /// <summary>The most points a sweep of <see cref="Evaluate"/> gives.</summary>
    public const int MostSweepPoints = 101;

    private static readonly Lazy<SettingsModel> Model = new(SettingsModel.Build);

    /// <summary>Every setting of every group, in the order the groups are registered and the properties declared.</summary>
    public static IReadOnlyList<SettingDescriptor> Schema => Model.Value.Schema;

    /// <summary>The categories that hold at least one setting, in the order of <see cref="SettingCategories.All"/>.</summary>
    public static IReadOnlyList<string> Categories => Model.Value.Categories;

    /// <summary>Every key with the value a new config has.</summary>
    public static IReadOnlyDictionary<string, object> Defaults => Model.Value.Defaults;

    /// <summary>Every key with its value in <paramref name="config"/>.</summary>
    public static IReadOnlyDictionary<string, object> Read(GameplayConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return Model.Value.Settings.ToDictionary(setting => setting.Descriptor.Key, setting => setting.ValueIn(config));
    }

    /// <summary>
    /// What is wrong with <paramref name="changes"/>, one error per key; empty when they can be applied. A formula is checked on a grid of sample inputs
    /// with the settings of its group at the values being saved, and so is every formula of a group whose settings change.
    /// </summary>
    public static IReadOnlyList<SettingError> Check(GameplayConfig config, IReadOnlyCollection<SettingChange> changes)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(changes);
        return Model.Value.Change(config, changes).Errors;
    }

    /// <summary>A new config with <paramref name="changes"/> made; all or nothing. Throws <see cref="GameSettingsException"/> when any is refused.</summary>
    public static GameplayConfig Apply(GameplayConfig config, IReadOnlyCollection<SettingChange> changes)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(changes);
        var (changed, errors) = Model.Value.Change(config, changes);
        return errors.Count == 0 ? changed : throw new GameSettingsException(errors);
    }

    /// <summary>
    /// For every formula in <paramref name="changes"/> that parses, a few points of what it gives (every input at its example, then each input at its
    /// least and its largest), with the settings of its group as the changes leave them. Outputs are what the game would use: kept in range, rounded
    /// when whole.
    /// </summary>
    public static IReadOnlyList<FormulaSamples> Samples(GameplayConfig config, IReadOnlyCollection<SettingChange> changes)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(changes);
        return Model.Value.Samples(config, changes);
    }

    /// <summary>
    /// Works out the formula <see cref="FormulaEvaluationRequest.Key"/> (its saved text, or <see cref="FormulaEvaluationRequest.Expression"/>) with the
    /// settings of <paramref name="config"/>: at the given inputs (an input left out is at its example), or along a sweep of one input. Changes nothing.
    /// Errors name the key; a formula that parses but fails the sample grid gives its error and its outputs too.
    /// </summary>
    public static FormulaEvaluation Evaluate(GameplayConfig config, FormulaEvaluationRequest request)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(request);
        return Model.Value.Evaluate(config, request);
    }

    /// <summary>The schema and what it needs to read and write each setting, built once.</summary>
    private sealed record SettingsModel(
        IReadOnlyList<BoundSetting> Settings, IReadOnlyList<SettingDescriptor> Schema, IReadOnlyList<string> Categories,
        IReadOnlyDictionary<string, object> Defaults)
    {
        private readonly Dictionary<string, BoundSetting> _byKey = Settings.ToDictionary(setting => setting.Descriptor.Key, StringComparer.OrdinalIgnoreCase);

        public static SettingsModel Build()
        {
            var defaults = new GameplayConfig();
            var settings = Registered.SelectMany(group => BoundSetting.Of(group.Name, GroupProperty(group.Property), defaults)).ToArray();
            var schema = settings.Select(setting => setting.Descriptor).ToArray();
            var used = schema.Select(setting => setting.Category).ToHashSet();
            return new SettingsModel(settings, schema, SettingCategories.All.Where(used.Contains).ToArray(),
                settings.ToDictionary(setting => setting.Descriptor.Key, setting => setting.ValueIn(defaults)));
        }

        public (GameplayConfig Config, IReadOnlyList<SettingError> Errors) Change(GameplayConfig config, IReadOnlyCollection<SettingChange> changes)
        {
            var errors = new List<SettingError>();
            var accepted = new List<(BoundSetting Setting, object Value)>();
            foreach (var change in changes)
            {
                var error = Accept(change, accepted);
                if (error is not null) errors.Add(error);
            }
            if (errors.Count > 0) return (config, errors);
            var changed = config with { };
            foreach (var group in accepted.GroupBy(change => change.Setting.Group))
                errors.AddRange(ChangeGroup(changed, group.Key, group.ToArray()));
            return (errors.Count == 0 ? changed : config, errors);
        }

        public IReadOnlyList<FormulaSamples> Samples(GameplayConfig config, IReadOnlyCollection<SettingChange> changes)
        {
            var accepted = new List<(BoundSetting Setting, object Value)>();
            foreach (var change in changes) Accept(change, accepted);
            var samples = new List<FormulaSamples>();
            foreach (var group in accepted.GroupBy(change => change.Setting.Group))
            {
                var record = group.Key.Copy(config);
                foreach (var (setting, value) in group) setting.Property.SetValue(record, value);
                foreach (var (setting, value) in group)
                {
                    if (setting.Formula is not { } formula || formula.Check(record, (string)value).ParseError is not null) continue;
                    samples.Add(new FormulaSamples(setting.Descriptor.Key, SamplePoints(formula, record, (string)value)));
                }
            }
            return samples;
        }

        public FormulaEvaluation Evaluate(GameplayConfig config, FormulaEvaluationRequest request)
        {
            var key = request.Key ?? "";
            if (!_byKey.TryGetValue(key, out var setting)) return FormulaEvaluation.Refused(key, "Unknown setting.");
            key = setting.Descriptor.Key;
            if (setting.Formula is not { } formula) return FormulaEvaluation.Refused(key, "Not a formula.");
            var record = setting.Group.ValueIn(config);
            var text = request.Expression ?? formula.TextOf(record);
            var check = formula.Check(record, text);
            if (check.ParseError is { } parseError) return new FormulaEvaluation([ParseErrorOf(key, parseError)], []);
            var (inputs, problems) = InputsOf(formula, request);
            if (problems.Count > 0) return new FormulaEvaluation(problems.Select(problem => new SettingError(key, problem)).ToArray(), []);
            var errors = check.Problem is { } problem ? new[] { new SettingError(key, problem) } : [];
            var points = request.Sweep is { } sweep
                ? Enumerable.Range(0, sweep.Points).Select(index => Swept(formula, inputs, sweep, index))
                : [inputs];
            return new FormulaEvaluation(errors, points.Select(point => PointOf(formula, record, text, point)).ToArray());
        }

        private static (double[] Inputs, IReadOnlyList<string> Problems) InputsOf(IFormulaDefinition formula, FormulaEvaluationRequest request)
        {
            var inputs = formula.Inputs.Select(input => input.Example).ToArray();
            var problems = new List<string>();
            foreach (var (name, value) in request.Inputs ?? new Dictionary<string, double>())
            {
                var index = IndexOfInput(formula, name);
                if (index < 0) problems.Add($"Unknown input '{name}'; the inputs are {InputList(formula)}.");
                else if (!double.IsFinite(value)) problems.Add($"The input {name} must be a number.");
                else inputs[index] = value;
            }
            if (request.Sweep is { } sweep)
            {
                if (IndexOfInput(formula, sweep.Input ?? "") < 0) problems.Add($"Sweep: unknown input '{sweep.Input}'; the inputs are {InputList(formula)}.");
                if (!double.IsFinite(sweep.From) || !double.IsFinite(sweep.To)) problems.Add("Sweep: from and to must be numbers.");
                if (sweep.Points is < 2 or > MostSweepPoints) problems.Add($"Sweep: points must be 2 to {MostSweepPoints}.");
            }
            return (inputs, problems);
        }

        private static double[] Swept(IFormulaDefinition formula, double[] inputs, FormulaSweep sweep, int index)
        {
            var point = inputs.ToArray();
            point[IndexOfInput(formula, sweep.Input)] = sweep.From + (sweep.To - sweep.From) * index / (sweep.Points - 1);
            return point;
        }

        private static int IndexOfInput(IFormulaDefinition formula, string name)
        {
            for (var index = 0; index < formula.Inputs.Count; index++)
                if (formula.Inputs[index].Name == name) return index;
            return -1;
        }

        private static string InputList(IFormulaDefinition formula) => string.Join(", ", formula.Inputs.Select(input => input.Name));

        private static IReadOnlyList<FormulaPoint> SamplePoints(IFormulaDefinition formula, object record, string text)
        {
            var examples = formula.Inputs.Select(input => input.Example).ToArray();
            var points = new List<double[]> { examples };
            for (var index = 0; index < formula.Inputs.Count; index++)
            {
                foreach (var end in new[] { formula.Inputs[index].Min, formula.Inputs[index].Max })
                {
                    var point = examples.ToArray();
                    point[index] = end;
                    points.Add(point);
                }
            }
            return points.Select(point => PointOf(formula, record, text, point)).ToArray();
        }

        /// <summary>The formula at <paramref name="inputs"/> kept in their ranges, as the game would work it out.</summary>
        private static FormulaPoint PointOf(IFormulaDefinition formula, object record, string? text, double[] inputs)
        {
            var used = inputs.Select((value, index) => Math.Clamp(value, formula.Inputs[index].Min, formula.Inputs[index].Max)).ToArray();
            var named = formula.Inputs.Select((input, index) => (input.Name, Value: used[index])).ToDictionary(input => input.Name, input => input.Value);
            return new FormulaPoint(named, formula.Evaluate(record, text, used));
        }

        private SettingError? Accept(SettingChange change, List<(BoundSetting Setting, object Value)> accepted)
        {
            var key = change.Key ?? "";
            if (!_byKey.TryGetValue(key, out var setting)) return new SettingError(key, "Unknown setting.");
            key = setting.Descriptor.Key;
            if (accepted.Any(earlier => earlier.Setting == setting)) return new SettingError(key, "Changed more than once.");
            var problem = SettingValues.TryRead(setting, change.Value, out var value);
            if (problem is not null) return new SettingError(key, problem);
            accepted.Add((setting, value));
            return null;
        }

        /// <summary>Puts a new record of the group with its changed values into <paramref name="changed"/>, unless the group refuses them.</summary>
        private IEnumerable<SettingError> ChangeGroup(GameplayConfig changed, BoundGroup group, IReadOnlyList<(BoundSetting Setting, object Value)> values)
        {
            var record = group.Copy(changed);
            foreach (var (setting, value) in values) setting.Property.SetValue(record, value);
            var changedKeys = values.Select(change => change.Setting.Descriptor.Key).ToArray();
            try
            {
                record.EnsureValid();
            }
            catch (ArgumentException exception) when (!group.IsFormula(exception.ParamName))
            {
                return ErrorsOf(exception, group, changedKeys);
            }
            catch (ArgumentException)
            {
                // A formula that does not parse: FormulaErrors below says so on the key it belongs to.
            }
            var formulaErrors = FormulaErrors(group, record, changedKeys).ToArray();
            if (formulaErrors.Length > 0) return formulaErrors;
            if (record is ISettingsGroupWithin within)
            {
                try
                {
                    within.EnsureValidWithin(changed);
                }
                catch (ArgumentException exception)
                {
                    return ErrorsOf(exception, group, changedKeys);
                }
            }
            group.Property.SetValue(changed, record);
            return [];
        }

        /// <summary>
        /// Every formula of the group checked with the values being saved. A formula that fails is refused on its own key when it is among the changes;
        /// else on the changed settings it reads (they are what made it fail), or on its own key when it reads none of them.
        /// </summary>
        private IEnumerable<SettingError> FormulaErrors(BoundGroup group, ISettingsGroup record, IReadOnlyCollection<string> changedKeys)
        {
            foreach (var setting in Settings.Where(setting => setting.Group == group && setting.Formula is not null))
            {
                var key = setting.Descriptor.Key;
                var formula = setting.Formula!;
                var check = formula.Check(record, formula.TextOf(record));
                if (check.Passed) continue;
                if (check.ParseError is { } parseError)
                {
                    yield return ParseErrorOf(key, parseError);
                    continue;
                }
                var blamed = changedKeys.Contains(key, StringComparer.Ordinal)
                    ? []
                    : changedKeys.Where(changedKey => check.UsedNames.Contains(changedKey[(changedKey.IndexOf('.', StringComparison.Ordinal) + 1)..])).ToArray();
                if (blamed.Length == 0) yield return new SettingError(key, check.Problem!);
                else foreach (var blamedKey in blamed) yield return new SettingError(blamedKey, $"With this value {key} {LowerFirst(check.Problem!)}");
            }
        }

        private static SettingError ParseErrorOf(string key, FormulaError error) => new(key, error.Describe()) { Position = error.Position };

        private static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

        /// <summary>The group's own refusal, on the key it names, or on every key changed in the group when it names none it knows.</summary>
        private IEnumerable<SettingError> ErrorsOf(ArgumentException exception, BoundGroup group, IEnumerable<string> changedKeys)
        {
            var message = PlainMessage(exception);
            var named = string.IsNullOrEmpty(exception.ParamName) ? null : $"{group.Name}.{CamelCase(exception.ParamName)}";
            return named is not null && _byKey.TryGetValue(named, out var setting)
                ? [new SettingError(setting.Descriptor.Key, message)]
                : changedKeys.Select(key => new SettingError(key, message));
        }

        private static string PlainMessage(ArgumentException exception)
        {
            var message = exception.Message;
            var parameter = message.IndexOf(" (Parameter '", StringComparison.Ordinal);
            return (parameter >= 0 ? message[..parameter] : message).Trim();
        }

        private static PropertyInfo GroupProperty(string name)
            => typeof(GameplayConfig).GetProperty(name)
               ?? throw new InvalidOperationException($"GameplayConfig has no property {name}.");
    }

    internal static string CamelCase(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>A group of settings: its key prefix and the property of the config that holds its record.</summary>
    internal sealed record BoundGroup(string Name, PropertyInfo Property)
    {
        private readonly Lazy<IReadOnlyList<IFormulaDefinition>> _formulas = new(() => FormulaDefinitions.Of(Property.PropertyType));

        /// <summary>The formulas of the group.</summary>
        public IReadOnlyList<IFormulaDefinition> Formulas => _formulas.Value;

        /// <summary>Whether <paramref name="propertyName"/> is a formula of the group.</summary>
        public bool IsFormula(string? propertyName) => Formulas.Any(formula => formula.Property.Name == propertyName);

        /// <summary>The group's record in <paramref name="config"/>, or the defaults when it has none. Not to be changed.</summary>
        public ISettingsGroup ValueIn(GameplayConfig config) => (ISettingsGroup)(Property.GetValue(config) ?? Activator.CreateInstance(Property.PropertyType)!);

        /// <summary>A copy of the group's record in <paramref name="config"/>, the defaults when it has none, to change before it is put back.</summary>
        public ISettingsGroup Copy(GameplayConfig config)
        {
            var current = ValueIn(config);
            var json = JsonSerializer.Serialize(current, Property.PropertyType, GameplayConfig.Json);
            return (ISettingsGroup)JsonSerializer.Deserialize(json, Property.PropertyType, GameplayConfig.Json)!;
        }
    }

    /// <summary>One setting with the properties that hold it; <see cref="Formula"/> is set for a formula.</summary>
    internal sealed record BoundSetting(SettingDescriptor Descriptor, BoundGroup Group, PropertyInfo Property, IFormulaDefinition? Formula = null)
    {
        public static IEnumerable<BoundSetting> Of(string groupName, PropertyInfo groupProperty, GameplayConfig defaults)
        {
            if (!typeof(ISettingsGroup).IsAssignableFrom(groupProperty.PropertyType))
                throw new InvalidOperationException($"{groupProperty.PropertyType.Name} must implement {nameof(ISettingsGroup)}.");
            var group = new BoundGroup(groupName, groupProperty);
            var record = groupProperty.GetValue(defaults)!;
            return groupProperty.PropertyType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetCustomAttribute<SettingAttribute>() is not null || property.GetCustomAttribute<FormulaAttribute>() is not null)
                .OrderBy(property => property.MetadataToken)
                .Select(property => property.GetCustomAttribute<FormulaAttribute>() is not null ? BindFormula(group, property) : Bind(group, property, record))
                .ToArray();
        }

        /// <summary>The value in <paramref name="config"/>, as a long, double, bool or string.</summary>
        public object ValueIn(GameplayConfig config) => SettingValues.Normalized(Property.GetValue(Group.ValueIn(config))!);

        private static BoundSetting Bind(BoundGroup group, PropertyInfo property, object defaults)
        {
            var attribute = property.GetCustomAttribute<SettingAttribute>()!;
            var key = $"{group.Name}.{CamelCase(property.Name)}";
            EnsureDescribed(key, attribute);
            var descriptor = new SettingDescriptor(
                key, attribute.Category, attribute.Label, attribute.Description, SettingValues.TypeOf(property), Set(attribute.Min), Set(attribute.Max),
                Set(attribute.Step), attribute.Unit, attribute.Applies, SettingValues.Normalized(property.GetValue(defaults)!), attribute.Advanced,
                attribute.OwnerOnly);
            return new BoundSetting(descriptor, group, property);
        }

        private static BoundSetting BindFormula(BoundGroup group, PropertyInfo property)
        {
            var formula = group.Formulas.Single(definition => definition.Property.Name == property.Name);
            var attribute = formula.Attribute;
            var descriptor = new SettingDescriptor(
                $"{group.Name}.{formula.Name}", attribute.Category, attribute.Label, attribute.Description, SettingTypes.Formula, attribute.Min,
                attribute.Max, null, "", SettingApplies.Live, formula.DefaultText, attribute.Advanced, attribute.OwnerOnly)
            {
                Inputs = formula.Inputs,
                Names = formula.Names,
                Integer = attribute.Integer,
            };
            return new BoundSetting(descriptor, group, property, formula);
        }

        private static void EnsureDescribed(string key, SettingAttribute attribute)
        {
            if (!SettingCategories.All.Contains(attribute.Category))
                throw new InvalidOperationException($"{key}: '{attribute.Category}' is not a category.");
            if (attribute.Min > attribute.Max)
                throw new InvalidOperationException($"{key}: the minimum is above the maximum.");
        }

        private static double? Set(double value) => double.IsNaN(value) ? null : value;
    }
}

/// <summary>A sweep of one input of a formula: <see cref="Points"/> values (2 to 101) evenly from <see cref="From"/> to <see cref="To"/>.</summary>
public sealed record FormulaSweep(string Input, double From, double To, int Points);

/// <summary>
/// What to work out: the formula of <see cref="Key"/>, its saved text or <see cref="Expression"/>, at <see cref="Inputs"/> (an input left out is at its
/// example), or along <see cref="Sweep"/>.
/// </summary>
public sealed record FormulaEvaluationRequest(
    string Key, string? Expression = null, IReadOnlyDictionary<string, double>? Inputs = null, FormulaSweep? Sweep = null);

/// <summary>What <see cref="GameSettings.Evaluate"/> found: the errors, by key, and the points worked out.</summary>
public sealed record FormulaEvaluation(IReadOnlyList<SettingError> Errors, IReadOnlyList<FormulaPoint> Outputs)
{
    internal static FormulaEvaluation Refused(string key, string message) => new([new SettingError(key, message)], []);
}

/// <summary>A few points of a formula being checked, for <see cref="GameSettings.Samples"/>.</summary>
public sealed record FormulaSamples(string Key, IReadOnlyList<FormulaPoint> Points);
