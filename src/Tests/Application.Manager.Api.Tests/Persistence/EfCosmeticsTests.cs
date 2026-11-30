using Application.Manager.Api.Accounts;
using Application.Manager.Api.Persistence;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Persistence;

public sealed class EfCosmeticsTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly Guid _account = Guid.NewGuid();

    public void Dispose() => _host.Dispose();

    private EfCosmeticCatalog Catalog() => new(_host.Factory, _time);

    private EfWalletStore Wallets() => new(_host.Factory);

    private EfWalletStore SeededWallets()
    {
        CosmeticCatalogSeed.Sync(_host.Factory, Cosmetics.Defaults);
        return Wallets();
    }

    [Fact]
    public void AnEmptyCatalogue_IsFilledFromTheDefaults_WhenSynced_InTheirOrder_WithTheirColours()
    {
        CosmeticCatalogSeed.Sync(_host.Factory, Cosmetics.Defaults);
        CosmeticCatalogSeed.Sync(_host.Factory, Cosmetics.Defaults);

        var all = Catalog().All();

        Assert.True(Catalog().IsWritable);
        Assert.Equal(Cosmetics.Defaults.Select(item => item.Id), all.Select(item => item.Id));
        var stripes = all.Single(item => item.Id == "skin-stripes");
        Assert.Equal((CosmeticKinds.Skin, 300, 2, true), (stripes.Kind, stripes.Price, stripes.Step, stripes.Enabled));
        Assert.Equal(new[] { "#f8f9fa", "#e63946" }, stripes.Colors);
    }

    [Fact]
    public void TheStyleAndWhatUnlocksACosmetic_AreKept()
    {
        CosmeticCatalogSeed.Sync(_host.Factory, Cosmetics.Defaults);
        Catalog().Save(new CosmeticItem("eyes-new", CosmeticKinds.Eyes, 10, ["#ffffff"], Style: CosmeticStyles.Visor, UnlockedBy: "hunter"));

        var all = Catalog().All();

        Assert.Equal((CosmeticStyles.Visor, "hunter"), (all[^1].Style, all[^1].UnlockedBy));
        Assert.Equal((CosmeticStyles.Flow, (string?)null), (all.Single(item => item.Id == "skin-aurora").Style, all.Single(item => item.Id == "skin-aurora").UnlockedBy));
        Assert.Equal("slayer", all.Single(item => item.Id == "skin-slayer").UnlockedBy);
    }

    [Fact]
    public void WhenACosmeticLeavesTheShop_AndThatItHasOneCopy_AreKept()
    {
        var until = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
        Catalog().Save(new CosmeticItem("unique-20261201", CosmeticKinds.Glow, 10, ["#ffffff"], AvailableUntil: until, Unique: true));
        Catalog().Save(new CosmeticItem("skin-plain", CosmeticKinds.Skin, 10, ["#ffffff"]));

        var all = Catalog().All();

        Assert.Equal((until, true), (all[0].AvailableUntil, all[0].Unique));
        Assert.Equal(((DateTimeOffset?)null, false), (all[1].AvailableUntil, all[1].Unique));
    }

    [Fact]
    public void TheOnlyCopy_IsClaimedByOneAccount_AndFreeAgainWhenGivenBack()
    {
        Catalog().Save(new CosmeticItem("unique-20261201", CosmeticKinds.Glow, 10, ["#ffffff"], Unique: true));
        var wallets = Wallets();
        var other = Guid.NewGuid();

        Assert.False(wallets.IsClaimed("unique-20261201"));
        Assert.True(wallets.Claim("unique-20261201", _account));
        Assert.True(wallets.Claim("unique-20261201", _account));
        Assert.False(wallets.Claim("unique-20261201", other));
        wallets.Release("unique-20261201", other);
        Assert.True(wallets.IsClaimed("unique-20261201"));
        wallets.Release("unique-20261201", _account);

        Assert.True(wallets.Claim("unique-20261201", other));
    }

    [Fact]
    public void ACosmeticWithAClaimNobodyOwns_CanStillBeDeleted()
    {
        Catalog().Save(new CosmeticItem("unique-20261201", CosmeticKinds.Glow, 10, ["#ffffff"], Unique: true));
        Wallets().Claim("unique-20261201", _account);

        Assert.Equal(CosmeticChange.Deleted, Catalog().Delete("unique-20261201"));
    }

    [Fact]
    public void Sync_NeverOverwritesWhatAnAdministratorChanged()
    {
        CosmeticCatalogSeed.Sync(_host.Factory, Cosmetics.Defaults);
        Catalog().Save(new CosmeticItem("skin-crimson", CosmeticKinds.Skin, 7, ["#ff0000"], Enabled: false));

        CosmeticCatalogSeed.Sync(_host.Factory, Cosmetics.Defaults);

        var kept = Catalog().All().Single(item => item.Id == "skin-crimson");
        Assert.Equal((7, false), (kept.Price, kept.Enabled));
    }

    [Fact]
    public void Save_ANewOne_IsAddedAtTheEnd_WithItsNames_AndAChangeKeepsItsPlaceAndItsKind()
    {
        CosmeticCatalogSeed.Sync(_host.Factory, Cosmetics.Defaults);
        var catalog = Catalog();

        catalog.Save(new CosmeticItem("skin-new", CosmeticKinds.Skin, 10, ["#ffffff"], 3, true, new Dictionary<string, string> { ["pt"] = "Novo" }));
        catalog.Save(new CosmeticItem("skin-ocean", CosmeticKinds.Glow, 5, ["#00ffff"]));

        var all = Catalog().All();
        Assert.Equal("skin-new", all[^1].Id);
        Assert.Equal("Novo", all[^1].Names!["pt"]);
        Assert.Equal(3, all[^1].Step);
        Assert.Equal(1, all.ToList().FindIndex(item => item.Id == "skin-ocean"));
        Assert.Equal((CosmeticKinds.Skin, 5), (all[1].Kind, all[1].Price));
    }

    [Fact]
    public void Delete_RemovesOneNobodyOwns_AndRefusesOneSomebodyOwns()
    {
        var wallets = SeededWallets();
        wallets.Change(_account, wallet => wallet.WithOwned("skin-lime"));
        var catalog = Catalog();

        Assert.Equal(CosmeticChange.Deleted, catalog.Delete("skin-ocean"));
        Assert.Equal(CosmeticChange.InUse, catalog.Delete("skin-lime"));
        Assert.Equal(CosmeticChange.NotFound, catalog.Delete("no-such"));
        Assert.DoesNotContain(Catalog().All(), item => item.Id == "skin-ocean");
    }

    [Fact]
    public void AWalletNeverSaved_IsEmpty()
    {
        var wallet = Wallets().Get(_account);

        Assert.Equal(0, wallet.Coins);
        Assert.Empty(wallet.Owned);
        Assert.Empty(wallet.Equipped);
        Assert.Null(wallet.LastDailyOn);
    }

    [Fact]
    public void Change_KeepsCoinsWhatIsOwnedWhatIsWornAndTheDay()
    {
        var wallets = SeededWallets();
        var day = new DateOnly(2026, 11, 29);

        wallets.Change(_account, wallet => (wallet with { Coins = 500, LastDailyOn = day }).WithOwned("skin-lime").WithOwned("glow-soft").WithEquipped(CosmeticKinds.Skin, "skin-lime"));
        var changed = wallets.Change(_account, wallet => (wallet with { Coins = wallet.Coins - 100 }).WithEquipped(CosmeticKinds.Skin, null).WithEquipped(CosmeticKinds.Glow, "glow-soft"));

        var read = Wallets().Get(_account);
        Assert.Equal(400, read.Coins);
        Assert.Equal(day, read.LastDailyOn);
        Assert.Equal(new[] { "glow-soft", "skin-lime" }, read.Owned.Order());
        Assert.Equal(new Dictionary<string, string> { [CosmeticKinds.Glow] = "glow-soft" }, read.Equipped);
        Assert.Equal(read.Coins, changed.Coins);
        Assert.True(wallets.IsOwned("skin-lime"));
        Assert.False(wallets.IsOwned("skin-ocean"));
    }

    [Fact]
    public void Change_ThatAnswersNull_LeavesTheWalletAsItIs()
    {
        var wallets = SeededWallets();
        wallets.Change(_account, wallet => wallet with { Coins = 30 });

        var same = wallets.Change(_account, _ => null);

        Assert.Equal(30, same.Coins);
        Assert.Equal(30, Wallets().Get(_account).Coins);
    }

    [Fact]
    public async Task ChangesOfOneWalletAtOnce_AllCount()
    {
        var wallets = SeededWallets();
        wallets.Change(_account, wallet => wallet with { Coins = 0 });

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Wallets().Change(_account, wallet => wallet with { Coins = wallet.Coins + 5 }))));

        Assert.Equal(40, Wallets().Get(_account).Coins);
    }
}
