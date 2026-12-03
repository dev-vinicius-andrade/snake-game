using System.Text;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Accounts;
using Domain.Game.Keeping;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The manager-side settings groups (docs/GAME_SETTINGS.md; docs/research/CONFIG_ENGINE.md, phase 4): progression, coins, kept lives, bot careers and
/// cosmetic drops are read from the gameplay config at each request, so a change through the game settings counts from the next one; bot careers are the
/// owner's only, in the settings and in the whole config alike.
/// </summary>
public sealed class ManagerSettingsTests
{
    private static readonly GameSettingsActor Admin = new(GameSettingsChannels.Admin, "admin");

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly GameplayConfigStore _store = new();
    private readonly AccountSettings _settings;
    private readonly GameSettingsService _service;

    public ManagerSettingsTests()
    {
        _settings = new AccountSettings(_store);
        _service = new GameSettingsService(_store);
    }

    private void Change(string key, object value, bool isOwner = false)
    {
        var outcome = _service.Change([new SettingChange(key, JsonSerializer.SerializeToElement(value))], _store.Current.Revision, Admin, isOwner);
        Assert.Equal(GameSettingsStatus.Saved, outcome.Status);
    }

    private static Dictionary<string, long> Of(params (string Key, long Value)[] values) => values.ToDictionary(value => value.Key, value => value.Value);

    // Defaults: the numbers the manager had before they were settings.

    [Fact]
    public void Defaults_GiveTheOldExperience_Levels_AndCoins()
    {
        Assert.Equal(400, XpRules.ForLife(Of((StatKeys.Kills, 500))));
        Assert.Equal(15 + 30 + 35 + 15, XpRules.ForLife(Of((StatKeys.Foods, 71), (StatKeys.Kills, 1), (StatKeys.Bounties, 1), (StatKeys.PlaySeconds, 185))));
        Assert.Equal(new long[] { 0, 100, 300, 600, 1000 }, Enumerable.Range(1, 5).Select(level => XpRules.XpToReach(level)));
        Assert.Equal(43_500, XpRules.XpToReach(30));
        Assert.Equal(30, XpRules.LevelOf(1_000_000));
        Assert.Equal(60, CoinRules.ForLife(Of((StatKeys.Kills, 500)), null));
        Assert.Equal(10 + 2 + 5 + 3 + 3, CoinRules.ForLife(Of((StatKeys.Kills, 1), (StatKeys.Bounties, 1), (StatKeys.Foods, 60), (StatKeys.PlaySeconds, 95)),
            Of((StatKeys.BestScore, 100))));
        Assert.Equal(new KeptLifeService(new MemoryKeptLifeStore()).KeepFor(KeptLifeKinds.Dropped), TimeSpan.FromMinutes(10));
        Assert.Equal(new KeptLifeService(new MemoryKeptLifeStore()).KeepFor(KeptLifeKinds.Paused), TimeSpan.FromHours(24));
    }

    // A change counts from the next request.

    [Fact]
    public void Progression_AChangedDailyAndLevelStep_CountFromTheNextReport()
    {
        var progression = new ProgressionService(new MemoryProgressStore(), _time, _settings);
        var account = Guid.NewGuid();
        Assert.Equal(100 + 15, progression.Earn(account, Of((StatKeys.Kills, 1)), 0).Earned);

        Change("progression.perKill", 40);
        Change("progression.xpPerLevelStep", 50);

        _time.Advance(TimeSpan.FromDays(1));
        var next = progression.Earn(account, Of((StatKeys.Kills, 1)), 0);
        Assert.Equal(100 + 40, next.Earned);
        // 50 a step: level 3 at 150, level 4 at 300.
        Assert.Equal(new Standing(255, 3, 105, 150), next.Standing);
        Assert.Equal(3, progression.LevelsOf([account])[account]);
    }

    [Fact]
    public void Progression_AChangedFormula_MovesEveryAccountToTheLevelItsExperienceNowMakes()
    {
        var progression = new ProgressionService(new MemoryProgressStore(), _time, _settings);
        var account = Guid.NewGuid();
        progression.Earn(account, null, 2);
        Assert.Equal(3, progression.StandingOf(account).Level);

        Change("progression.xpToReachFormula", "1000 * (level - 1)");

        Assert.Equal(new Standing(300, 1, 300, 1000), progression.StandingOf(account));
    }

    [Fact]
    public void Coins_AChangedDailyAndOffer_CountFromTheNextReportAndLookAtTheShop()
    {
        var catalog = new MemoryCosmeticCatalog();
        catalog.Save(new CosmeticItem("skin-red", CosmeticKinds.Skin, 100, ["#ff0000"]));
        var cosmetics = new CosmeticsService(new MemoryWalletStore(), catalog, _time, () => 0.99, settings: _settings);
        var player = new Account(Guid.NewGuid(), "Vini", 9291, Account.NoPhrase, _time.GetUtcNow(), []);
        Assert.Equal(70, cosmetics.Shop().Single().Price);

        Change("coins.daily", 50);
        Change("coins.perKill", 4);
        Change("coins.offerPercent", 0);

        var earned = cosmetics.Earn(player, Of((StatKeys.Kills, 1)), null, unlocked: 0);
        Assert.Equal((4L, 50L), (earned.Life, earned.Daily));
        Assert.Equal(100, cosmetics.Shop().Single().Price);
        Assert.Null(cosmetics.Offer());
    }

