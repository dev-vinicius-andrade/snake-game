using System.Text.Json;
using Domain.Game.Rules;
using Domain.Game.Settings;

namespace Application.Game.Server.Services;

/// <summary>
/// Puts the gameplay config the manager serves onto the running rules. A revision is applied once; a config that does not
/// hold up is refused whole, so the rules never end up half changed. The snake, damage, food, map, spawn and survival rules are read by
/// the game on every call, so a revision changes them from the next one (the size of a map from the next room made).
/// </summary>
public sealed class GameplayApplier(PerkRules perks, PrizeRules prize, RoomLifetimeSettings roomLifetime, WorldEventRules worldEvents, Serilog.ILogger? logger = null,
    Domain.Game.Services.CustomEventCatalog? customEvents = null, LiveSettings<SnakeRulesOptions>? snakeRules = null,
    LiveSettings<MassDamageOptions>? massDamage = null,
    LiveSettings<FoodOptions>? food = null, LiveSettings<RoomMapOptions>? roomMap = null, LiveSettings<SpawnOptions>? spawn = null,
    LiveSettings<SurvivalOptions>? survival = null, LiveSettings<Domain.Game.Keeping.LifeKeepingOptions>? keptLives = null,
    LiveSettings<SkillTreeSettings>? skillTree = null, Domain.Game.Services.RuleMechanicCatalog? ruleMechanics = null,
    LiveSettings<BotOptions>? bots = null, LiveSettings<BotBrainOptions>? botBrain = null)
{
    /// <summary>The revision now in force, or null while the server runs on its own settings.</summary>
    public string? Revision { get; private set; }

    /// <summary>True when a new revision was applied.</summary>
    public bool Apply(string? json)
    {
        var document = Read(json);
        if (document is null || document.Revision == Revision) return false;
        try
        {
            // The picks of each prize and event are not sent, only their ids: settle them from the catalog before the rules take them.
            var config = document.Config.WithRewardsResolved();
            config.EnsureValid();
            perks.Reconfigure(config.Perks, config.PerkTuning);
            prize.Reconfigure(config.Prize);
            roomLifetime.Reconfigure(config.Rooms);
            worldEvents.Reconfigure(config.WorldEvents, config.WorldEventTuning);
            customEvents?.Reconfigure(config.CustomEvents ?? []);
            snakeRules?.Reconfigure(config.SnakeRules);
            massDamage?.Reconfigure(config.MassDamage);
            food?.Reconfigure(config.Food);
            roomMap?.Reconfigure(config.RoomMap);
            spawn?.Reconfigure(config.Spawn);
            survival?.Reconfigure(config.Survival);
            // The grace of a dropped link and the time between steps away; the rest of the manager-side groups is not used here.
            keptLives?.Reconfigure(config.KeptLives);
            skillTree?.Reconfigure(config.SkillTree);
            // Owner-only groups the manager sends to the game servers alone (docs/GAME_SETTINGS.md): the bots and their brain, from the next tick.
            bots?.Reconfigure(config.Bots);
            botBrain?.Reconfigure(config.BotBrain);
            ruleMechanics?.Reconfigure(config);
        }
        catch (ArgumentException exception)
        {
            logger?.Warning(exception, "Gameplay revision {Revision} was refused", document.Revision);
            return false;
        }
        Revision = document.Revision;
        logger?.Information("Gameplay revision {Revision} applied", Revision);
        return true;
    }

    private GameplayDocument? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var document = JsonSerializer.Deserialize<GameplayDocument>(json, GameplayConfig.Json);
            return document is { Config: not null } && !string.IsNullOrEmpty(document.Revision) ? document : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
