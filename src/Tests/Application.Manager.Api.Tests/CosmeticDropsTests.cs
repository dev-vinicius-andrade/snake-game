using Domain.Game.Accounts;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>The cosmetics the manager makes every day, and the ones only one account can own (docs/COSMETICS.md, "Drops and uniques").</summary>
public sealed class CosmeticGeneratorTests
{
    private static readonly CosmeticDropOptions Options = new() { Enabled = true };
    private static readonly DateOnly Day = new(2026, 12, 1);

    private static IEnumerable<CosmeticItem> AYear() => Enumerable.Range(0, 365).SelectMany(ahead => CosmeticGenerator.ForDay(Day.AddDays(ahead), Options));

    [Fact]
    public void ADay_HasItsDrops_ThenTheUniqueOne_WithIdsOfTheDay()
    {
        var made = CosmeticGenerator.ForDay(Day, Options);

        Assert.Equal(new[] { "drop-20261201-1", "drop-20261201-2", "drop-20261201-3", "unique-20261201" }, made.Select(item => item.Id));
        Assert.Equal(new[] { false, false, false, true }, made.Select(item => item.Unique));
    }

    [Fact]
    public void TheSameDay_AlwaysGivesTheSameCosmetics_AndAnotherDayOthers()
    {
        static string Told(IReadOnlyList<CosmeticItem> made) => string.Join('|', made.Select(item => $"{item.Kind}:{string.Join(',', item.Colors)}:{item.Style}:{item.Price}:{item.Names!["en"]}"));

        Assert.Equal(Told(CosmeticGenerator.ForDay(Day, Options)), Told(CosmeticGenerator.ForDay(Day, Options)));
        Assert.NotEqual(Told(CosmeticGenerator.ForDay(Day, Options)), Told(CosmeticGenerator.ForDay(Day.AddDays(1), Options)));
    }

    [Fact]
    public void EverythingMadeInAYear_IsAcceptable_SoNothingMadeIsHarderToSeeThanTheGameAllows()
        => Assert.All(AYear(), item => Assert.Null(CosmeticRules.Validate(item)));

    [Fact]
    public void EverythingMade_IsOnlyOfTheColoursOfOneTheme_AndNamedAfterIt_InBothLanguages()
    {
        Assert.All(AYear(), item =>
        {
            var theme = Assert.Single(CosmeticGenerator.Themes, theme => item.Names!["en"].StartsWith(theme.En + " ", StringComparison.Ordinal));
            var allowed = item.Kind == CosmeticKinds.Background ? [theme.Floor, theme.Marks] : theme.Colors;
            Assert.All(item.Colors, color => Assert.Contains(color, allowed));
            Assert.EndsWith(" de " + theme.Pt, item.Names!["pt"], StringComparison.Ordinal);
            Assert.Equal(item.Colors.Count, item.Colors.Distinct().Count());
        });
    }

    [Fact]
    public void EveryTheme_IsAcceptableAsAnyKind()
    {
        Assert.All(CosmeticGenerator.Themes, theme =>
        {
            Assert.Null(CosmeticRules.Validate(new CosmeticItem("theme-skin", CosmeticKinds.Skin, 1, theme.Colors)));
            Assert.Null(CosmeticRules.Validate(new CosmeticItem("theme-floor", CosmeticKinds.Background, 1, [theme.Floor, theme.Marks])));
        });
        Assert.Equal(CosmeticGenerator.Themes.Count, CosmeticGenerator.Themes.Select(theme => theme.En).Distinct().Count());
    }

