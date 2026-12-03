using System.Text.Json;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Domain.Game.Settings.Formulas;

namespace Domain.Game.Tests;

public sealed class GameSettingsFormulaTests
{
    private static readonly GameplayConfig Config = new();

    private static readonly string[] FormulaKeys =
    [
        "snakeRules.shotCostFormula", "snakeRules.lengthFormula", "snakeRules.widthFormula", "snakeRules.deathPelletsFormula",
        "snakeRules.boostTicksPerMassFormula", "massDamage.bodyDamageFormula", "massDamage.headDamageFormula", "massDamage.healFormula",
        "food.refillFormula",
    ];

    private static IReadOnlyList<SettingError> Check(GameplayConfig config, params (string Key, object? Value)[] changes)
        => GameSettings.Check(config, changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    private static GameplayConfig Apply(GameplayConfig config, params (string Key, object? Value)[] changes)
        => GameSettings.Apply(config, changes.Select(change => new SettingChange(change.Key, change.Value)).ToArray());

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static SettingDescriptor Described(string key) => GameSettings.Schema.Single(setting => setting.Key == key);

    [Fact]
    public void Schema_HasTheEightFormulas_WithTheirDefaultsAndRanges()
    {
        Assert.Equal(FormulaKeys, GameSettings.Schema
            .Where(setting => setting.Type == SettingTypes.Formula && setting.Key.Split('.')[0] is "snakeRules" or "massDamage" or "food").Select(setting => setting.Key));
        AssertFormula("snakeRules.shotCostFormula", "max(shotCostMass, floor(mass * shotCostShare + 1e-9))", 0, 1e6, true, ["mass"]);
        AssertFormula("snakeRules.lengthFormula", "initialLength + floor(mass / massPerSegment)", 1, 1e6, true, ["initialLength", "mass"]);
        AssertFormula("snakeRules.widthFormula", "min(maxWidthScale, 1 + sqrt(mass / widthDoublesAtMass))", 1, 100, false, ["mass"]);
        AssertFormula("snakeRules.deathPelletsFormula", "min(mass, maxDeathPellets)", 1, 10000, true, ["mass"]);
        AssertFormula("snakeRules.boostTicksPerMassFormula", "ceil(boostTicksPerMass * max(1, boostLengthFactor))", 1, 10000, true, ["mass", "boostLengthFactor"]);
        AssertFormula("massDamage.bodyDamageFormula", "max(bodyMinimum, min(bodyMaxShare, bodyShare * (shooterSize / targetSize) ^ sizeRatioExponent) * mass)", 0, 1e9, false,
            ["mass", "shooterSize", "targetSize"]);
        AssertFormula("massDamage.headDamageFormula", "max(headMinimum, min(headMaxShare, headShare * (shooterSize / targetSize) ^ sizeRatioExponent) * mass)", 0, 1e9, false,
            ["mass", "shooterSize", "targetSize"]);
        AssertFormula("massDamage.healFormula", "min(healMost, round(points / healPointsPerBodyHit * bodyHit))", 0, 1e9, true, ["points", "mass", "bodyHit"]);
        AssertFormula("food.refillFormula", "max(1, ceil(maxFoods / foodsHeldPerFoodAPass))", 1, 1e6, true, ["maxFoods", "inRoom"]);
    }

    private static void AssertFormula(string key, string text, double min, double max, bool integer, string[] inputs)
    {
        var setting = Described(key);
        Assert.Equal(text, setting.Default);
        Assert.Equal(text, GameSettings.Defaults[key]);
        Assert.Equal(min, setting.Min);
        Assert.Equal(max, setting.Max);
        Assert.Equal(integer, setting.Integer);
        Assert.Equal(inputs, setting.Inputs.Select(input => input.Name));
        Assert.Null(setting.Step);
        Assert.All(setting.Inputs, input =>
        {
            Assert.False(string.IsNullOrWhiteSpace(input.Label));
            Assert.InRange(input.Example, input.Min, input.Max);
        });
    }

    [Fact]
    public void Schema_NamesAreTheNumberSettingsOfTheGroup()
    {
        var shotCost = Described("snakeRules.shotCostFormula");
        var numbers = GameSettings.Schema.Where(setting => setting.Key.StartsWith("snakeRules.", StringComparison.Ordinal) && setting.Type != SettingTypes.Formula)
            .Select(setting => setting.Key["snakeRules.".Length..]);

        Assert.Equal(numbers, shotCost.Names);
        Assert.Contains("shotCostMass", shotCost.Names);
        Assert.DoesNotContain("widthFormula", shotCost.Names);
        Assert.Contains("healMost", Described("massDamage.healFormula").Names);
        Assert.Empty(Described("snakeRules.shotCostMass").Inputs);
        Assert.Empty(Described("snakeRules.shotCostMass").Names);
    }

    [Fact]
    public void ReadAndDefaults_GiveFormulasAsStrings()
    {
        var config = Config with { SnakeRules = new SnakeRulesOptions { ShotCostFormula = "2" } };

        Assert.Equal("2", GameSettings.Read(config)["snakeRules.shotCostFormula"]);
        Assert.IsType<string>(GameSettings.Defaults["massDamage.healFormula"]);
    }

    [Fact]
    public void Apply_TakesAFormulaAsAJsonString_OrAPlainString()
    {
        var changed = Apply(Config, ("snakeRules.shotCostFormula", Json("\"max(2, floor(mass / 100))\"")), ("massDamage.healFormula", "min(healMost, points)"));

        Assert.Equal("max(2, floor(mass / 100))", changed.SnakeRules.ShotCostFormula);
        Assert.Equal("min(healMost, points)", changed.MassDamage.HealFormula);
        Assert.Equal(5, new ShotCostRules(changed.SnakeRules).CostPerShot(500));
    }

    [Theory]
    [InlineData("3")]
    [InlineData("null")]
    [InlineData("true")]
    public void Check_RefusesAFormulaThatIsNotText(string json)
    {
        var error = Assert.Single(Check(Config, ("snakeRules.shotCostFormula", Json(json))));

        Assert.Equal("snakeRules.shotCostFormula", error.Key);
        Assert.Contains("text", error.Message);
    }

    [Theory]
    [InlineData("mas + 1", 0, "Unknown name 'mas' at position 0.")]
    [InlineData("mass +", 6, "at position 6.")]
    [InlineData("", 0, "empty")]
    [InlineData("min(mass)", 0, "min takes 2 or more arguments")]
    [InlineData("widthFormula + 1", 0, "Unknown name 'widthFormula'")]
    [InlineData("bodyShare * mass", 0, "Unknown name 'bodyShare'")]
    public void Check_RefusesAFormulaThatDoesNotParse_OnItsKey_WithThePosition(string text, int position, string message)
    {
        var error = Assert.Single(Check(Config, ("snakeRules.shotCostFormula", text)));

        Assert.Equal("snakeRules.shotCostFormula", error.Key);
        Assert.Contains(message, error.Message);
        Assert.Equal(position, error.Position);
    }

    [Fact]
    public void Check_RefusesAFormulaLongerThan500()
        => Assert.Contains("longer than 500", Assert.Single(Check(Config, ("snakeRules.shotCostFormula", "1" + string.Concat(Enumerable.Repeat(" + 1", 130))))).Message);

    [Theory]
    [InlineData("snakeRules.widthFormula", "mass", "Gives 0 at mass = 0; it must give 1 to 100.")]
    [InlineData("snakeRules.widthFormula", "1 + mass", "it must give 1 to 100.")]
    [InlineData("snakeRules.lengthFormula", "initialLength + mass * 100", "at initialLength = 1, mass = ")]
    [InlineData("snakeRules.shotCostFormula", "-1", "Gives -1 at mass = 0; it must give 0 to 1000000.")]
    [InlineData("snakeRules.shotCostFormula", "sqrt(mass - 50)", "Gives NaN at mass = 0; it must give a number.")]
    [InlineData("snakeRules.shotCostFormula", "1 / (mass - mass)", "Gives infinity at mass = 0; it must give a number.")]
    [InlineData("massDamage.bodyDamageFormula", "mass * shooterSize", "it must give 0 to 1000000000.")]
    public void Check_RefusesAFormulaThatLeavesItsRangeOnTheGrid(string key, string text, string message)
    {
        var error = Assert.Single(Check(Config, (key, text)));

        Assert.Equal(key, error.Key);
        Assert.Contains(message, error.Message);
        Assert.Null(error.Position);
    }

    [Fact]
    public void Check_TheGridUsesTheSettingsBeingSaved()
    {
        Assert.Empty(Check(Config, ("snakeRules.widthFormula", "1 + mass / widthDoublesAtMass / 10000")));

        var errors = Check(Config, ("snakeRules.widthFormula", "1 + mass / widthDoublesAtMass / 10000"), ("snakeRules.widthDoublesAtMass", 1));

        Assert.Equal("snakeRules.widthFormula", Assert.Single(errors).Key);
    }

    [Fact]
    public void Check_ASettingThatMakesASavedFormulaLeaveItsRange_IsRefusedOnTheSetting()
    {
        var config = Apply(Config, ("snakeRules.widthFormula", "1 + mass / widthDoublesAtMass / 10000"));

        var error = Assert.Single(Check(config, ("snakeRules.widthDoublesAtMass", 1), ("snakeRules.maxLength", 150)));

        Assert.Equal("snakeRules.widthDoublesAtMass", error.Key);
        Assert.StartsWith("With this value snakeRules.widthFormula gives 101 at mass = 1000000", error.Message);
        Assert.Empty(Check(config, ("snakeRules.widthDoublesAtMass", 2)));
        Assert.Empty(Check(config, ("massDamage.bodyShare", 0.1)));
    }

    [Fact]
    public void Apply_ARefusedFormula_ChangesNothing()
    {
        var exception = Assert.Throws<GameSettingsException>(() => Apply(Config, ("snakeRules.shotCostFormula", "nope"), ("snakeRules.shotCostMass", 2)));

        Assert.Equal("snakeRules.shotCostFormula", Assert.Single(exception.Errors).Key);
        Assert.Equal(new SnakeRulesOptions(), Config.SnakeRules);
    }

    [Fact]
    public void Check_EveryFormulaKeyCanBeSetBackToItsDefault()
    {
        var changes = FormulaKeys.Select(key => (key, (object?)GameSettings.Defaults[key])).ToArray();

        Assert.Empty(Check(Config, changes));
    }

    [Fact]
    public void Check_EverySettingAtItsLeastAndLargest_KeepsTheDefaultFormulasValid()
    {
        foreach (var setting in GameSettings.Schema.Where(setting => setting.Type is SettingTypes.Number or SettingTypes.Integer))
        foreach (var value in new[] { setting.Min!.Value, setting.Max!.Value })
        {
            var errors = Check(Config, (setting.Key, value));
            Assert.DoesNotContain(errors, error => error.Message.Contains("Formula", StringComparison.OrdinalIgnoreCase) || error.Message.Contains("Gives", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Options_RefuseAFormulaThatDoesNotParse()
    {
        var exception = Assert.Throws<ArgumentException>(() => new LiveSettings<SnakeRulesOptions>(new SnakeRulesOptions { LengthFormula = "mass +" }));
        Assert.Equal(nameof(SnakeRulesOptions.LengthFormula), exception.ParamName);

        Assert.Throws<ArgumentException>(() => new MassDamageOptions { HealFormula = null! }.EnsureValid());
        Assert.Throws<ArgumentException>(() => (Config with { MassDamage = new MassDamageOptions { HeadDamageFormula = "x" } }).EnsureValid());
    }

    [Fact]
    public void Config_WrittenBeforeFormulas_ReadsWithTheDefaults()
    {
        const string old = """{ "snakeRules": { "shotCostMass": 2, "maxLength": 150 }, "massDamage": { "bodyShare": 0.1 } }""";

        var config = JsonSerializer.Deserialize<GameplayConfig>(old, GameplayConfig.Json)!;

        Assert.Equal(2, config.SnakeRules.ShotCostMass);
        Assert.Equal(new SnakeRulesOptions().ShotCostFormula, config.SnakeRules.ShotCostFormula);
        Assert.Equal(new SnakeRulesOptions().LengthFormula, config.SnakeRules.LengthFormula);
        Assert.Equal(new MassDamageOptions().HealFormula, config.MassDamage.HealFormula);
        Assert.All(FormulaKeys, key => Assert.Equal(GameSettings.Defaults[key], GameSettings.Read(config)[key]));
        config.EnsureValid();
    }

    [Fact]
    public void Config_RoundTripsAChangedFormula()
    {
        var changed = Apply(Config, ("massDamage.headDamageFormula", "max(headMinimum, headShare * mass)"));

        var back = JsonSerializer.Deserialize<GameplayConfig>(JsonSerializer.Serialize(changed, GameplayConfig.Json), GameplayConfig.Json)!;

        Assert.Equal("max(headMinimum, headShare * mass)", back.MassDamage.HeadDamageFormula);
    }

    [Fact]
    public void Samples_GiveAFewPoints_ForEachFormulaChange()
    {
        var samples = GameSettings.Samples(Config, [new SettingChange("snakeRules.shotCostFormula", "max(shotCostMass, mass / 100)"), new SettingChange("snakeRules.shotCostMass", 5)]);

        var shotCost = Assert.Single(samples);
        Assert.Equal("snakeRules.shotCostFormula", shotCost.Key);
        Assert.Equal([100, 0, 1_000_000], shotCost.Points.Select(point => point.Inputs["mass"]));
        Assert.Equal([5, 5, 10000], shotCost.Points.Select(point => point.Output));
    }

    [Fact]
    public void Samples_SkipAFormulaThatDoesNotParse()
        => Assert.Empty(GameSettings.Samples(Config, [new SettingChange("snakeRules.shotCostFormula", "mass +")]));

    [Fact]
    public void Samples_HoldTheOtherInputsAtTheirExamples()
    {
        var samples = Assert.Single(GameSettings.Samples(Config, [new SettingChange("massDamage.bodyDamageFormula", Json("\"mass * shooterSize / targetSize\""))]));

        Assert.Equal(7, samples.Points.Count);
        Assert.Equal(new Dictionary<string, double> { ["mass"] = 100, ["shooterSize"] = 20, ["targetSize"] = 20 }, samples.Points[0].Inputs);
        Assert.Equal(100, samples.Points[0].Output);
    }

    [Fact]
    public void Evaluate_TheSavedFormula_AtTheExamples()
    {
        var result = GameSettings.Evaluate(Config, new FormulaEvaluationRequest("snakeRules.shotCostFormula"));

        Assert.Empty(result.Errors);
        var point = Assert.Single(result.Outputs);
        Assert.Equal(100, point.Inputs["mass"]);
        Assert.Equal(1, point.Output);
    }

    [Fact]
    public void Evaluate_AnExpression_AtGivenInputs()
    {
        var result = GameSettings.Evaluate(Config, new FormulaEvaluationRequest("massDamage.bodyDamageFormula", "mass + shooterSize + targetSize",
            new Dictionary<string, double> { ["mass"] = 50, ["shooterSize"] = 40 }));

        Assert.Empty(result.Errors);
        Assert.Equal(110, Assert.Single(result.Outputs).Output);
    }

    [Fact]
    public void Evaluate_ASweep_GivesEvenlySpacedPoints()
    {
        var result = GameSettings.Evaluate(Config, new FormulaEvaluationRequest("snakeRules.shotCostFormula", Sweep: new FormulaSweep("mass", 0, 2000, 41)));

        Assert.Empty(result.Errors);
        Assert.Equal(41, result.Outputs.Count);
        Assert.Equal(0, result.Outputs[0].Inputs["mass"]);
        Assert.Equal(2000, result.Outputs[^1].Inputs["mass"]);
        Assert.Equal(50, result.Outputs[1].Inputs["mass"]);
        Assert.Equal(new ShotCostRules(new SnakeRulesOptions()).CostPerShot(400), result.Outputs[8].Output);
        Assert.Equal(10, result.Outputs[^1].Output);
    }

    [Fact]
    public void Evaluate_UsesTheSavedSettings()
    {
        var config = Apply(Config, ("snakeRules.shotCostMass", 4));

        Assert.Equal(4, Assert.Single(GameSettings.Evaluate(config, new FormulaEvaluationRequest("snakeRules.shotCostFormula")).Outputs).Output);
    }

    [Fact]
    public void Evaluate_KeepsInputsInTheirRanges_AsTheGameDoes()
    {
        var point = Assert.Single(GameSettings.Evaluate(Config, new FormulaEvaluationRequest("snakeRules.shotCostFormula", "mass",
            new Dictionary<string, double> { ["mass"] = -5 })).Outputs);

        Assert.Equal(0, point.Inputs["mass"]);
        Assert.Equal(0, point.Output);
    }

    [Theory]
    [InlineData("snakeRules.nope", null, "Unknown setting.")]
    [InlineData("snakeRules.shotCostMass", null, "Not a formula.")]
    [InlineData("snakeRules.shotCostFormula", "mass +", "at position 6.")]
    public void Evaluate_RefusesWhatItCannotWorkOut(string key, string? expression, string message)
    {
        var result = GameSettings.Evaluate(Config, new FormulaEvaluationRequest(key, expression));

        Assert.Contains(message, Assert.Single(result.Errors).Message);
        Assert.Empty(result.Outputs);
    }

    [Fact]
    public void Evaluate_RefusesUnknownInputsAndBadSweeps()
    {
        Assert.Contains("Unknown input 'size'", Assert.Single(GameSettings.Evaluate(Config,
            new FormulaEvaluationRequest("snakeRules.shotCostFormula", Inputs: new Dictionary<string, double> { ["size"] = 3 })).Errors).Message);
        Assert.Contains("points must be 2 to 101", Assert.Single(GameSettings.Evaluate(Config,
            new FormulaEvaluationRequest("snakeRules.shotCostFormula", Sweep: new FormulaSweep("mass", 0, 10, 102))).Errors).Message);
        Assert.Contains("unknown input 'x'", Assert.Single(GameSettings.Evaluate(Config,
            new FormulaEvaluationRequest("snakeRules.shotCostFormula", Sweep: new FormulaSweep("x", 0, 10, 5))).Errors).Message);
        Assert.Single(GameSettings.Evaluate(Config,
            new FormulaEvaluationRequest("snakeRules.shotCostFormula", Sweep: new FormulaSweep("mass", double.NaN, 10, 5))).Errors);
    }

    [Fact]
    public void Evaluate_AFormulaOutOfRange_GivesTheErrorAndWhatTheGameWouldUse()
    {
        var result = GameSettings.Evaluate(Config, new FormulaEvaluationRequest("snakeRules.widthFormula", "mass", new Dictionary<string, double> { ["mass"] = 500 }));

        Assert.Equal("snakeRules.widthFormula", Assert.Single(result.Errors).Key);
        Assert.Equal(100, Assert.Single(result.Outputs).Output);
    }
}
