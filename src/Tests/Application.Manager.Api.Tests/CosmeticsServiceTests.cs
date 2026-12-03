using Application.Manager.Api.Accounts;
using Library.Commons.Game.Domain.Entities;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

public sealed class CoinRulesTests
{
    private static Dictionary<string, long> Of(params (string Key, long Value)[] values) => values.ToDictionary(value => value.Key, value => value.Value);

    [Fact]
    public void ALife_GivesATenthOfItsBestScore_TwoPerKill_AndFivePerFeat()
    {
        var coins = CoinRules.ForLife(
            Of((StatKeys.Kills, 3), (StatKeys.Bounties, 1), (StatKeys.MazePrizes, 1), (StatKeys.ZonesSurvived, 1), (StatKeys.BossKills, 1)),
            Of((StatKeys.BestScore, 129)));

        Assert.Equal(12 + 6 + 20, coins);
    }

    [Fact]
    public void ALife_AlsoGivesForTheFoodsEaten_AndForTheTimeItLasted()
    {
        // 45 foods are 2 coins, 95 seconds are 3.
        var coins = CoinRules.ForLife(Of((StatKeys.Foods, 45), (StatKeys.PlaySeconds, 95)), null);

        Assert.Equal(2 + 3, coins);
    }

    [Fact]
    public void ALife_ThatDiedAtOnceWithNothingDone_GivesNothing()
        => Assert.Equal(0, CoinRules.ForLife(Of((StatKeys.Games, 1), (StatKeys.Deaths, 1), (StatKeys.PlaySeconds, 8), (StatKeys.Foods, 3)), Of((StatKeys.BestScore, 3))));

    [Fact]
    public void ALife_NeverGivesMoreThanTheCap()
        => Assert.Equal(RuleDefaults.Coins.MaxPerLife, CoinRules.ForLife(Of((StatKeys.Kills, 500)), Of((StatKeys.BestScore, 100_000))));

    [Fact]
    public void ALife_WithNothingReported_GivesNothing()
        => Assert.Equal(0, CoinRules.ForLife(null, null));

    [Fact]
    public void ALife_IgnoresNegativeNumbers()
        => Assert.Equal(0, CoinRules.ForLife(Of((StatKeys.Kills, -4)), Of((StatKeys.BestScore, -50))));
}

public sealed class CosmeticRulesTests
{
    private static CosmeticItem Skin(string id = "skin-new", string kind = CosmeticKinds.Skin, int price = 100, string[]? colors = null, int step = 1,
        Dictionary<string, string>? names = null)
        => new(id, kind, price, colors ?? ["#ff8800"], step, true, names);

    [Fact]
    public void TheBuiltInCosmetics_AreAllAcceptable_HaveDistinctIds_AndOneOfEachKindAtLeast()
    {
        Assert.All(Cosmetics.Defaults, item => Assert.Null(CosmeticRules.Validate(item)));
        Assert.Equal(Cosmetics.Defaults.Count, Cosmetics.Defaults.Select(item => item.Id).Distinct().Count());
        Assert.All(CosmeticKinds.All, kind => Assert.Contains(Cosmetics.Defaults, item => item.Kind == kind));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("Has Space")]
    [InlineData("")]
    public void AnIdThatIsNotASlug_IsRefused(string id)
        => Assert.Equal(CosmeticErrors.InvalidId, CosmeticRules.Validate(Skin(id)));

    [Fact]
    public void AKindThatIsNotOne_IsRefused()
        => Assert.Equal(CosmeticErrors.InvalidKind, CosmeticRules.Validate(Skin(kind: "hat")));

    [Theory]
    [InlineData(-1)]
    [InlineData(CosmeticRules.MaxPrice + 1)]
    public void APriceOutOfRange_IsRefused(int price)
        => Assert.Equal(CosmeticErrors.InvalidPrice, CosmeticRules.Validate(Skin(price: price)));

