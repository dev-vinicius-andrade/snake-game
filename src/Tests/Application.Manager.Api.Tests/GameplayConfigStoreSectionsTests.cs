using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Domain.Game.Rules;

namespace Application.Manager.Api.Tests;

/// <summary>The file store keeps the settings groups (snakeRules, massDamage) across a restart, and saves only on the revision it was asked to.</summary>
public sealed class GameplayConfigStoreSectionsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "snake-sections-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private string StorePath => Path.Combine(_folder, "gameplay.json");

    private static GameplayConfig Tuned(GameplayConfig config) => config with
    {
        SnakeRules = config.SnakeRules with { ShotCostMass = 6, ShotCooldownMilliseconds = 400 },
        MassDamage = config.MassDamage with { HeadShare = 0.3 },
    };

    [Fact]
    public void Update_TheGroupsSurviveARestart()
    {
        var saved = new GameplayConfigStore(StorePath).Update(Tuned(GameplayConfig.Defaults));

        var reloaded = new GameplayConfigStore(StorePath).Current;

        Assert.Equal(saved.Revision, reloaded.Revision);
        Assert.Equal(6, reloaded.Config.SnakeRules.ShotCostMass);
        Assert.Equal(400, reloaded.Config.SnakeRules.ShotCooldownMilliseconds);
        Assert.Equal(0.3, reloaded.Config.MassDamage.HeadShare);
    }

    [Fact]
    public void AFileWrittenBeforeTheGroups_ReadsWithTheirDefaults()
    {
        new GameplayConfigStore(StorePath).Update(GameplayConfig.Defaults);
        var json = JsonDocument.Parse(File.ReadAllText(StorePath)).RootElement;
        var config = json.GetProperty("config").EnumerateObject().Where(property => property.Name is not ("snakeRules" or "massDamage"))
            .ToDictionary(property => property.Name, property => property.Value);
        File.WriteAllText(StorePath, JsonSerializer.Serialize(new { revision = json.GetProperty("revision").GetString(), config }));

        var reloaded = new GameplayConfigStore(StorePath).Current.Config;

        Assert.Equal(JsonSerializer.Serialize(new SnakeRulesOptions()), JsonSerializer.Serialize(reloaded.SnakeRules));
        Assert.Equal(JsonSerializer.Serialize(new MassDamageOptions()), JsonSerializer.Serialize(reloaded.MassDamage));
    }

    [Fact]
    public void UpdateIf_TheRevisionInForce_Saves_AnotherSavesNothing()
    {
        var store = new GameplayConfigStore(StorePath);
        var first = store.Current.Revision;

        var saved = store.UpdateIf(first, Tuned);
        var stale = store.UpdateIf(first, config => config with { SnakeRules = config.SnakeRules with { ShotCostMass = 9 } });

        Assert.NotNull(saved);
        Assert.Null(stale);
        Assert.Equal(6, new GameplayConfigStore(StorePath).Current.Config.SnakeRules.ShotCostMass);
    }

    [Fact]
    public void UpdateIf_AConfigThatDoesNotHoldUp_Throws_AndChangesNothing()
    {
        var store = new GameplayConfigStore();
        var before = store.Current;

        Assert.ThrowsAny<ArgumentException>(() => store.UpdateIf(before.Revision, config => config with { SnakeRules = config.SnakeRules with { MaxLength = -1 } }));

        Assert.Same(before, store.Current);
    }
}
