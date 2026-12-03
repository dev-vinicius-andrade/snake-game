using System.Text.Json;
using Domain.Game.Settings;
using Domain.Game.Settings.Formulas;

namespace Application.Manager.Api.Gameplay;

/// <summary>A sweep as the evaluate route and tool take it: the input, from, to and how many points, each as sent.</summary>
public sealed record FormulaSweepInput(string? Input, JsonElement From, JsonElement To, JsonElement Points);

/// <summary>
/// The request of <c>POST /admin/gameplay/settings/evaluate</c> and of the <c>evaluate_game_formula</c> tool turned into a <see cref="FormulaEvaluationRequest"/>,
/// and the answer turned into the contract's shape (docs/research/CONFIG_ENGINE.md, 3b). A value that is not a number is passed on as one that is not finite (and a
/// count of points that is not whole as none), so <see cref="GameSettings.Evaluate"/> says what is wrong in its errors instead of the call failing.
/// </summary>
public static class FormulaEvaluationInput
{
    /// <summary>The longest key, the most inputs and the longest input name a request may have; past them it is refused before anything is worked out.</summary>
    public const int MaxKeyLength = 128;
    public const int MaxInputs = 64;
    public const int MaxInputNameLength = 64;

    /// <summary>
    /// Why the request is too big to work out (a key, an expression or an input name too long, too many inputs), as the one error of the answer; null when it is
    /// not. A read key may call the tool, so this is checked before anything is parsed.
    /// </summary>
    public static SettingError? SizeError(string? key, string? expression, IReadOnlyDictionary<string, JsonElement>? inputs)
    {
        if (key is { Length: > MaxKeyLength }) return new SettingError("key", $"A key is at most {MaxKeyLength} characters.");
        if (expression is { Length: > Formula.MaxLength }) return new SettingError("expression", $"The formula is longer than {Formula.MaxLength} characters.");
        if (inputs is null) return null;
        if (inputs.Count > MaxInputs) return new SettingError("inputs", $"At most {MaxInputs} inputs are taken.");
        return inputs.Keys.Any(name => name is null || name.Length > MaxInputNameLength)
            ? new SettingError("inputs", $"An input's name is at most {MaxInputNameLength} characters.")
            : null;
    }

    /// <summary>The answer to a request refused for its size: <c>{ errors: [that one], outputs: [] }</c>.</summary>
    public static object Refused(SettingError error) => AnswerOf(new FormulaEvaluation([error], []));

    public static FormulaEvaluationRequest RequestOf(string? key, string? expression, IReadOnlyDictionary<string, JsonElement>? inputs, FormulaSweepInput? sweep)
        => new((key ?? "").Trim(), expression,
            (inputs ?? new Dictionary<string, JsonElement>()).ToDictionary(input => input.Key, input => NumberOf(input.Value), StringComparer.Ordinal),
            sweep is null ? null : new FormulaSweep(sweep.Input ?? "", NumberOf(sweep.From), NumberOf(sweep.To), CountOf(sweep.Points)));

    /// <summary><c>{ errors, outputs }</c>.</summary>
    public static object AnswerOf(FormulaEvaluation evaluation)
        => new { errors = evaluation.Errors.Select(ErrorOf), outputs = evaluation.Outputs.Select(PointOf) };

    /// <summary><c>[{ key, points }]</c>, the samples of a check.</summary>
    public static IEnumerable<object> SamplesOf(IEnumerable<FormulaSamples> samples)
        => samples.Select(sample => new { key = sample.Key, points = sample.Points.Select(PointOf) });

    /// <summary><c>{ key, message, position? }</c>: the position only when the error has one.</summary>
    public static Dictionary<string, object?> ErrorOf(SettingError error)
    {
        var described = new Dictionary<string, object?> { ["key"] = error.Key, ["message"] = error.Message };
        if (error.Position is { } position) described["position"] = position;
        return described;
    }

    /// <summary><c>{ inputs: { name: value }, output }</c>.</summary>
    public static object PointOf(FormulaPoint point) => new { inputs = point.Inputs, output = point.Output };

    private static double NumberOf(JsonElement value) => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : double.NaN;

    private static int CountOf(JsonElement value) => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var count) ? count : 0;
}