    [Fact]
    public void KeptLives_AChangedKeepTime_CountsForTheNextLifeKept()
    {
        var kept = new KeptLifeService(new MemoryKeptLifeStore(), _settings, time: _time);
        var device = "d:" + KeptLifeRules.HashKey("Abc_def-0123456789ABCDEFGHIJKLMNOPQRSTUVWXY");
        var life = KeptLifeCodec.Write(new KeptLife { Score = 240, FoodsEaten = 12 });

        Change("keptLives.keepMinutes", 30);
        Assert.Null(kept.Keep(new KeptLifeDeposit(device, KeptLifeRules.OpenOrigin, KeptLifeKinds.Dropped, life, null, null)));

        Assert.Equal(_time.GetUtcNow().AddMinutes(30), kept.Waiting(device)!.KeptUntil);
        Assert.Equal(30, kept.Options.KeepMinutes);
    }

    [Fact]
    public void BotCareer_ChangedByTheOwner_CountsAtTheNextReport()
    {
        var career = new BotCareer(_settings);
        var stats = AccountStats.Empty.With(StatsReport.TryCreate(Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = 1 },
            new Dictionary<string, long> { [StatKeys.BestScore] = 5000 })!, _time.GetUtcNow(), []).Stats;
        var bot = Guid.NewGuid();
        Assert.True(career.IsOver(bot, stats));

        Change("botCareer.enabled", false, isOwner: true);

        Assert.False(career.IsOver(bot, stats));
    }

    [Fact]
    public void CosmeticDrops_SwitchedOn_AreMadeAtTheNextLook_AndShownByTheAdminPage()
    {
        var catalog = new MemoryCosmeticCatalog();
        var drops = new CosmeticDrops(catalog, _time, _settings);
        Assert.Equal(0, drops.Make());

        Change("cosmeticDrops.enabled", true);
        Change("cosmeticDrops.perDay", 5);

        Assert.Equal(6, drops.Make());
        var list = new AdminCosmeticsController(catalog, _settings, _time).List();
        var body = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(list).Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.True(body.GetProperty("drops").GetProperty("enabled").GetBoolean());
        Assert.Equal(5, body.GetProperty("drops").GetProperty("perDay").GetInt32());
    }

    // Bot careers never leave the manager but to the owner.

    private static ControllerContext Context(bool isOwner)
    {
        var http = new DefaultHttpContext();
        if (!isOwner) http.Items[AdminAuth.AccountItem] = Guid.NewGuid();
        return new ControllerContext { HttpContext = http };
    }

    private static string Text(IActionResult result)
    {
        var json = Assert.IsType<JsonResult>(result);
        return JsonSerializer.Serialize(json.Value, json.SerializerSettings as JsonSerializerOptions ?? GameplayConfig.Json);
    }

    [Fact]
    public void TheConfigTheGameServersFetch_HasNoBotCareer_ButTheGroupsTheyUse()
    {
        var text = Text(new GameplayController(_store).Get());

        Assert.DoesNotContain("botCareer", text, StringComparison.OrdinalIgnoreCase);
        var document = JsonSerializer.Deserialize<GameplayDocument>(text, GameplayConfig.Json)!;
        Assert.Equal(_store.Current.Revision, document.Revision);
        Assert.Equal(new LifeKeepingOptions(), document.Config.KeptLives);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheWholeConfigOnTheAdminPage_HasTheBotCareer_ForTheOwnerOnly(bool isOwner)
    {
        var controller = new AdminGameplayController(_store) { ControllerContext = Context(isOwner) };

        var text = Text(controller.Get());

        Assert.Equal(isOwner, text.Contains("\"botCareer\"", StringComparison.Ordinal));
        Assert.Contains("\"keptLives\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWholeConfigSave_ByAnyone_TheOwnerToo_LeavesTheBotCareerAsItWas()
    {
        Change("botCareer.maxGames", 50, isOwner: true);
        var sent = JsonSerializer.Serialize(_store.Current.Config with { BotCareer = new BotCareerOptions { MaxGames = 5 } }, GameplayConfig.Json);
        var admin = new AdminGameplayController(_store) { ControllerContext = Context(isOwner: false) };
        admin.ControllerContext.HttpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(sent));

        var saved = Text(await admin.Put());

        Assert.Equal(50, _store.Current.Config.BotCareer.MaxGames);
        Assert.DoesNotContain("botCareer", saved, StringComparison.OrdinalIgnoreCase);

        var owner = new AdminGameplayController(_store) { ControllerContext = Context(isOwner: true) };
        owner.ControllerContext.HttpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(sent));
        await owner.Put();
        // The settings groups change through the game settings only (validated, logged): never by a whole-config save.
        Assert.Equal(50, _store.Current.Config.BotCareer.MaxGames);
    }
}
