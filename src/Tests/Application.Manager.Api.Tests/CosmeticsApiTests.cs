using System.Reflection;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Hubs;
using Application.Manager.Api.Rooms;
using Library.Commons.Api.Entities.Requests.Join;
using Library.Commons.Eventbus.RabbitMq.Interfaces;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Eventbus.Payloads;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using RabbitMQ.Client;

namespace Application.Manager.Api.Tests;

/// <summary>Coins and cosmetics through the api of the manager: what a browser and a game server see.</summary>
public sealed class CosmeticsApiTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _store = new(null);
    private readonly MemoryWalletStore _wallets = new();
    private readonly MemoryCosmeticCatalog _catalog;
    private readonly AccountService _accounts;
    private readonly CosmeticsService _cosmetics;
    private readonly AchievementService _achievements;

    public CosmeticsApiTests()
    {
        _catalog = new MemoryCosmeticCatalog(_wallets);
        _catalog.Save(new CosmeticItem("skin-red", CosmeticKinds.Skin, 100, ["#ff0000"], 2, true, new Dictionary<string, string> { ["pt"] = "Vermelho" }));
        _catalog.Save(new CosmeticItem("glow-white", CosmeticKinds.Glow, 30, ["#ffffff"]));
        _catalog.Save(new CosmeticItem("skin-off", CosmeticKinds.Skin, 5, ["#00ff00"], Enabled: false));
        _accounts = new AccountService(_store, AccountThrottles.Create(_time), null, new RecoveryPhrase(), new SecretHasher(1), _time);
        _cosmetics = new CosmeticsService(_wallets, _catalog, _time, () => 0.99, settings: RuleDefaults.NoOffer);
        _achievements = new AchievementService(_store, new FileStatsStore(null), _time, cosmetics: _cosmetics);
    }

    private Registration Register() => _accounts.Register("Vini", 9291, null, "203.0.113.7").Value!;

    private static ControllerContext Context(string? token)
    {
        var http = new DefaultHttpContext();
        if (token is not null) http.Request.Headers.Authorization = $"Bearer {token}";
        return new ControllerContext { HttpContext = http };
    }

    private CosmeticsController Shop(string? token = null) => new(_cosmetics, _accounts) { ControllerContext = Context(token) };

    private static (int Status, JsonElement Body) Read(IActionResult result)
    {
        var answer = Assert.IsAssignableFrom<ObjectResult>(result);
        return (answer.StatusCode ?? StatusCodes.Status200OK, JsonSerializer.SerializeToElement(answer.Value, answer.Value!.GetType(), WebJson));
    }

    private static void AssertError(IActionResult result, int status, string error)
    {
        var (actual, body) = Read(result);
        Assert.Equal((status, error), (actual, body.GetProperty("error").GetString()));
    }

    private static Dictionary<string, long> Of(string key, long value) => new() { [key] = value };

    [Fact]
    public void AReport_GivesCoins_AndSaysHowManyAndTheBalance()
    {
        var account = Register().Account;

        var result = _achievements.Report(account.Id, Guid.NewGuid(), Of(StatKeys.Kills, 1), Of(StatKeys.BestScore, 50));

        var achievements = result.Value!.Ids.Count * RuleDefaults.Coins.PerAchievement;
        var expected = 5 + RuleDefaults.Coins.PerKill + RuleDefaults.Coins.Daily + achievements;
        Assert.Equal(new CoinsEarned(expected, expected, 5 + RuleDefaults.Coins.PerKill, achievements, RuleDefaults.Coins.Daily), result.Value.Coins);
        Assert.Equal(expected, _wallets.Get(account.Id).Coins);
    }

    [Fact]
    public void AReportSentTwice_GivesItsCoinsOnce()
    {
        var account = Register().Account;
        var report = Guid.NewGuid();
        var first = _achievements.Report(account.Id, report, null, Of(StatKeys.BestScore, 50));

        var again = _achievements.Report(account.Id, report, null, Of(StatKeys.BestScore, 50));

        Assert.Null(again.Value!.Coins);
        Assert.Equal(first.Value!.Coins!.Balance, _wallets.Get(account.Id).Coins);
    }

    [Fact]
    public void AReport_StillCounts_WhenTheCoinsCannotBeGiven()
    {
        var account = Register().Account;
        var wallets = Substitute.For<IWalletStore>();
        wallets.Change(default, default!).ReturnsForAnyArgs(_ => throw new InvalidOperationException("no such table"));
        var stats = new FileStatsStore(null);
        var service = new AchievementService(_store, stats, _time, cosmetics: new CosmeticsService(wallets, _catalog, _time, settings: RuleDefaults.NoOffer));

        var result = service.Report(account.Id, Guid.NewGuid(), Of(StatKeys.Kills, 2), null);

        Assert.True(result.Succeeded);
        Assert.Null(result.Value.Coins);
        Assert.Equal(2, stats.Get(account.Id).ValueOf(StatKeys.Kills));
    }

    [Fact]
    public void TheAnswerToAGameServer_HasTheCoins()
    {
        var account = Register().Account;
        var controller = new AccountStatsController(_achievements, _accounts) { ControllerContext = Context(null) };

        var (status, body) = Read(controller.Report(account.Id, new StatsReportRequest { ReportId = Guid.NewGuid(), Maxima = Of(StatKeys.BestScore, 100) }));

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Equal(10 + RuleDefaults.Coins.Daily, body.GetProperty("coins").GetProperty("earned").GetInt64());
        Assert.Equal(10 + RuleDefaults.Coins.Daily, body.GetProperty("coins").GetProperty("balance").GetInt64());
    }

    [Fact]
    public void TheShop_IsForAnyone_AndListsWhatIsOn()
    {
        var (status, body) = Read(Shop().Shop());

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Equal(new[] { "skin-red", "glow-white" }, body.EnumerateArray().Select(item => item.GetProperty("id").GetString()));
        var red = body[0];
        Assert.Equal(("skin", 100, 2, "#ff0000", "Vermelho"), (red.GetProperty("kind").GetString(), red.GetProperty("price").GetInt32(),
            red.GetProperty("step").GetInt32(), red.GetProperty("colors")[0].GetString(), red.GetProperty("names").GetProperty("pt").GetString()));
    }

    [Fact]
    public void AWallet_BuyingAndWearing_NeedASignedInPlayer()
    {
        AssertError(Shop().Wallet(), StatusCodes.Status401Unauthorized, AccountErrors.InvalidToken);
        AssertError(Shop("not-a-token").Buy("skin-red"), StatusCodes.Status401Unauthorized, AccountErrors.InvalidToken);
        AssertError(Shop().Equip(CosmeticKinds.Skin, new EquipRequest { Id = "skin-red" }), StatusCodes.Status401Unauthorized, AccountErrors.InvalidToken);
    }

    [Fact]
    public void APlayer_ReadsItsWallet_Buys_Wears_AndTakesOff()
    {
        var registration = Register();
        _wallets.Change(registration.Account.Id, wallet => wallet with { Coins = 120 });
        var shop = Shop(registration.Token);

        var (_, bought) = Read(shop.Buy("skin-red"));
        var (_, worn) = Read(shop.Equip(CosmeticKinds.Skin, new EquipRequest { Id = "skin-red" }));
        var (_, wallet) = Read(shop.Wallet());
        var (_, off) = Read(shop.Equip(CosmeticKinds.Skin, null));

        Assert.Equal(20, bought.GetProperty("coins").GetInt64());
        Assert.Equal("skin-red", worn.GetProperty("equipped").GetProperty("skin").GetString());
        Assert.Equal(new[] { "skin-red" }, wallet.GetProperty("owned").EnumerateArray().Select(id => id.GetString()));
        Assert.Empty(off.GetProperty("equipped").EnumerateObject());
    }

    [Fact]
    public void Refusals_HaveTheirOwnStatus()
    {
        var registration = Register();
        _wallets.Change(registration.Account.Id, wallet => (wallet with { Coins = 10 }).WithOwned("skin-red"));
        var shop = Shop(registration.Token);

        AssertError(shop.Buy("no-such"), StatusCodes.Status404NotFound, CosmeticErrors.NotFound);
        AssertError(shop.Buy("skin-red"), StatusCodes.Status409Conflict, CosmeticErrors.AlreadyOwned);
        AssertError(shop.Buy("glow-white"), StatusCodes.Status409Conflict, CosmeticErrors.NotEnoughCoins);
        AssertError(shop.Equip(CosmeticKinds.Glow, new EquipRequest { Id = "glow-white" }), StatusCodes.Status409Conflict, CosmeticErrors.NotOwned);
        AssertError(shop.Equip("hat", new EquipRequest { Id = "skin-red" }), StatusCodes.Status400BadRequest, CosmeticErrors.InvalidKind);
    }

    [Fact]
    public void AJoin_OfASignedInPlayer_TellsTheGameServersWhatItWears_AndAGuestWearsNothing()
    {
        var registration = Register();
        _wallets.Change(registration.Account.Id, wallet => wallet.WithOwned("skin-red").WithOwned("glow-white")
            .WithEquipped(CosmeticKinds.Skin, "skin-red").WithEquipped(CosmeticKinds.Glow, "glow-white").WithEquipped(CosmeticKinds.Background, "bg")
            .WithEquipped(CosmeticKinds.Trail, "trail-x").WithEquipped(CosmeticKinds.Eyes, "eyes-x"));
        var publisher = Substitute.For<IEventbusPublisher<IBasicProperties>>();
        JoinController Join(string? token) => new(new JsonSerializerOptions(), publisher, Substitute.For<IHubContext<ManagerHub>>(), new RoomRegistry(_time), _accounts, _cosmetics)
        {
            ControllerContext = Context(token),
        };

        Join(registration.Token).Join(new JoinRequest { Id = "c1", Nickname = "x" });
        Join(null).Join(new JoinRequest { Id = "c2", Nickname = "ana" });

        var published = publisher.ReceivedCalls().SelectMany(call => call.GetArguments()).OfType<PlayerJoinPayload>().ToList();
        Assert.Equal(("skin-red", "glow-white", "eyes-x,trail-x"), (published[0].Skin, published[0].Glow, published[0].Wears));
        Assert.Equal(((string?)null, (string?)null, (string?)null), (published[1].Skin, published[1].Glow, published[1].Wears));
    }

    [Fact]
    public void TheAccountsOfBots_ComeWithWhatTheyWear_AndNothingElseAboutThem()
    {
        var bots = new BotAccountService(_store, _time);
        var luca = bots.Ensure(["luca_07"]).Accounts["luca_07"];
        _wallets.Change(luca, wallet => wallet.WithOwned("skin-red").WithEquipped(CosmeticKinds.Skin, "skin-red"));

        var answer = Assert.IsType<JsonResult>(new BotAccountsController(bots, _cosmetics).Ensure(new AccountNamesRequest { Names = ["luca_07", "Mari"] }));

        var listed = JsonSerializer.SerializeToElement(answer.Value, WebJson).GetProperty("bots").EnumerateArray().ToList();
        Assert.Equal(new[] { "accountId", "glow", "name", "skills", "skin", "wears" }, listed[0].EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal("skin-red", listed.Single(bot => bot.GetProperty("name").GetString() == "luca_07").GetProperty("skin").GetString());
        Assert.Equal(JsonValueKind.Null, listed.Single(bot => bot.GetProperty("name").GetString() == "Mari").GetProperty("skin").ValueKind);
    }
}

public sealed class AdminCosmeticsControllerTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly MemoryWalletStore _wallets = new();
    private readonly MemoryCosmeticCatalog _catalog;

    public AdminCosmeticsControllerTests() => _catalog = new MemoryCosmeticCatalog(_wallets);

    private static CosmeticRequest Request(string? kind = CosmeticKinds.Skin, int price = 50, string color = "#ff8800", bool enabled = true) => new()
    {
        Kind = kind, Price = price, Colors = [color], Step = 1, Enabled = enabled, Names = new Dictionary<string, string> { ["en"] = "Orange", ["pt"] = " " },
    };

    private static int Status(IActionResult result) => Assert.IsAssignableFrom<IStatusCodeActionResult>(result).StatusCode!.Value;

    private static string ErrorOf(IActionResult result)
        => JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<ObjectResult>(result).Value, WebJson).GetProperty("error").GetString()!;

    [Fact]
    public void TheController_IsForAdminsOnly()
        => Assert.NotNull(typeof(AdminCosmeticsController).GetCustomAttribute<AdminAuth>());

    [Fact]
    public void List_GivesEveryCosmeticEvenSwitchedOffOnes_TheKinds_AndWhetherTheyCanBeChanged()
    {
        _catalog.Save(new CosmeticItem("on", CosmeticKinds.Skin, 1, ["#ffffff"]));
        _catalog.Save(new CosmeticItem("off", CosmeticKinds.Glow, 2, ["#ffffff"], Enabled: false));

        var body = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(new AdminCosmeticsController(_catalog).List()).Value, WebJson);

        Assert.Equal(new[] { "on", "off" }, body.GetProperty("cosmetics").EnumerateArray().Select(item => item.GetProperty("id").GetString()));
        Assert.Equal(CosmeticKinds.All, body.GetProperty("kinds").EnumerateArray().Select(kind => kind.GetString()));
        Assert.True(body.GetProperty("writable").GetBoolean());
    }

    [Fact]
    public void Put_AddsOrChanges_AndLeavesOutANameLeftEmpty()
    {
        var controller = new AdminCosmeticsController(_catalog);

        Assert.Equal(StatusCodes.Status200OK, Status(controller.Put("skin-orange", Request())));
        Assert.Equal(StatusCodes.Status200OK, Status(controller.Put("skin-orange", Request(price: 75, enabled: false))));

        var saved = Assert.Single(_catalog.All());
        Assert.Equal((75, false), (saved.Price, saved.Enabled));
        Assert.Equal(new[] { "en" }, saved.Names!.Keys);
    }

    [Fact]
    public void Put_RefusesWhatTheRulesRefuse_AndAChangeOfKind()
    {
        var controller = new AdminCosmeticsController(_catalog);
        controller.Put("skin-orange", Request());

        Assert.Equal(CosmeticErrors.InvalidId, ErrorOf(controller.Put("Bad Id", Request())));
        Assert.Equal(CosmeticErrors.InvalidColors, ErrorOf(controller.Put("skin-dark", Request(color: "#050505"))));
        Assert.Equal(CosmeticErrors.InvalidKind, ErrorOf(controller.Put("skin-orange", Request(kind: CosmeticKinds.Glow))));
        Assert.Equal(StatusCodes.Status200OK, Status(controller.Put("skin-orange", Request(kind: null))));
    }

    [Fact]
    public void Put_AndDelete_AreRefused_WhenTheCatalogueIsTheCode()
    {
        var controller = new AdminCosmeticsController(new CodeCosmeticCatalog());

        Assert.Equal((StatusCodes.Status409Conflict, CosmeticErrors.ReadOnly), (Status(controller.Put("skin-orange", Request())), ErrorOf(controller.Put("skin-orange", Request()))));
        Assert.Equal(CosmeticErrors.ReadOnly, ErrorOf(controller.Delete("skin-crimson")));
    }

    [Fact]
    public void Delete_RemovesOneNobodyOwns_AndRefusesOneSomebodyOwns()
    {
        var controller = new AdminCosmeticsController(_catalog);
        controller.Put("skin-orange", Request());
        controller.Put("skin-other", Request());
        _wallets.Change(Guid.NewGuid(), wallet => wallet.WithOwned("skin-orange"));

        Assert.Equal(StatusCodes.Status204NoContent, Status(controller.Delete("skin-other")));
        Assert.Equal((StatusCodes.Status409Conflict, CosmeticErrors.InUse), (Status(controller.Delete("skin-orange")), ErrorOf(controller.Delete("skin-orange"))));
        Assert.Equal(StatusCodes.Status404NotFound, Status(controller.Delete("no-such")));
    }
}