    [Fact]
    public void Colours_MustBeOneToEightHexColours()
    {
        Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(Skin(colors: [])));
        Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(Skin(colors: ["red"])));
        Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(Skin(colors: Enumerable.Repeat("#ffffff", 9).ToArray())));
    }

    [Fact]
    public void ASkinOrGlowTooDarkToBeSeen_IsRefused_AndSoIsABackgroundTooLightToSeeASnakeOn()
    {
        Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(Skin(colors: ["#101010"])));
        Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(Skin(kind: CosmeticKinds.Glow, colors: ["#101010"])));
        Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(Skin(kind: CosmeticKinds.Background, colors: ["#ffffff", "#101010"])));
        Assert.Null(CosmeticRules.Validate(Skin(kind: CosmeticKinds.Background, colors: ["#101010", "#202020"])));
    }

    [Fact]
    public void ABackground_IsExactlyAFloorAndItsDots()
        => Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(Skin(kind: CosmeticKinds.Background, colors: ["#101010"])));

    [Theory]
    [InlineData(0)]
    [InlineData(CosmeticRules.MaxStep + 1)]
    public void AStepOutOfRange_IsRefused(int step)
        => Assert.Equal(CosmeticErrors.InvalidStep, CosmeticRules.Validate(Skin(step: step)));

    [Fact]
    public void AName_IsForAKnownLanguage_NotEmpty_AndNotTooLong()
    {
        Assert.Null(CosmeticRules.Validate(Skin(names: new() { ["en"] = "Orange", ["pt"] = "Laranja" })));
        Assert.Equal(CosmeticErrors.InvalidText, CosmeticRules.Validate(Skin(names: new() { ["fr"] = "Orange" })));
        Assert.Equal(CosmeticErrors.InvalidText, CosmeticRules.Validate(Skin(names: new() { ["en"] = " " })));
        Assert.Equal(CosmeticErrors.InvalidText, CosmeticRules.Validate(Skin(names: new() { ["en"] = new string('x', CosmeticRules.MaxName + 1) })));
    }
}

