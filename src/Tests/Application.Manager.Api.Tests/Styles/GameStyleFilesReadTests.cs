using System.Text.Json;
using System.Text.Json.Nodes;
using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Application.Manager.Api.Tests.Styles;

/// <summary>A style file checked as the manager checks it (docs/GAME_STYLES.md): the format, the id as the file name, the names, every setting and rule.</summary>
public sealed class GameStyleFilesReadTests
{
    private static GameStyleEntry Read(string id, Action<JsonObject> edit, string? fileName = null)
        => GameStyleFiles.Read(fileName ?? id + ".json", GameStyleTestFiles.Style(id, edit: edit));

    [Fact]
    public void AValidStyle_IsRead_WithItsSettingsByTheSchemasSpelling_AndItsRules()
    {
        var entry = GameStyleFiles.Read("wild.json", GameStyleTestFiles.Style("wild",
            new Dictionary<string, object> { ["SNAKERULES.shotCostMass"] = 3, ["bots.targetSnakes"] = 12 }, [RuleMechanicSamples.GiantSlayer() with { Version = 7 }]), "s1");

        Assert.True(entry.Valid, string.Join(" ", entry.Errors.Select(error => $"{error.Key}: {error.Message}")));
        Assert.Equal(("wild", "s1", "Name", "Nome"), (entry.Id, entry.Sha, entry.Name.En, entry.Name.Pt));
        Assert.Equal(["snakeRules.shotCostMass", "bots.targetSnakes"], entry.Style!.Settings.Keys);
        Assert.Equal(1, entry.Style.RuleMechanics.Single().Version);
    }

    [Theory]
    [InlineData("format", "\"snake-game-settings\"", "format")]
    [InlineData("version", "2", "version")]
    [InlineData("id", "\"other\"", "id")]
    [InlineData("settings", "[]", "settings")]
    [InlineData("ruleMechanics", "{}", "ruleMechanics")]
    [InlineData("extra", "1", "extra")]
    public void AWrongField_IsAnErrorOnIt(string field, string json, string key)
    {
        var entry = Read("wild", document => document[field] = JsonNode.Parse(json));

        Assert.False(entry.Valid);
        Assert.Null(entry.Style);
        Assert.Contains(entry.Errors, error => error.Key == key);
    }

    [Fact]
    public void TheIdMustBeTheFileName_AndAFileNameThatIsNoIdIsAnError()
    {
        Assert.Contains(GameStyleFiles.Read("Wild.json", GameStyleTestFiles.Style("Wild")).Errors, error => error.Key == "id" && error.Message.Contains("file name"));
        Assert.Contains(GameStyleFiles.Read("export.json", GameStyleTestFiles.Style("export")).Errors, error => error.Key == "id");
        Assert.Contains(GameStyleFiles.Read("a.json", GameStyleTestFiles.Style("a")).Errors, error => error.Key == "id");
        Assert.True(GameStyleFiles.Read("big-maps-2.json", GameStyleTestFiles.Style("big-maps-2")).Valid);
    }

    [Theory]
    [InlineData("{\"en\":\"Wild\"}", "name.pt")]
    [InlineData("{\"en\":\"\",\"pt\":\"Selvagem\"}", "name.en")]
    [InlineData("{\"en\":\"<b>Wild</b>\",\"pt\":\"Selvagem\"}", "name.en")]
    [InlineData("{\"en\":\"Wild\",\"pt\":\"Selvagem\",\"fr\":\"Sauvage\"}", "name.fr")]
    [InlineData("\"Wild\"", "name")]
    public void TheName_IsGivenInEnglishAndPortuguese_PlainText(string name, string key)
    {
        var entry = Read("wild", document => document["name"] = JsonNode.Parse(name));

        Assert.Contains(entry.Errors, error => error.Key == key);
    }

    [Fact]
    public void TheDescription_IsOptional_AndAtMost500Characters()
    {
        Assert.True(Read("wild", document => document.Remove("description")).Valid);
        Assert.Contains(Read("wild", document => document["description"] = new JsonObject { ["en"] = new string('a', 501) }).Errors,
            error => error.Key == "description.en");
    }

    [Fact]
    public void AnUnknownSetting_ATwiceGivenOne_AndAValueOutOfRange_AreErrorsOnTheirKeys()
    {
        var unknown = Read("wild", document => document["settings"] = new JsonObject { ["snakeRules.nothing"] = 1 });
        var twice = Read("wild", document => document["settings"] = JsonNode.Parse("{\"snakeRules.shotCostMass\":2,\"snakerules.shotcostmass\":3}"));
        var range = Read("wild", document => document["settings"] = new JsonObject { ["snakeRules.shotCostMass"] = -1 });
        var formula = Read("wild", document => document["settings"] = new JsonObject { ["snakeRules.shotCostFormula"] = "mas +" });

        Assert.Equal(("snakeRules.nothing", GameSettingsService.UnknownSetting), (unknown.Errors.Single().Key, unknown.Errors.Single().Message));
        Assert.Contains(twice.Errors, error => error.Message.Contains("twice"));
        Assert.Equal("snakeRules.shotCostMass", range.Errors.Single().Key);
        Assert.Equal("snakeRules.shotCostFormula", formula.Errors.Single().Key);
    }

