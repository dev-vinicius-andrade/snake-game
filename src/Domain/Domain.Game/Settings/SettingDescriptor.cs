using Domain.Game.Settings.Formulas;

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
    public const string Formula = "formula";
}

/// <summary>
/// One setting of the schema (docs/research/CONFIG_ENGINE.md, 3a and 3b): <c>Min</c>, <c>Max</c> and <c>Step</c> are null when not set, and
/// <c>Default</c> is a <see cref="long"/>, <see cref="double"/>, <see cref="bool"/> or, for a formula, <see cref="string"/> after <c>Type</c>. For a
/// formula <c>Min</c> and <c>Max</c> are the output range, and <see cref="Inputs"/>, <see cref="Names"/> and <see cref="Integer"/> are set.
/// </summary>
public sealed record SettingDescriptor(
    string Key, string Category, string Label, string Description, string Type, double? Min, double? Max, double? Step, string Unit,
    SettingApplies Applies, object Default, bool Advanced, bool OwnerOnly)
{
    /// <summary>A formula's run-time inputs; empty for any other setting.</summary>
    public IReadOnlyList<FormulaInputDescriptor> Inputs { get; init; } = [];

    /// <summary>The settings of its group a formula may read by name; empty for any other setting.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>Whether a formula's result is rounded to a whole number.</summary>
    public bool Integer { get; init; }
}

/// <summary>A change asked for: the key and the new value, a JSON element or a plain number or boolean.</summary>
public sealed record SettingChange(string Key, object? Value);

/// <summary>Why a change to a key was refused.</summary>
public sealed record SettingError(string Key, string Message)
{
    /// <summary>For a formula that does not parse, the index (0 based) of the character the message is about; the message says it too.</summary>
    public int? Position { get; init; }
}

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