public sealed class CosmeticsServiceTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly MemoryWalletStore _wallets = new();
    private readonly MemoryCosmeticCatalog _catalog = new();
    private readonly Account _player;
    private readonly Account _bot;
    private double _roll;

    public CosmeticsServiceTests()
    {
        _player = new Account(Guid.NewGuid(), "Vini", 9291, Account.NoPhrase, _time.GetUtcNow(), []);
        _bot = new Account(Guid.NewGuid(), "luca_07", 1, Account.NoPhrase, _time.GetUtcNow(), [], IsBot: true);
        _catalog.Save(new CosmeticItem("skin-red", CosmeticKinds.Skin, 100, ["#ff0000"]));
        _catalog.Save(new CosmeticItem("glow-white", CosmeticKinds.Glow, 300, ["#ffffff"]));
        _catalog.Save(new CosmeticItem("bg-dark", CosmeticKinds.Background, 200, ["#000011", "#111122"]));
        _catalog.Save(new CosmeticItem("skin-off", CosmeticKinds.Skin, 50, ["#00ff00"], Enabled: false));
    }

    private CosmeticsService Service() => new(_wallets, _catalog, _time, () => _roll, settings: RuleDefaults.NoOffer);

    private static Dictionary<string, long> Of(params (string Key, long Value)[] values) => values.ToDictionary(value => value.Key, value => value.Value);

    private void Give(Account account, long coins) => _wallets.Change(account.Id, wallet => wallet with { Coins = wallet.Coins + coins });

    [Fact]
    public void AWalletNobodyTouched_IsEmpty()
    {
        var wallet = Service().WalletOf(_player.Id);

        Assert.Equal(0, wallet.Coins);
        Assert.Empty(wallet.Owned);
        Assert.Empty(wallet.Equipped);
    }

    [Fact]
    public void Earn_GivesTheCoinsOfTheLife_OfItsAchievements_AndOfTheFirstLifeOfTheDay()
    {
        var earned = Service().Earn(_player, Of((StatKeys.Kills, 2)), Of((StatKeys.BestScore, 100)), unlocked: 2);

        Assert.Equal(14 + 2 * RuleDefaults.Coins.PerAchievement + RuleDefaults.Coins.Daily, earned.Earned);
        Assert.Equal(earned.Earned, earned.Balance);
        Assert.Equal(earned.Balance, Service().WalletOf(_player.Id).Coins);
    }

    [Fact]
    public void Earn_SaysWhatTheCoinsAreFor()
    {
        var earned = Service().Earn(_player, Of((StatKeys.Kills, 2)), Of((StatKeys.BestScore, 100)), unlocked: 2);

        Assert.Equal((14L, 2L * RuleDefaults.Coins.PerAchievement, (long)RuleDefaults.Coins.Daily), (earned.Life, earned.Achievements, earned.Daily));
    }

    [Fact]
    public void Earn_ALifeThatDidNothing_GivesNoDailyCoins_AndTheyWaitForALifeThatDoes()
    {
        var service = Service();

        var nothing = service.Earn(_player, Of((StatKeys.Deaths, 1)), Of((StatKeys.BestScore, 0)), 0);
        var later = service.Earn(_player, null, Of((StatKeys.BestScore, 10)), 0);

        Assert.Equal(0, nothing.Earned);
        Assert.Equal(1 + RuleDefaults.Coins.Daily, later.Earned);
    }

    [Fact]
    public void Earn_ALifeThatDidNothingButUnlockedAnAchievement_GivesOnlyTheCoinsOfTheAchievement()
    {
        var earned = Service().Earn(_player, Of((StatKeys.Deaths, 1)), null, unlocked: 1);

        Assert.Equal((0L, (long)RuleDefaults.Coins.PerAchievement, 0L, (long)RuleDefaults.Coins.PerAchievement), (earned.Life, earned.Achievements, earned.Daily, earned.Earned));
    }

    [Fact]
    public void Earn_GivesTheDailyCoinsOnceADay_AndAgainTheNextUtcDay()
    {
        var service = Service();
        service.Earn(_player, null, Of((StatKeys.BestScore, 10)), 0);

        var sameDay = service.Earn(_player, null, Of((StatKeys.BestScore, 10)), 0);
        _time.Advance(TimeSpan.FromHours(12));
        var nextDay = service.Earn(_player, null, Of((StatKeys.BestScore, 10)), 0);

        Assert.Equal(1, sameDay.Earned);
        Assert.Equal(1 + RuleDefaults.Coins.Daily, nextDay.Earned);
        Assert.Equal(2 * RuleDefaults.Coins.Daily + 3, nextDay.Balance);
    }

    [Fact]
    public void Buy_TakesThePrice_AndTheItemIsOwned()
    {
        Give(_player, 150);

        var bought = Service().Buy(_player.Id, "skin-red");

        Assert.True(bought.Succeeded);
        Assert.Equal(50, bought.Value.Coins);
        Assert.Contains("skin-red", bought.Value.Owned);
    }

    [Fact]
    public void Buy_IsRefused_WithoutEnoughCoins_ForSomethingOwned_AndForSomethingNotInTheShop()
    {
        Give(_player, 250);
        var service = Service();
        service.Buy(_player.Id, "skin-red");

        Assert.Equal(CosmeticErrors.AlreadyOwned, service.Buy(_player.Id, "skin-red").Error);
        Assert.Equal(CosmeticErrors.NotEnoughCoins, service.Buy(_player.Id, "glow-white").Error);
        Assert.Equal(CosmeticErrors.NotFound, service.Buy(_player.Id, "no-such").Error);
        Assert.Equal(CosmeticErrors.NotFound, service.Buy(_player.Id, "skin-off").Error);
        Assert.Equal(150, service.WalletOf(_player.Id).Coins);
    }

    [Fact]
    public void Equip_WearsWhatIsOwned_OnePerKind_AndNullTakesItOff()
    {
        Give(_player, 1000);
        var service = Service();
        service.Buy(_player.Id, "skin-red");
        service.Buy(_player.Id, "glow-white");

        service.Equip(_player.Id, CosmeticKinds.Skin, "skin-red");
        var worn = service.Equip(_player.Id, CosmeticKinds.Glow, "glow-white");
        var off = service.Equip(_player.Id, CosmeticKinds.Skin, null);

        Assert.Equal("skin-red", worn.Value!.Equipped[CosmeticKinds.Skin]);
        Assert.Equal("glow-white", worn.Value.Equipped[CosmeticKinds.Glow]);
        Assert.False(off.Value!.Equipped.ContainsKey(CosmeticKinds.Skin));
        Assert.Equal(new Worn(null, "glow-white"), service.WornBy(_player.Id));
    }

    [Fact]
    public void Equip_IsRefused_ForSomethingNotOwned_OfAnotherKind_OrOfNoKind()
    {
        Give(_player, 1000);
        var service = Service();
        service.Buy(_player.Id, "skin-red");

        Assert.Equal(CosmeticErrors.NotOwned, service.Equip(_player.Id, CosmeticKinds.Glow, "glow-white").Error);
        Assert.Equal(CosmeticErrors.NotOwned, service.Equip(_player.Id, CosmeticKinds.Glow, "skin-red").Error);
        Assert.Equal(CosmeticErrors.InvalidKind, service.Equip(_player.Id, "hat", "skin-red").Error);
    }

    [Fact]
    public void WhatIsOwned_CanStillBeWorn_AfterItIsSwitchedOff()
    {
        Give(_player, 1000);
        var service = Service();
        service.Buy(_player.Id, "skin-red");
        _catalog.Save(new CosmeticItem("skin-red", CosmeticKinds.Skin, 100, ["#ff0000"], Enabled: false));

        Assert.True(service.Equip(_player.Id, CosmeticKinds.Skin, "skin-red").Succeeded);
    }

    [Fact]
    public void APerson_NeverBuysByItself()
    {
        _roll = 0;
        Give(_player, 5000);

        Service().Earn(_player, null, Of((StatKeys.BestScore, 100)), 0);

        Assert.Empty(Service().WalletOf(_player.Id).Owned);
    }

    [Fact]
    public void ABot_SometimesBuysSomethingItCanAfford_AndWearsIt()
    {
        _roll = 0;
        Give(_bot, 120);

        Service().Earn(_bot, null, Of((StatKeys.BestScore, 100)), 0);

        var wallet = Service().WalletOf(_bot.Id);
        Assert.Equal(["skin-red"], wallet.Owned);
        Assert.Equal("skin-red", wallet.Equipped[CosmeticKinds.Skin]);
        Assert.Equal(120 + 10 + RuleDefaults.Coins.Daily - 100, wallet.Coins);
    }

    [Fact]
    public void ABot_DoesNotBuy_WhenTheRollSaysNo_OrWhenItCanAffordNothing()
    {
        _roll = 0.99;
        Give(_bot, 5000);
        Service().Earn(_bot, null, Of((StatKeys.BestScore, 100)), 0);
        Assert.Empty(Service().WalletOf(_bot.Id).Owned);

        _roll = 0;
        var poor = new Account(Guid.NewGuid(), "Mari", 2, Account.NoPhrase, _time.GetUtcNow(), [], IsBot: true);
        Service().Earn(poor, null, Of((StatKeys.BestScore, 10)), 0);
        Assert.Empty(Service().WalletOf(poor.Id).Owned);
    }

    [Fact]
    public void Shop_ListsWhatIsOn_InTheOrderOfTheCatalogue()
        => Assert.Equal(new[] { "skin-red", "glow-white", "bg-dark" }, Service().Shop().Select(item => item.Id));
}
