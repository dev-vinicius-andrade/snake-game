using System.Reflection;
using System.Text.Json;
using Domain.Game.Rules;

namespace Domain.Game.Settings;

/// <summary>
/// The tunable settings of <see cref="GameplayConfig"/>, described by the <see cref="SettingAttribute"/> on the properties of its groups
/// (docs/research/CONFIG_ENGINE.md, 3a). A key is the group name, a dot and the property in camel case: <c>snakeRules.shotCostMass</c>.
/// Values are <see cref="long"/> for integers, <see cref="double"/> for numbers and <see cref="bool"/> for switches.
/// </summary>
public static class GameSettings
{
    /// <summary>The groups whose settings are in the schema: a key's prefix and the property of <see cref="GameplayConfig"/> that holds it.</summary>
    private static readonly IReadOnlyList<(string Name, string Property)> Registered =
    [
        ("snakeRules", nameof(GameplayConfig.SnakeRules)),
        ("massDamage", nameof(GameplayConfig.MassDamage)),
    ];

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

    /// <summary>What is wrong with <paramref name="changes"/>, one error per key; empty when they can be applied.</summary>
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
            try
            {
                record.EnsureValid();
            }
            catch (ArgumentException exception)
            {
                return ErrorsOf(exception, group, values.Select(change => change.Setting.Descriptor.Key));
            }
            group.Property.SetValue(changed, record);
            return [];
        }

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
        /// <summary>A copy of the group's record in <paramref name="config"/>, the defaults when it has none, to change before it is put back.</summary>
        public ISettingsGroup Copy(GameplayConfig config)
        {
            var current = Property.GetValue(config) ?? Activator.CreateInstance(Property.PropertyType)!;
            var json = JsonSerializer.Serialize(current, Property.PropertyType, GameplayConfig.Json);
            return (ISettingsGroup)JsonSerializer.Deserialize(json, Property.PropertyType, GameplayConfig.Json)!;
        }
    }

    /// <summary>One setting with the properties that hold it.</summary>
    internal sealed record BoundSetting(SettingDescriptor Descriptor, BoundGroup Group, PropertyInfo Property)
    {
        public static IEnumerable<BoundSetting> Of(string groupName, PropertyInfo groupProperty, GameplayConfig defaults)
        {
            if (!typeof(ISettingsGroup).IsAssignableFrom(groupProperty.PropertyType))
                throw new InvalidOperationException($"{groupProperty.PropertyType.Name} must implement {nameof(ISettingsGroup)}.");
            var group = new BoundGroup(groupName, groupProperty);
            var record = groupProperty.GetValue(defaults)!;
            return groupProperty.PropertyType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetCustomAttribute<SettingAttribute>() is not null)
                .OrderBy(property => property.MetadataToken)
                .Select(property => Bind(group, property, record))
                .ToArray();
        }

        /// <summary>The value in <paramref name="config"/>, as a long, double or bool.</summary>
        public object ValueIn(GameplayConfig config)
        {
            var record = Group.Property.GetValue(config) ?? Activator.CreateInstance(Group.Property.PropertyType)!;
            return SettingValues.Normalized(Property.GetValue(record)!);
        }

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
