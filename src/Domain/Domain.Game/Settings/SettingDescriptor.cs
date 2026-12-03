namespace Domain.Game.Settings;

/// <summary>A settings record that can tell whether its numbers hold up together.</summary>
public interface ISettingsGroup
{
    /// <summary>Throws an <see cref="ArgumentException"/> naming the property (its parameter name) when the numbers do not hold up.</summary>
    void EnsureValid();
}

/// <summary>The value types a setting can have, as the schema names them.</summary>
public static class SettingTypes
{
    public const string Number = "number";
    public const string Integer = "integer";
    public const string Boolean = "boolean";
}

/// <summary>
/// One setting of the schema (docs/research/CONFIG_ENGINE.md, 3a): <c>Min</c>, <c>Max</c> and <c>Step</c> are null when not set, and
/// <c>Default</c> is a <see cref="long"/>, <see cref="double"/> or <see cref="bool"/> after <c>Type</c>.
/// </summary>
public sealed record SettingDescriptor(
    string Key, string Category, string Label, string Description, string Type, double? Min, double? Max, double? Step, string Unit,
    SettingApplies Applies, object Default, bool Advanced, bool OwnerOnly);

/// <summary>A change asked for: the key and the new value, a JSON element or a plain number or boolean.</summary>
public sealed record SettingChange(string Key, object? Value);

/// <summary>Why a change to a key was refused.</summary>
public sealed record SettingError(string Key, string Message);

/// <summary>Changes that were refused, every one with the key it is about. Nothing was changed.</summary>
public sealed class GameSettingsException : ArgumentException
{
    /// <summary>Carries the errors; the message lists them.</summary>
    public GameSettingsException(IReadOnlyList<SettingError> errors)
        : base(string.Join(" ", errors.Select(error => $"{error.Key}: {error.Message}")))
    {
        Errors = errors;
    }

    /// <summary>One error per key that was refused.</summary>
    public IReadOnlyList<SettingError> Errors { get; }
}
