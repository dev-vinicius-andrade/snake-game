using System.Text.Json;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Domain.Game.Tests;

public sealed class RuleMechanicRulesTests
{
    /// <summary>The example of docs/research/CONFIG_ENGINE.md 3c, as written there.</summary>
    public const string GiantSlayerJson = """
        { "id": "giant-slayer", "status": "Trial", "trigger": "Kill", "when": "otherMass >= 2 * mass", "cooldownSeconds": 10,
          "effects": [{ "effect": "PowerUp", "target": "Self", "kind": "BoostSpeed", "seconds": "3", "amount": "2" }] }
        """;

    public static RuleMechanicDefinition GiantSlayer() => JsonSerializer.Deserialize<RuleMechanicDefinition>(GiantSlayerJson, GameplayConfig.Json)!;

    /// <summary>A plain rule to change one field of: on eating, give 1 mass.</summary>
    public static RuleMechanicDefinition Rule(Func<RuleMechanicDefinition, RuleMechanicDefinition>? change = null)
    {
        var rule = new RuleMechanicDefinition
        {
            Id = "snack", Status = RuleMechanicStatus.Live, NameEn = "Snack", Trigger = RuleTrigger.Eat,
            Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Amount = "1" }],
        };
        return change?.Invoke(rule) ?? rule;
    }

    private static IReadOnlyList<RuleMechanicError> ErrorsOf(Func<RuleMechanicDefinition, RuleMechanicDefinition> change) => RuleMechanicRules.Errors(Rule(change));

    private static RuleMechanicError Single(Func<RuleMechanicDefinition, RuleMechanicDefinition> change) => Assert.Single(ErrorsOf(change));

    private static RuleMechanicDefinition WithEffect(RuleMechanicDefinition rule, RuleMechanicEffect effect) => rule with { Effects = [effect] };

    [Fact]
    public void TheExampleOfTheDesign_ReadsAsWritten_AndHoldsUp()
    {
        var rule = GiantSlayer();

        Assert.Equal(("giant-slayer", RuleMechanicStatus.Trial, RuleTrigger.Kill, "otherMass >= 2 * mass", 10.0), (rule.Id, rule.Status, rule.Trigger, rule.When, rule.CooldownSeconds));
        var effect = Assert.Single(rule.Effects);
        Assert.Equal((RuleEffectKind.PowerUp, RuleTarget.Self, "BoostSpeed", "3", "2"), (effect.Effect, effect.Target, effect.Kind, effect.Seconds, effect.Amount));
        Assert.Equal((1.0, RuleMechanicLimits.MaxPerLife, (double?)null), (rule.Chance, rule.MostPerLife, rule.EverySeconds));
        Assert.Empty(RuleMechanicRules.Errors(rule));
    }

    [Fact]
    public void Evaluate_WorksOutAnExpression_InputsClampedAndDefaulted_SettingsByName()
    {
        // otherMass given, mass at its example (200); a mass past its range is kept at its most
        Assert.Equal(1, RuleMechanicRules.Evaluate(RuleTrigger.Kill, "otherMass >= 2 * mass", new Dictionary<string, double> { ["otherMass"] = 400 }).Value);
        Assert.Equal(0, RuleMechanicRules.Evaluate(RuleTrigger.Kill, "otherMass >= 2 * mass", new Dictionary<string, double> { ["otherMass"] = 399 }).Value);
        Assert.Equal(100_000, RuleMechanicRules.Evaluate(RuleTrigger.Eat, "mass", new Dictionary<string, double> { ["mass"] = 5e9 }).Value);
        var settings = new GameplayConfig { SnakeRules = new SnakeRulesOptions { ShotCostMass = 7 } };
        Assert.Equal(14, RuleMechanicRules.Evaluate(RuleTrigger.Eat, "shotCostMass * 2", null, settings).Value);
    }

    [Fact]
    public void Evaluate_RefusesAnInputOfAnotherTrigger_AnExpressionThatDoesNotParse_AndNoNumber()
    {
        var input = RuleMechanicRules.Evaluate(RuleTrigger.Eat, "mass", new Dictionary<string, double> { ["otherMass"] = 1 });
        var parse = RuleMechanicRules.Evaluate(RuleTrigger.Eat, "otherMass + 1", null);
        var nan = RuleMechanicRules.Evaluate(RuleTrigger.Eat, "sqrt(0 - 1)", null);

        Assert.Equal(("inputs.otherMass", (double?)null), (Assert.Single(input.Errors).Field, input.Value));
        Assert.Equal("expression", Assert.Single(parse.Errors).Field);
        Assert.NotNull(parse.Errors[0].Position);
        Assert.Equal("expression", Assert.Single(nan.Errors).Field);
        Assert.Equal("trigger", Assert.Single(RuleMechanicRules.Evaluate((RuleTrigger)99, "1", null).Errors).Field);
    }

    [Fact]
    public void TheVersion_CountsTheSaves_FromOne()
    {
        Assert.Empty(ErrorsOf(rule => rule with { Version = 7 }));
        Assert.Equal("version", Single(rule => rule with { Version = 0 }).Field);
    }

    [Fact]
    public void TheJsonShape_IsCamelCase_WithEnumsByName_AndExpressionsAsText()
    {
        var json = JsonSerializer.SerializeToElement(GiantSlayer() with { NameEn = "Giant slayer" }, GameplayConfig.Json);

        Assert.Equal(new[] { "id", "status", "version", "nameEn", "trigger", "when", "chance", "cooldownSeconds", "mostPerLife", "effects" },
            json.EnumerateObject().Select(property => property.Name));
        Assert.Equal(("Trial", "Kill"), (json.GetProperty("status").GetString(), json.GetProperty("trigger").GetString()));
        var effect = json.GetProperty("effects")[0];
        Assert.Equal(new[] { "effect", "target", "amount", "canKill", "kind", "seconds", "headsToo" }, effect.EnumerateObject().Select(property => property.Name));
        Assert.Equal(("PowerUp", "Self", "3", "2"),
            (effect.GetProperty("effect").GetString(), effect.GetProperty("target").GetString(), effect.GetProperty("seconds").GetString(), effect.GetProperty("amount").GetString()));
    }

    [Fact]
    public void AnExpressionSentAsANumber_ReadsAsItsText()
    {
        var rule = JsonSerializer.Deserialize<RuleMechanicDefinition>(
            """{ "id": "n", "trigger": "Eat", "when": 1, "effects": [{ "effect": "GiveMass", "amount": 2.5 }] }""", GameplayConfig.Json)!;

        Assert.Equal(("1", "2.5"), (rule.When, rule.Effects[0].Amount));
    }

    [Fact]
    public void AConfigWrittenBeforeThem_HasNoRuleMechanics()
    {
        var config = JsonSerializer.Deserialize<GameplayConfig>("""{ "perks": {} }""", GameplayConfig.Json)!;

        Assert.Empty(config.RuleMechanics);
        config.EnsureValid();
    }

    [Fact]
    public void TheConfig_RefusesABadRule_WithTheField()
    {
        var config = GameplayConfig.Defaults with { RuleMechanics = [Rule(rule => rule with { When = "mas > 1" })] };

        var refused = Assert.Throws<RuleMechanicInvalidException>(config.EnsureValid);

        var error = Assert.Single(refused.Errors);
        Assert.Equal(("snack", "when", 0), (error.RuleId, error.Field, error.Position));
        Assert.Contains("Unknown name 'mas'", refused.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("Giant")]
    [InlineData("giant slayer")]
    [InlineData("giant_slayer")]
    public void AnIdThatIsNotTwoToFortySmallLettersDigitsOrDashes_IsRefused(string id)
        => Assert.Equal("id", Single(rule => rule with { Id = id }).Field);

    [Theory]
    [InlineData("mechanics")]
    [InlineData("mechanic-options")]
    [InlineData("rewards")]
    public void AnIdWhoseToolNameIsAnMcpToolAlready_IsRefused(string id)
    {
        var error = Single(rule => rule with { Id = id });

        Assert.Equal("id", error.Field);
        Assert.Contains(id, RuleMechanicRules.ReservedIds);
    }

    [Fact]
    public void AnIdOf40_IsFine_41IsRefused()
    {
        Assert.Empty(ErrorsOf(rule => rule with { Id = new string('a', 40) }));
        Assert.Equal("id", Single(rule => rule with { Id = new string('a', 41) }).Field);
    }

    [Fact]
    public void ThirtyRules_AreFine_ThirtyOneAreRefused_AndAnIdOnlyOnce()
    {
        var thirty = Enumerable.Range(0, 30).Select(index => Rule(rule => rule with { Id = $"rule-{index}" })).ToList();

        Assert.Empty(RuleMechanicRules.Errors(thirty));
        Assert.Contains(RuleMechanicRules.Errors([.. thirty, Rule()]), error => error.Message.Contains("at most 30"));
        var twice = Assert.Single(RuleMechanicRules.Errors([Rule(), Rule()]));
        Assert.Equal(("snack", "id"), (twice.RuleId, twice.Field));
    }

    [Theory]
    [InlineData("nameEn")]
    [InlineData("namePt")]
    public void ANameIsPlainText_OfAtMost40Characters(string field)
    {
        RuleMechanicDefinition Named(RuleMechanicDefinition rule, string name) => field == "nameEn" ? rule with { NameEn = name } : rule with { NamePt = name };

        Assert.Empty(ErrorsOf(rule => Named(rule, new string('n', 40))));
        Assert.Equal(field, Single(rule => Named(rule, new string('n', 41))).Field);
        Assert.Equal(field, Single(rule => Named(rule, "<b>big</b>")).Field);
        Assert.Equal(field, Single(rule => Named(rule, "two\nlines")).Field);
    }

    [Fact]
    public void TheNamesAreOptional_AndTheIdStandsInForThem()
    {
        var rule = Rule(rule => rule with { NameEn = null });

        Assert.Empty(RuleMechanicRules.Errors(rule));
        Assert.Equal("snack", rule.NameIn("pt"));
    }

    [Fact]
    public void TheDescription_IsPlainText_OfAtMost300Characters()
    {
        Assert.Empty(ErrorsOf(rule => rule with { Description = new string('d', 300) }));
        Assert.Equal("description", Single(rule => rule with { Description = new string('d', 301) }).Field);
    }

    [Theory]
    [InlineData(-0.1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(1.01, false)]
    [InlineData(double.NaN, false)]
    public void TheChance_IsZeroToOne(double chance, bool accepted)
        => Assert.Equal(accepted, ErrorsOf(rule => rule with { Chance = chance }).Count == 0);

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(3600, true)]
    [InlineData(3601, false)]
    public void TheCooldown_IsZeroTo3600Seconds(double seconds, bool accepted)
        => Assert.Equal(accepted, ErrorsOf(rule => rule with { CooldownSeconds = seconds }).Count == 0);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void MostPerLife_IsOneTo1000(int most, bool accepted)
        => Assert.Equal(accepted, ErrorsOf(rule => rule with { MostPerLife = most }).Count == 0);

    [Theory]
    [InlineData(null, false)]
    [InlineData(0.5, false)]
    [InlineData(1.0, true)]
    [InlineData(600.0, true)]
    [InlineData(601.0, false)]
    public void ATickRule_ComesEveryOneTo600Seconds(double? every, bool accepted)
        => Assert.Equal(accepted, ErrorsOf(rule => rule with { Trigger = RuleTrigger.Tick, EverySeconds = every }).Count == 0);

    [Fact]
    public void OnlyATickRule_HasEverySeconds()
        => Assert.Equal("everySeconds", Single(rule => rule with { EverySeconds = 30 }).Field);

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void ARule_HasOneToFourEffects(int count)
        => Assert.Equal("effects", Single(rule => rule with { Effects = Enumerable.Repeat(rule.Effects[0], count).ToList() }).Field);

    /// <summary>An effect whose amount gives no number anywhere: an error of its own when it is checked.</summary>
    private static readonly RuleMechanicEffect Broken = new() { Effect = RuleEffectKind.GiveMass, Amount = "1 / 0" };

    [Fact]
    public void ThousandsOfEffects_AreRefusedForTheirCount_BeforeAnyExpressionIsChecked()
    {
        var errors = ErrorsOf(rule => rule with { When = "1 / 0", Effects = Enumerable.Repeat(Broken, 5000).ToList() });

        Assert.Equal("effects", Assert.Single(errors).Field);
    }

    [Fact]
    public void ThousandsOfRules_AreRefusedForTheirCount_BeforeAnyRuleIsChecked()
    {
        var many = Enumerable.Range(0, 5000).Select(index => Rule(rule => rule with { Id = $"rule-{index}", Effects = [Broken] })).ToList();

        var error = Assert.Single(RuleMechanicRules.Errors(many));
        Assert.Contains("at most 30", error.Message);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("nameEn")]
    [InlineData("description")]
    [InlineData("when")]
    [InlineData("amount")]
    public void AnOversizeText_IsRefusedForItsSize_AndNoExpressionIsChecked(string field)
    {
        var huge = new string('1', 100_000);
        var errors = ErrorsOf(rule => (field switch
        {
            "id" => rule with { Id = new string('a', 100_000) },
            "nameEn" => rule with { NameEn = huge },
            "description" => rule with { Description = huge },
            "when" => rule with { When = huge },
            _ => rule with { Effects = [Broken with { Amount = huge }] },
        }) with { Effects = field == "amount" ? [Broken with { Amount = huge }] : [Broken] });

        Assert.Single(errors);
        Assert.DoesNotContain(errors, error => error.Message.StartsWith("Gives", StringComparison.Ordinal));
    }

    [Fact]
    public void Evaluate_RefusesTooManyInputs_BeforeWorkingAnythingOut()
    {
        var inputs = Enumerable.Range(0, 5000).ToDictionary(index => $"x{index}", index => (double)index);

        var result = RuleMechanicRules.Evaluate(RuleTrigger.Eat, "mass", inputs);

        Assert.Null(result.Value);
        Assert.Equal("inputs", Assert.Single(result.Errors).Field);
    }

    [Fact]
    public void UnknownTriggerOrEffect_AreRefused()
    {
        Assert.Equal("trigger", Single(rule => rule with { Trigger = (RuleTrigger)42 }).Field);
        Assert.Equal("effects[0].effect", Single(rule => WithEffect(rule, new RuleMechanicEffect { Effect = (RuleEffectKind)42 })).Field);
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<RuleMechanicDefinition>("""{ "id": "x1", "trigger": "Jump" }""", GameplayConfig.Json));
    }

    [Fact]
    public void AnExpression_ReadsOnlyItsTriggersInputs()
    {
        var error = Single(rule => rule with { When = "otherMass > mass" });

        Assert.Equal(("when", 0), (error.Field, error.Position));
        Assert.Contains("Unknown name 'otherMass'", error.Message);
        Assert.Empty(ErrorsOf(rule => rule with { Trigger = RuleTrigger.Kill, When = "otherMass > mass" }));
    }

    [Fact]
    public void EveryTrigger_ReadsTheCommonInputsAndItsOwn()
    {
        foreach (var trigger in Enum.GetValues<RuleTrigger>())
        {
            var all = string.Join(" + ", RuleMechanicInputs.AllOf(trigger).Select(input => input.Name));
            var rule = Rule(rule => rule with { Trigger = trigger, When = $"{all} >= 0", EverySeconds = trigger == RuleTrigger.Tick ? 5 : null });

            Assert.Empty(RuleMechanicRules.Errors(rule));
        }
    }

    [Fact]
    public void TheCommonInputs_AreMassLengthAliveSecondsAndBoosting_AndNoInputTellsABotFromAPerson()
    {
        Assert.Equal(new[] { "mass", "length", "aliveSeconds", "boosting" }, RuleMechanicInputs.Common.Select(input => input.Name));
        var names = Enum.GetValues<RuleTrigger>().SelectMany(RuleMechanicInputs.AllOf).Select(input => input.Name.ToLowerInvariant()).ToArray();
        Assert.DoesNotContain(names, name => name.Contains("bot") || name.Contains("person") || name.Contains("human") || name == "id" || name.Contains("name"));
    }

    [Fact]
    public void AnExpression_MayReadTheNumberSettings_ByTheirName()
    {
        Assert.Contains("shotCostMass", RuleMechanicSettings.Names);
        Assert.Contains("bodyShare", RuleMechanicSettings.Names);
        Assert.Empty(ErrorsOf(rule => rule with { When = "mass > shotCostMass * 10" }));
    }

    [Fact]
    public void AnAmount_OutsideItsCap_SomewhereOnTheGrid_IsRefused()
    {
        var error = Single(rule => WithEffect(rule, new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Amount = "mass * 0.1" }));

        Assert.Equal("effects[0].amount", error.Field);
        Assert.Contains("it must give 0 to 200", error.Message);
        Assert.Empty(ErrorsOf(rule => WithEffect(rule, new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Amount = "min(200, mass * 0.1)" })));
    }

    [Fact]
    public void AnExpression_ThatIsNotANumberSomewhereOnTheGrid_IsRefused()
    {
        var error = Single(rule => rule with { When = "1 / mass" });

        Assert.Equal("when", error.Field);
        Assert.Contains("it must give a number", error.Message);
    }

    [Theory]
    [InlineData(RuleEffectKind.GiveMass, "200", "201")]
    [InlineData(RuleEffectKind.GiveCoins, "50", "51")]
    [InlineData(RuleEffectKind.GiveXp, "100", "101")]
    [InlineData(RuleEffectKind.TakeMass, "1000000", "1000001")]
    public void TheAmountOfAnEffect_IsHeldToItsCapPerFiring(RuleEffectKind kind, string most, string over)
    {
        Assert.Empty(ErrorsOf(rule => WithEffect(rule, new RuleMechanicEffect { Effect = kind, Amount = most })));
        Assert.Equal("effects[0].amount", Single(rule => WithEffect(rule, new RuleMechanicEffect { Effect = kind, Amount = over })).Field);
        Assert.Equal("effects[0].amount", Single(rule => WithEffect(rule, new RuleMechanicEffect { Effect = kind, Amount = "-1" })).Field);
        Assert.Equal("effects[0].amount", Single(rule => WithEffect(rule, new RuleMechanicEffect { Effect = kind })).Field);
    }

    [Fact]
    public void APowerUp_IsOneOfTheRewardsPowerUps_InTheirRanges()
    {
        RuleMechanicEffect PowerUp(string? kind, string seconds = "3", string? amount = "1") => new() { Effect = RuleEffectKind.PowerUp, Kind = kind, Seconds = seconds, Amount = amount };

        Assert.Equal("effects[0].kind", Single(rule => WithEffect(rule, PowerUp("Flying"))).Field);
        Assert.Equal("effects[0].seconds", Single(rule => WithEffect(rule, PowerUp("BoostSpeed", "121"))).Field);
        Assert.Equal("effects[0].amount", Single(rule => WithEffect(rule, PowerUp("BoostSpeed", amount: "11"))).Field);
        Assert.Equal("effects[0].amount", Single(rule => WithEffect(rule, PowerUp("Armor", amount: "1"))).Field);
        Assert.Empty(ErrorsOf(rule => WithEffect(rule, PowerUp("Armor", amount: "0.5"))));
        Assert.Empty(ErrorsOf(rule => WithEffect(rule, PowerUp("Invulnerable", amount: null))));
        Assert.Empty(ErrorsOf(rule => WithEffect(rule, PowerUp("boostspeed", "120", "10"))));
    }

    [Fact]
    public void DropFood_DropsAtMost20_WorthOneToTen_EachOneByDefault()
    {
        RuleMechanicEffect Drop(string? count, string? value = null) => new() { Effect = RuleEffectKind.DropFood, Count = count, Value = value };

        Assert.Empty(ErrorsOf(rule => WithEffect(rule, Drop("20"))));
        Assert.Equal("effects[0].count", Single(rule => WithEffect(rule, Drop("21"))).Field);
        Assert.Equal("effects[0].count", Single(rule => WithEffect(rule, Drop(null))).Field);
        Assert.Equal("effects[0].value", Single(rule => WithEffect(rule, Drop("5", "11"))).Field);
        Assert.Equal("effects[0].value", Single(rule => WithEffect(rule, Drop("5", "0"))).Field);
    }

    [Fact]
    public void AStrike_Reaches10To300_MarkedHalfASecondToTenSeconds_ForOneAndAHalfByDefault()
    {
        RuleMechanicEffect Strike(string? radius, string? warning = null) => new() { Effect = RuleEffectKind.Strike, Radius = radius, WarningMilliseconds = warning };

        Assert.Empty(ErrorsOf(rule => WithEffect(rule, Strike("90"))));
        Assert.Equal("effects[0].radius", Single(rule => WithEffect(rule, Strike(null))).Field);
        Assert.Equal("effects[0].radius", Single(rule => WithEffect(rule, Strike("301"))).Field);
        Assert.Equal("effects[0].warningMilliseconds", Single(rule => WithEffect(rule, Strike("90", "499"))).Field);
    }

    [Fact]
    public void TheOtherSnake_IsATargetOnlyForAMomentThatHasOne()
    {
        var other = new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Target = RuleTarget.Other, Amount = "1" };

        Assert.Equal("effects[0].target", Single(rule => WithEffect(rule, other)).Field);
        foreach (var trigger in new[] { RuleTrigger.Hit, RuleTrigger.Hurt, RuleTrigger.Kill })
            Assert.Empty(ErrorsOf(rule => WithEffect(rule with { Trigger = trigger }, other)));
    }

    [Fact]
    public void AnEmptyCondition_IsAlways()
        => Assert.Empty(ErrorsOf(rule => rule with { When = "  " }));

    [Fact]
    public void AnOffRule_RunsNowhere_ATrialOne_OnlyWhereSwitchedOn_ALiveOne_UnlessSwitchedOff()
    {
        IRoom Room(bool? on)
        {
            var room = Substitute.For<IRoom>();
            room.Gameplay = on is { } choice ? RoomGameplay.Default.WithToggle(RuleMechanicRules.ToggleKind, "snack", choice) : RoomGameplay.Default;
            return room;
        }

        Assert.False(Rule(rule => rule with { Status = RuleMechanicStatus.Off }).AppliesTo(Room(true)));
        Assert.False(Rule(rule => rule with { Status = RuleMechanicStatus.Trial }).AppliesTo(Room(null)));
        Assert.True(Rule(rule => rule with { Status = RuleMechanicStatus.Trial }).AppliesTo(Room(true)));
        Assert.True(Rule().AppliesTo(Room(null)));
        Assert.False(Rule().AppliesTo(Room(false)));
    }

    [Fact]
    public void ARoomSwitch_OfARule_SurvivesTheWireForm()
    {
        var gameplay = RoomGameplay.Default.WithToggle(RuleMechanicRules.ToggleKind, "giant-slayer", true);

        Assert.True(RoomGameplay.FromMap(gameplay.ToMap()).ToggleOf(RuleMechanicRules.ToggleKind, "giant-slayer"));
    }
}
