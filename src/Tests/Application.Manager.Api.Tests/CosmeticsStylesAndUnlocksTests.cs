using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>Styles, the kinds others see besides skin and glow, cosmetics an achievement gives, and the offer of the day (docs/COSMETICS.md).</summary>
public sealed class CosmeticsStylesAndUnlocksTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static readonly AchievementDefinition Slayer = new("slayer", "icon", StatKeys.Kills, 1);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly MemoryWalletStore _wallets = new();
    private readonly MemoryCosmeticCatalog _catalog = new();
    private readonly FileStatsStore _stats = new(null);
    private readonly Account _player;
    private readonly Account _bot;

    public CosmeticsStylesAndUnlocksTests()
    {
        _player = new Account(Guid.NewGuid(), "Vini", 9291, Account.NoPhrase, _time.GetUtcNow(), []);
        _bot = new Account(Guid.NewGuid(), "luca_07", 1, Account.NoPhrase, _time.GetUtcNow(), [], IsBot: true);
        _catalog.Save(new CosmeticItem("skin-red", CosmeticKinds.Skin, 100, ["#ff0000"]));
        _catalog.Save(new CosmeticItem("eyes-one", CosmeticKinds.Eyes, 200, ["#ffffff"], Style: CosmeticStyles.Cyclops));
        _catalog.Save(new CosmeticItem("trail-white", CosmeticKinds.Trail, 300, ["#ffffff"]));
        _catalog.Save(new CosmeticItem("burst-white", CosmeticKinds.Burst, 400, ["#ffffff"]));
        _catalog.Save(new CosmeticItem("skin-slayer", CosmeticKinds.Skin, 0, ["#ff4d4d"], UnlockedBy: "slayer"));
    }

    private CosmeticsService Service(int offerPercent = 0, double roll = 0.99) => new(_wallets, _catalog, _time, () => roll, _stats, RuleDefaults.Offer(offerPercent));

    private void Give(Account account, long coins) => _wallets.Change(account.Id, wallet => wallet with { Coins = wallet.Coins + coins });

    private void Unlock(Account account)
        => _stats.Apply(account.Id, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Kills] = 1 }, null, _time.GetUtcNow(), [Slayer]);

    private static CosmeticItem Item(string kind, string? style = null, string? unlockedBy = null, string[]? colors = null)
        => new("new-one", kind, 10, colors ?? (kind == CosmeticKinds.Background ? ["#101010", "#202020"] : ["#ff8800"]), Style: style, UnlockedBy: unlockedBy);

    [Theory]
    [InlineData(CosmeticKinds.Skin, CosmeticStyles.Flow)]
    [InlineData(CosmeticKinds.Skin, CosmeticStyles.Gradient)]
    [InlineData(CosmeticKinds.Background, CosmeticStyles.Lines)]
    [InlineData(CosmeticKinds.Background, CosmeticStyles.Cross)]
    [InlineData(CosmeticKinds.Background, CosmeticStyles.None)]
    [InlineData(CosmeticKinds.Eyes, CosmeticStyles.Cyclops)]
    [InlineData(CosmeticKinds.Eyes, CosmeticStyles.Visor)]
    [InlineData(CosmeticKinds.Trail, null)]
    [InlineData(CosmeticKinds.Burst, null)]
    public void AStyleOfItsKind_AndThePlainOne_AreAccepted(string kind, string? style)
        => Assert.Null(CosmeticRules.Validate(Item(kind, style)));

    [Theory]
    [InlineData(CosmeticKinds.Skin, CosmeticStyles.Lines)]
    [InlineData(CosmeticKinds.Glow, CosmeticStyles.Flow)]
    [InlineData(CosmeticKinds.Trail, CosmeticStyles.Visor)]
    [InlineData(CosmeticKinds.Eyes, "hat")]
    public void AStyleOfAnotherKind_OrOfNone_IsRefused(string kind, string style)
        => Assert.Equal(CosmeticErrors.InvalidStyle, CosmeticRules.Validate(Item(kind, style)));

    [Theory]
    [InlineData(CosmeticKinds.Eyes)]
    [InlineData(CosmeticKinds.Trail)]
    [InlineData(CosmeticKinds.Burst)]
    public void WhatOthersSee_MustBeBrightEnough_WhateverItsKind(string kind)
        => Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(Item(kind, colors: ["#101010"])));

    [Fact]
    public void TheAchievementThatGivesACosmetic_MustBeAnId()
    {
        Assert.Null(CosmeticRules.Validate(Item(CosmeticKinds.Skin, unlockedBy: "first-blood")));
        Assert.Equal(CosmeticErrors.InvalidUnlock, CosmeticRules.Validate(Item(CosmeticKinds.Skin, unlockedBy: "Not An Id")));
        Assert.Equal(CosmeticErrors.InvalidUnlock, CosmeticRules.Validate(Item(CosmeticKinds.Skin, unlockedBy: new string('a', CosmeticRules.MaxUnlock + 1))));
    }

    [Fact]
    public void WhatTheBuiltInCosmeticsAreUnlockedBy_AreAchievementsOfTheGame()
        => Assert.All(Cosmetics.Defaults.Where(item => item.IsLocked),
            item => Assert.Contains(Achievements.Defaults, achievement => achievement.Id == item.UnlockedBy));

    [Fact]
    public void WornBy_SaysTheOtherKindsAsOneList_InTheOrderOfTheKinds_AndNothingWhenNoneIsWorn()
    {
        var service = Service();
        _wallets.Change(_player.Id, wallet => wallet.WithEquipped(CosmeticKinds.Skin, "skin-red"));
        Assert.Equal(new Worn("skin-red", null), service.WornBy(_player.Id));

        _wallets.Change(_player.Id, wallet => wallet.WithEquipped(CosmeticKinds.Burst, "burst-white").WithEquipped(CosmeticKinds.Eyes, "eyes-one")
            .WithEquipped(CosmeticKinds.Background, "bg"));

        Assert.Equal(new Worn("skin-red", null, "eyes-one,burst-white"), service.WornBy(_player.Id));
    }

    [Fact]
    public void ACosmeticAnAchievementGives_CannotBeBought()
    {
        Give(_player, 1000);

        var bought = Service().Buy(_player.Id, "skin-slayer");

        Assert.Equal(CosmeticErrors.Locked, bought.Error);
        Assert.Equal(1000, Service().WalletOf(_player.Id).Coins);
    }

    [Fact]
    public void WhoUnlockedTheAchievement_OwnsTheCosmetic_AlsoWhenItWasUnlockedBeforeTheCosmeticExisted_AndCanWearIt()
    {
        var service = Service();
        Assert.DoesNotContain("skin-slayer", service.WalletOf(_player.Id).Owned);

        Unlock(_player);

        Assert.Contains("skin-slayer", service.WalletOf(_player.Id).Owned);
        Assert.True(service.Equip(_player.Id, CosmeticKinds.Skin, "skin-slayer").Succeeded);
    }

    [Fact]
    public void TheLifeThatUnlocksTheAchievement_GivesTheCosmeticAtOnce()
    {
        Unlock(_player);

        Service().Earn(_player, null, null, 1);

        Assert.Contains("skin-slayer", _wallets.Get(_player.Id).Owned);
    }

    [Fact]
    public void WithoutStats_NothingIsEverGiven_AndASwitchedOffOneIsNotGiven()
    {
        Unlock(_player);
        Assert.DoesNotContain("skin-slayer", new CosmeticsService(_wallets, _catalog, _time, settings: RuleDefaults.NoOffer).WalletOf(_player.Id).Owned);

        _catalog.Save(new CosmeticItem("skin-slayer", CosmeticKinds.Skin, 0, ["#ff4d4d"], Enabled: false, UnlockedBy: "slayer"));

        Assert.DoesNotContain("skin-slayer", Service().WalletOf(_player.Id).Owned);
    }

    [Fact]
    public void ABot_BuysTheOtherKindsToo_ButNeverWhatAnAchievementGives()
    {
        Give(_bot, 120);
        _catalog.Save(new CosmeticItem("skin-red", CosmeticKinds.Skin, 5000, ["#ff0000"]));
        _catalog.Save(new CosmeticItem("eyes-one", CosmeticKinds.Eyes, 100, ["#ffffff"]));

        Service(roll: 0).Earn(_bot, null, new Dictionary<string, long> { [StatKeys.BestScore] = 10 }, 0);

        var wallet = _wallets.Get(_bot.Id);
        Assert.Equal(["eyes-one"], wallet.Owned);
        Assert.Equal("eyes-one", wallet.Equipped[CosmeticKinds.Eyes]);
    }

    [Fact]
    public void TheOfferOfTheDay_IsOneOfWhatIsSold_TheNextOneEachDay_AndNeverWhatAnAchievementGives()
    {
        var shop = _catalog.All();
        var day = new DateOnly(2026, 11, 30);

        var offers = Enumerable.Range(0, 8).Select(ahead => CoinRules.OfferOf(shop, day.AddDays(ahead))!.Id).ToList();

        Assert.Equal(4, offers.Distinct().Count());
        Assert.DoesNotContain("skin-slayer", offers);
        Assert.Equal(offers.Take(4), offers.Skip(4));
        Assert.Null(CoinRules.OfferOf([], day));
    }

    [Theory]
    [InlineData(100, 30, 70)]
    [InlineData(250, 30, 175)]
    [InlineData(1, 30, 1)]
    [InlineData(100, 0, 100)]
    public void ADiscount_RoundsDown_AndNeverGoesUnderOne(int price, int percent, int expected)
        => Assert.Equal(expected, CoinRules.Discounted(price, percent));

    [Fact]
    public void TheShop_SellsTheOfferCheaper_AndBuyingItTakesThatPrice()
    {
        var service = Service(offerPercent: 30);
        var offer = service.Offer()!;
        Give(_player, offer.Was);

        var listed = service.Shop().Single(item => item.Id == offer.Id);
        var bought = service.Buy(_player.Id, offer.Id);

        Assert.Equal(CoinRules.Discounted(offer.Was, 30), listed.Price);
        Assert.All(service.Shop().Where(item => item.Id != offer.Id), item => Assert.Equal(_catalog.All().Single(kept => kept.Id == item.Id).Price, item.Price));
        Assert.Equal(offer.Was - listed.Price, bought.Value!.Coins);
    }

    [Fact]
    public void WithoutAnOffer_EveryPriceIsItsOwn()
    {
        Assert.Null(Service().Offer());
        Assert.Equal(_catalog.All().Select(item => item.Price), Service().Shop().Select(item => item.Price));
    }

    [Fact]
    public void TheShopOfTheApi_SaysTheStyle_WhatUnlocksIt_AndWhatTheOfferCostBefore_AndLeavesThemOutOtherwise()
    {
        var service = Service(offerPercent: 30);
        var accounts = new AccountService(new FileAccountStore(null), AccountThrottles.Create(_time), null, new RecoveryPhrase(), new SecretHasher(1), _time);
        var controller = new CosmeticsController(service, accounts) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

        var answer = Assert.IsAssignableFrom<ObjectResult>(controller.Shop());
        var listed = JsonSerializer.SerializeToElement(answer.Value, WebJson).EnumerateArray().ToDictionary(item => item.GetProperty("id").GetString()!);

        var offer = service.Offer()!;
        Assert.Equal("cyclops", listed["eyes-one"].GetProperty("style").GetString());
        Assert.Equal("slayer", listed["skin-slayer"].GetProperty("unlockedBy").GetString());
        Assert.Equal(offer.Was, listed[offer.Id].GetProperty("was").GetInt32());
        Assert.False(listed["skin-slayer"].TryGetProperty("was", out _));
        Assert.False(listed["trail-white"].TryGetProperty("style", out _));
        Assert.False(listed["trail-white"].TryGetProperty("unlockedBy", out _));
    }
}