    [Fact]
    public void AYear_UsesEveryThemeAndEveryKind()
    {
        var made = AYear().ToList();

        // Colours make the kinds that are drawn: a sound is made of notes, never made by the generator.
        Assert.All(CosmeticKinds.All.Where(kind => !CosmeticKinds.IsSound(kind)), kind => Assert.Contains(made, item => item.Kind == kind));
        Assert.DoesNotContain(made, item => CosmeticKinds.IsSound(item.Kind));
        Assert.All(CosmeticGenerator.Themes, theme => Assert.Contains(made, item => item.Names!["en"].StartsWith(theme.En + " ", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheUniqueOne_IsSeenByEveryone_ShowsThreeColoursAtLeast_AndCostsMore()
    {
        var uniques = AYear().Where(item => item.Unique).ToList();

        Assert.Equal(365, uniques.Count);
        Assert.All(uniques, item =>
        {
            Assert.Contains(item.Kind, new[] { CosmeticKinds.Skin, CosmeticKinds.Glow, CosmeticKinds.Trail });
            Assert.True(item.Colors.Count >= 3);
            Assert.True(item.Price >= 2000);
            if (item.Kind == CosmeticKinds.Skin) Assert.NotNull(item.Style);
        });
    }

    [Fact]
    public void WhatIsMade_LeavesTheShop_SoManyHoursAfterItsDayBegan()
    {
        var made = CosmeticGenerator.ForDay(Day, Options with { Hours = 48 });

        Assert.All(made, item => Assert.Equal(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero), item.AvailableUntil));
    }

    [Fact]
    public void TheSettings_SayHowManyAndWhetherThereIsAUniqueOne()
    {
        Assert.Equal(5, CosmeticGenerator.ForDay(Day, Options with { PerDay = 5, Unique = false }).Count);
        Assert.Single(CosmeticGenerator.ForDay(Day, Options with { PerDay = 0 }));
        Assert.Equal(CosmeticGenerator.MaxPerDay, CosmeticGenerator.ForDay(Day, Options with { PerDay = 500, Unique = false }).Count);
    }
}

public sealed class CosmeticDropsTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly MemoryWalletStore _wallets = new();
    private readonly MemoryCosmeticCatalog _catalog = new();
    private readonly Guid _ana = Guid.NewGuid();
    private readonly Guid _bia = Guid.NewGuid();

    public CosmeticDropsTests() => _catalog.Save(new CosmeticItem("skin-red", CosmeticKinds.Skin, 100, ["#ff0000"]));

    private CosmeticDrops Drops(bool enabled = true, ICosmeticCatalog? catalog = null) => new(catalog ?? _catalog, _time, RuleDefaults.Drops(new CosmeticDropOptions { Enabled = enabled }));

    private CosmeticsService Service(int offerPercent = 0, double roll = 0.99) => new(_wallets, _catalog, _time, () => roll, settings: RuleDefaults.Offer(offerPercent));

    private void Give(Guid account, long coins) => _wallets.Change(account, wallet => wallet with { Coins = wallet.Coins + coins });

    private CosmeticItem Unique() => _catalog.All().Single(item => item.Unique);

    [Fact]
    public void Make_AddsTheCosmeticsOfToday_Once_AndThoseOfTheNextDayWhenItComes()
    {
        var drops = Drops();

        Assert.Equal(4, drops.Make());
        Assert.Equal(0, drops.Make());
        _time.Advance(TimeSpan.FromDays(1));
        Assert.Equal(4, drops.Make());

        Assert.Equal(9, _catalog.All().Count);
    }

    [Fact]
    public void Make_DoesNothing_WhenSwitchedOff_OrWhenTheCatalogueIsTheCode()
    {
        Assert.Equal(0, Drops(enabled: false).Make());
        Assert.Equal(0, Drops(catalog: new CodeCosmeticCatalog()).Make());
        Assert.Single(_catalog.All());
    }

    [Fact]
    public void WhatWasMade_IsInTheShopForItsTime_ThenLeavesIt_AndWhoOwnsItStillWearsIt()
    {
        Drops().Make();
        var service = Service();
        var drop = _catalog.All().First(item => item.Id.StartsWith(CosmeticGenerator.DropPrefix, StringComparison.Ordinal));
        Give(_ana, 10_000);
        Assert.True(service.Buy(_ana, drop.Id).Succeeded);

        _time.Advance(TimeSpan.FromHours(38));
        Assert.Contains(service.Shop(), item => item.Id == drop.Id);
        _time.Advance(TimeSpan.FromHours(2));

        Assert.Equal(new[] { "skin-red" }, service.Shop().Select(item => item.Id));
        Assert.Equal(CosmeticErrors.NotFound, service.Buy(_bia, drop.Id).Error);
        Assert.True(service.Equip(_ana, drop.Kind, drop.Id).Succeeded);
    }

    [Fact]
    public void TheOnlyCopy_GoesToTheFirstWhoBuysIt_AndIsSoldOutForEveryoneElse()
    {
        Drops().Make();
        var service = Service();
        var unique = Unique();
        Give(_ana, unique.Price);
        Give(_bia, unique.Price);
        Assert.Empty(service.SoldOut());

        var first = service.Buy(_ana, unique.Id);
        var second = service.Buy(_bia, unique.Id);

        Assert.True(first.Succeeded);
        Assert.Equal(CosmeticErrors.SoldOut, second.Error);
        Assert.Equal(unique.Price, _wallets.Get(_bia).Coins);
        Assert.Equal(new[] { unique.Id }, service.SoldOut());
        Assert.Equal(CosmeticErrors.AlreadyOwned, service.Buy(_ana, unique.Id).Error);
    }

    [Fact]
    public void WhoCannotPay_NeverHoldsTheOnlyCopy()
    {
        Drops().Make();
        var service = Service();
        var unique = Unique();
        Give(_bia, unique.Price);

        Assert.Equal(CosmeticErrors.NotEnoughCoins, service.Buy(_ana, unique.Id).Error);

        Assert.False(_wallets.IsClaimed(unique.Id));
        Assert.True(service.Buy(_bia, unique.Id).Succeeded);
    }

    [Fact]
    public void AClaim_IsOneAccounts_CanBeAskedAgainByIt_AndGivenBackOnlyByIt()
    {
        Assert.True(_wallets.Claim("x", _ana));
        Assert.True(_wallets.Claim("x", _ana));
        Assert.False(_wallets.Claim("x", _bia));

        _wallets.Release("x", _bia);
        Assert.True(_wallets.IsClaimed("x"));
        _wallets.Release("x", _ana);

        Assert.False(_wallets.IsClaimed("x"));
        Assert.True(_wallets.Claim("x", _bia));
    }

    [Fact]
    public void ABot_NeverBuysTheOnlyCopy_AndTheOfferOfTheDayIsNeverSomethingMade()
    {
        Drops().Make();
        var unique = Unique();
        var bot = new Account(Guid.NewGuid(), "luca_07", 1, Account.NoPhrase, _time.GetUtcNow(), [], IsBot: true);
        Give(bot.Id, unique.Price * 2);
        _catalog.Save(new CosmeticItem("skin-red", CosmeticKinds.Skin, 100, ["#ff0000"], Enabled: false));
        foreach (var drop in _catalog.All().Where(item => item is { Unique: false, AvailableUntil: not null }).ToList())
            _catalog.Save(drop with { Enabled = false });

        Service(roll: 0).Earn(bot, null, null, 0);

        Assert.Empty(_wallets.Get(bot.Id).Owned);
        Assert.Null(CoinRules.OfferOf(_catalog.All().Where(item => item.Enabled).ToList(), new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public void Find_GivesTheCosmeticsOfTheIds_AlsoOnesThatLeftTheShop_AndNothingForAnIdNobodyKnows()
    {
        Drops().Make();
        var service = Service();
        var drop = _catalog.All()[1];
        _time.Advance(TimeSpan.FromDays(5));

        Assert.Equal(new[] { "skin-red", drop.Id }, service.Find([drop.Id, "no-such", "skin-red", " "]).Select(item => item.Id));
        Assert.Empty(service.Find(null));
        Assert.DoesNotContain(service.Shop(), item => item.Id == drop.Id);
    }

    [Fact]
    public void TheShopOfTheApi_SaysWhenSomethingLeaves_ThatThereIsOneCopy_AndThatItIsGone_AndLooksUpIds()
    {
        Drops().Make();
        var service = Service();
        var unique = Unique();
        Give(_ana, unique.Price);
        service.Buy(_ana, unique.Id);
        var accounts = new AccountService(new FileAccountStore(null), AccountThrottles.Create(_time), null, new RecoveryPhrase(), new SecretHasher(1), _time);
        var controller = new CosmeticsController(service, accounts) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        Dictionary<string, JsonElement> Listed(IActionResult result)
            => JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<ObjectResult>(result).Value, WebJson).EnumerateArray().ToDictionary(item => item.GetProperty("id").GetString()!);

        var shop = Listed(controller.Shop());
        _time.Advance(TimeSpan.FromDays(5));
        var later = Listed(controller.Shop($"{unique.Id}, no-such"));

        Assert.True(shop[unique.Id].GetProperty("unique").GetBoolean());
        Assert.True(shop[unique.Id].GetProperty("soldOut").GetBoolean());
        Assert.Equal(unique.AvailableUntil, shop[unique.Id].GetProperty("until").GetDateTimeOffset());
        Assert.False(shop["skin-red"].TryGetProperty("until", out _));
        Assert.False(shop["skin-red"].TryGetProperty("unique", out _));
        Assert.False(shop["skin-red"].TryGetProperty("soldOut", out _));
        Assert.Equal(new[] { unique.Id }, later.Keys);
        Assert.Equal(new[] { "skin-red" }, Listed(controller.Shop()).Keys);
    }

    [Fact]
    public void TheAdminApi_ShowsSamplesOfTheDaysToCome_WithoutMakingThem_AndAChangeKeepsHowACosmeticWasMade()
    {
        Drops().Make();
        var unique = Unique();
        var admin = new AdminCosmeticsController(_catalog, RuleDefaults.Drops(new CosmeticDropOptions { Enabled = false }), _time);

        var samples = JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<ObjectResult>(admin.Samples(3)).Value, WebJson).GetProperty("days").EnumerateArray().ToList();
        var listed = JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<ObjectResult>(admin.List()).Value, WebJson);
        admin.Put(unique.Id, new CosmeticRequest { Kind = unique.Kind, Price = 5, Colors = [.. unique.Colors], Step = unique.Step, Enabled = true, Style = unique.Style });

        Assert.Equal(new[] { "2026-12-01", "2026-12-02", "2026-12-03" }, samples.Select(day => day.GetProperty("day").GetString()));
        Assert.Equal("drop-20261202-1", samples[1].GetProperty("cosmetics")[0].GetProperty("id").GetString());
        Assert.Equal(5, _catalog.All().Count);
        Assert.False(listed.GetProperty("drops").GetProperty("enabled").GetBoolean());
        Assert.Equal(3, listed.GetProperty("drops").GetProperty("perDay").GetInt32());
        var kept = _catalog.All().Single(item => item.Id == unique.Id);
        Assert.Equal((5, true, unique.AvailableUntil), (kept.Price, kept.Unique, kept.AvailableUntil));
    }
}
