using System.Globalization;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Domain.Game.Tests;

/// <summary>
/// The names the expressions of a rule mechanic read the number settings by (docs/RULE_MECHANICS.md): every one under its key (<c>snakeRules.shotCostMass</c>),
/// always, and under the part after the group (<c>shotCostMass</c>) while no other group has it. A setting added later must never take a short name a stored
/// rule may already use.
/// </summary>
public sealed class RuleMechanicSettingNamesTests
{
    /// <summary>
    /// The short names two groups share, so that no expression reads them without the group. Adding a setting whose short name another group has already
    /// takes that name from every stored rule that reads it (the rule would no longer parse, and a config holding it would be refused): this list makes such a
    /// change fail here first. Give the new setting another name; only grow this list for a name that was never a rule's (it was already shared, or is new).
    /// </summary>
    private static readonly string[] SharedShortNames = ["daily", "maxPerLife", "perAchievement", "perFeat", "perKill"];

    private static IEnumerable<SettingDescriptor> Readable()
        => GameSettings.Schema.Where(setting => !setting.OwnerOnly && setting.Type is SettingTypes.Number or SettingTypes.Integer);

    private static string ShortOf(string key) => key[(key.IndexOf('.', StringComparison.Ordinal) + 1)..];

    [Fact]
    public void EveryReadableSetting_IsReachable_UnderItsKey_WithItsValue()
    {
        var config = new GameplayConfig();
        var values = GameSettings.Read(config);

        foreach (var setting in Readable())
        {
            var answer = RuleMechanicRules.Evaluate(RuleTrigger.Eat, setting.Key, null, config);

            Assert.True(answer.Errors.Count == 0, $"{setting.Key}: {string.Join(" ", answer.Errors.Select(error => error.Describe()))}");
            Assert.Equal(Convert.ToDouble(values[setting.Key], CultureInfo.InvariantCulture), answer.Value);
            Assert.Contains(setting.Key, RuleMechanicSettings.Names);
        }
    }

    [Fact]
    public void AnOwnerOnlySetting_IsNotReachable_UnderAnyName()
    {
        var hidden = GameSettings.Schema.Where(setting => setting.OwnerOnly && setting.Type is SettingTypes.Number or SettingTypes.Integer).ToList();

        Assert.NotEmpty(hidden);
        foreach (var setting in hidden)
        {
            Assert.DoesNotContain(setting.Key, RuleMechanicSettings.Names);
            Assert.NotEmpty(RuleMechanicRules.Evaluate(RuleTrigger.Eat, setting.Key, null).Errors);
        }
    }

    [Fact]
    public void AShortName_IsReachable_WhileOnlyOneGroupHasIt_AndReadsTheSameAsItsKey()
    {
        var config = new GameplayConfig { SnakeRules = new SnakeRulesOptions { ShotCostMass = 7 } };

        Assert.Equal(7, RuleMechanicRules.Evaluate(RuleTrigger.Eat, "shotCostMass", null, config).Value);
        Assert.Equal(7, RuleMechanicRules.Evaluate(RuleTrigger.Eat, "snakeRules.shotCostMass", null, config).Value);
        Assert.Equal(14, RuleMechanicRules.Evaluate(RuleTrigger.Eat, "shotCostMass + snakeRules.shotCostMass", null, config).Value);
    }

    [Fact]
    public void ASharedShortName_IsLeftOut_ButEachGroupsKeyIsThere()
    {
        Assert.DoesNotContain("maxPerLife", RuleMechanicSettings.Names);
        Assert.NotEmpty(RuleMechanicRules.Evaluate(RuleTrigger.Eat, "maxPerLife", null).Errors);
        Assert.Empty(RuleMechanicRules.Evaluate(RuleTrigger.Eat, "coins.maxPerLife + progression.maxPerLife", null).Errors);
    }

    [Fact]
    public void NoTwoGroups_ShareAShortName_ButTheOnesListed()
    {
        var shared = Readable().GroupBy(setting => ShortOf(setting.Key), StringComparer.Ordinal).Where(group => group.Count() > 1)
            .Select(group => group.Key).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(SharedShortNames.Order(StringComparer.Ordinal), shared);
    }

    [Fact]
    public void EveryShortNameNotShared_IsReachable()
    {
        var shared = SharedShortNames.ToHashSet(StringComparer.Ordinal);
        var inputs = Enum.GetValues<RuleTrigger>().SelectMany(RuleMechanicInputs.AllOf).Select(input => input.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var name in Readable().Select(setting => ShortOf(setting.Key))
                     .Where(name => !shared.Contains(name) && !inputs.Contains(name) && !Settings.Formulas.FormulaFunctions.Arity.ContainsKey(name)))
            Assert.Contains(name, RuleMechanicSettings.Names);
    }

    [Fact]
    public void AQualifiedName_IsOnlyForRules_AFormulaOfAGroupStillReadsItsOwnNamesOnly()
    {
        var errors = GameSettings.Check(new GameplayConfig(),
            [new SettingChange("snakeRules.shotCostFormula", System.Text.Json.JsonSerializer.SerializeToElement("snakeRules.shotCostMass"))]);

        Assert.Contains("Unknown name 'snakeRules.shotCostMass'", Assert.Single(errors).Message);
    }
}