    [Fact]
    public void ARuleThatDoesNotHoldUp_OrHasAFieldARuleDoesNotHave_IsAnError()
    {
        var bad = RuleMechanicSamples.GiantSlayer() with { When = "nothing >" };
        var badRule = GameStyleFiles.Read("wild.json", GameStyleTestFiles.Style("wild", rules: [bad]));
        var twice = GameStyleFiles.Read("wild.json", GameStyleTestFiles.Style("wild", rules: [RuleMechanicSamples.GiantSlayer(), RuleMechanicSamples.GiantSlayer()]));
        var field = Read("wild", document => document["ruleMechanics"] = JsonNode.Parse("[{\"id\":\"x-y\",\"trigger\":\"Eat\",\"colour\":\"red\",\"effects\":[]}]"));
        var tooMany = Read("wild", document => document["ruleMechanics"] = new JsonArray(Enumerable.Range(0, RuleMechanicLimits.MaxRules + 1).Select(_ => (JsonNode)new JsonObject()).ToArray()));

        Assert.Contains(badRule.Errors, error => error.Key == GameSettingsService.RuleMechanicsKey && error.Message.Contains("when"));
        Assert.NotEmpty(twice.Errors);
        Assert.Contains(field.Errors, error => error.Key == "ruleMechanics[0]" && error.Message.Contains("colour"));
        Assert.Contains(tooMany.Errors, error => error.Message.Contains($"at most {RuleMechanicLimits.MaxRules}"));
    }

    [Fact]
    public void ARuleThatReadsASetting_IsCheckedWithTheStylesValue_NotTheDefault()
    {
        // A gift of shotCostMass * 50 holds at the default (1 → 50) and not with the style's 5 (250 > 200).
        var gift = new RuleMechanicDefinition
        {
            Id = "cost-gift", Trigger = RuleTrigger.Eat, Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Amount = "snakeRules.shotCostMass * 50" }],
        };

        Assert.True(GameStyleFiles.Read("gift.json", GameStyleTestFiles.Style("gift", rules: [gift])).Valid);
        Assert.False(GameStyleFiles.Read("gift.json", GameStyleTestFiles.Style("gift", new Dictionary<string, object> { ["snakeRules.shotCostMass"] = 5 }, [gift])).Valid);
    }

    [Fact]
    public void AFileLargerThanTheLimit_OrNotJson_OrNotAnObject_IsNotRead()
    {
        Assert.Contains("larger than", GameStyleFiles.Read("big.json", new string(' ', GameStyleFiles.MaxBytes + 1)).Errors.Single().Message);
        Assert.Contains("not JSON", GameStyleFiles.Read("bad.json", "{").Errors.Single().Message);
        Assert.Contains("JSON object", GameStyleFiles.Read("bad.json", "[]").Errors.Single().Message);
        Assert.Equal("bad", GameStyleFiles.Read("bad.json", "[]").Name.En);
    }

    [Fact]
    public void Write_ThenRead_GivesTheSameValuesAndRules_WithoutVersions()
    {
        var values = GameSettings.Defaults.ToDictionary(pair => pair.Key, pair => pair.Value);
        values["snakeRules.shotCostMass"] = 3L;
        values["massDamage.bodyShare"] = 0.11;
        values["snakeRules.shotCostFormula"] = "max(shotCostMass, floor(mass * shotCostShare + 1e-9)) + (mass < 10)";

        var text = GameStyleFiles.Write("round-trip", new GameStyleText("Round trip", "Ida e volta"), new GameStyleText("", ""), values,
            [RuleMechanicSamples.GiantSlayer() with { Version = 4 }]);
        var entry = GameStyleFiles.Read("round-trip.json", text);

        Assert.True(entry.Valid, string.Join(" ", entry.Errors.Select(error => $"{error.Key}: {error.Message}")));
        Assert.DoesNotContain("\"version\": 4", text);
        Assert.Contains("(mass < 10)", text);
        Assert.EndsWith("}\n", text);
        Assert.DoesNotContain("\r", text);
        Assert.Equal(GameSettings.Schema.Select(setting => setting.Key), entry.Style!.Settings.Keys);
        var config = GameSettings.Apply(GameplayConfig.Defaults, entry.Style.Settings.Select(pair => new SettingChange(pair.Key, pair.Value)).ToList());
        Assert.Equal(values.Select(pair => (pair.Key, GameSettingsService.Text(pair.Value))).OrderBy(pair => pair.Key),
            GameSettings.Read(config).Select(pair => (pair.Key, GameSettingsService.Text(pair.Value))).OrderBy(pair => pair.Key));
        Assert.Equal(JsonSerializer.Serialize(RuleMechanicSamples.GiantSlayer() with { Version = 1 }, GameplayConfig.Json),
            JsonSerializer.Serialize(entry.Style.RuleMechanics.Single(), GameplayConfig.Json));
    }
}
