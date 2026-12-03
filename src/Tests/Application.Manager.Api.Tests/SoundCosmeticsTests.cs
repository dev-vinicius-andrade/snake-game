using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The three sound kinds, music, eat and kill (docs/SOUND.md, docs/COSMETICS.md): made of notes by the browser of the player who wears them, so they have no colours and a
/// style that names the recipe, and nothing about them goes to a room, to another player or to a public page.
/// </summary>
public sealed class SoundCosmeticsTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly MemoryWalletStore _wallets = new();
    private readonly MemoryCosmeticCatalog _catalog = new();
    private readonly Account _player;
    private readonly Account _bot;

    public SoundCosmeticsTests()
    {
        _player = new Account(Guid.NewGuid(), "Vini", 9291, Account.NoPhrase, _time.GetUtcNow(), []);
        _bot = new Account(Guid.NewGuid(), "luca_07", 1, Account.NoPhrase, _time.GetUtcNow(), [], IsBot: true);
        foreach (var item in Cosmetics.Defaults) _catalog.Save(item);
    }

    private CosmeticsService Service(double roll = 0.0) => new(_wallets, _catalog, _time, () => roll, settings: RuleDefaults.NoOffer);

    private void Give(Account account, long coins) => _wallets.Change(account.Id, wallet => wallet with { Coins = wallet.Coins + coins });

    private static CosmeticItem Sound(string kind, string? style, params string[] colors) => new("new-sound", kind, 10, colors, Style: style);

    // The kinds

    [Fact]
    public void TheKindsHaveTheThreeSoundKinds_AndTheyAreNeverSentToARoom()
    {
        Assert.Equal(["music", "eat", "kill"], CosmeticKinds.Sound);
        Assert.All(CosmeticKinds.Sound, kind => Assert.Contains(kind, CosmeticKinds.All));
        Assert.All(CosmeticKinds.Sound, kind => Assert.DoesNotContain(kind, CosmeticKinds.Worn));
        Assert.All(CosmeticKinds.Sound, kind => Assert.Contains(kind, CosmeticKinds.OwnerOnly));
        Assert.Contains(CosmeticKinds.Background, CosmeticKinds.OwnerOnly);
    }

    [Fact]
    public void TheBuiltInCatalogue_HasAllThreeKinds_EachWithAStyleTheClientHasARecipeFor()
    {
        foreach (var kind in CosmeticKinds.Sound)
            Assert.Contains(Cosmetics.Defaults, item => item.Kind == kind);
        var sounds = Cosmetics.Defaults.Where(item => CosmeticKinds.IsSound(item.Kind)).ToList();
        Assert.Equal(6, sounds.Count(item => item.Kind == CosmeticKinds.Eat));
        Assert.Equal(6, sounds.Count(item => item.Kind == CosmeticKinds.Kill));
        Assert.Equal(5, sounds.Count(item => item.Kind == CosmeticKinds.Music));
        Assert.All(sounds, item => Assert.Empty(item.Colors));
        Assert.All(sounds, item => Assert.Contains(item.Style!, CosmeticStyles.Of(item.Kind)));
        Assert.All(sounds, item => Assert.Equal(item.Style, item.Id[(item.Id.IndexOf('-') + 1)..]));
        Assert.All(sounds, item => Assert.True(item.Style!.Length <= 16, "the style column holds 16 characters"));
        Assert.All(sounds, item => Assert.True(item.Kind.Length <= 16));
    }

    [Fact]
    public void MusicCostsMoreThanABlip_AndOneEatSoundAndOneKillSoundAreCheap()
    {
        var music = Cosmetics.Defaults.Where(item => item.Kind == CosmeticKinds.Music).ToList();
        var blips = Cosmetics.Defaults.Where(item => item.Kind is CosmeticKinds.Eat or CosmeticKinds.Kill).ToList();
        Assert.True(music.Min(item => item.Price) > blips.Max(item => item.Price));
        Assert.True(blips.Where(item => item.Kind == CosmeticKinds.Eat).Min(item => item.Price) <= 60);
        Assert.True(blips.Where(item => item.Kind == CosmeticKinds.Kill).Min(item => item.Price) <= 100);
        // Nothing is given by default: the game stays as quiet as before until a player chooses.
        Assert.All(Cosmetics.Defaults.Where(item => CosmeticKinds.IsSound(item.Kind)), item => Assert.True(item.Price > 0 && !item.IsLocked));
    }

    [Fact]
    public void TheStylesOfTheSoundKinds_AreTheOnesTheClientHolds()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SnakeGame.sln"))) directory = directory.Parent;
        var path = Path.Combine(directory!.FullName, "Application", "Application.Ui", "src", "audio", "soundStyles.json");
        var client = JsonDocument.Parse(File.ReadAllText(path)).RootElement;
        foreach (var kind in CosmeticKinds.Sound)
            Assert.Equal(CosmeticStyles.Of(kind), client.GetProperty(kind).EnumerateArray().Select(style => style.GetString()!).ToList());
    }

    // The rules

    [Theory]
    [InlineData(CosmeticKinds.Music, "calm")]
    [InlineData(CosmeticKinds.Music, "dark")]
    [InlineData(CosmeticKinds.Eat, "bubble")]
    [InlineData(CosmeticKinds.Kill, "boom")]
    public void ASoundWithAStyleOfItsKind_AndNoColours_IsAccepted(string kind, string style)
        => Assert.Null(CosmeticRules.Validate(Sound(kind, style)));

    [Theory]
    [InlineData(CosmeticKinds.Music, null)]
    [InlineData(CosmeticKinds.Eat, null)]
    [InlineData(CosmeticKinds.Kill, "bubble")]
    [InlineData(CosmeticKinds.Music, "boom")]
    [InlineData(CosmeticKinds.Eat, "hat")]
    public void ASoundWithoutAStyleOfItsKind_IsRefused(string kind, string? style)
        => Assert.Equal(CosmeticErrors.InvalidStyle, CosmeticRules.Validate(Sound(kind, style)));

    [Theory]
    [InlineData(CosmeticKinds.Music)]
    [InlineData(CosmeticKinds.Eat)]
    [InlineData(CosmeticKinds.Kill)]
    public void ASoundHasNoColours(string kind)
        => Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(Sound(kind, CosmeticStyles.Of(kind)[0], "#ffffff")));

    [Fact]
    public void AKindThatIsDrawnStillNeedsItsColours()
        => Assert.Equal(CosmeticErrors.InvalidColors, CosmeticRules.Validate(new CosmeticItem("new-skin", CosmeticKinds.Skin, 10, [])));

    // Wearing them

    [Theory]
    [InlineData("music-calm", CosmeticKinds.Music)]
    [InlineData("eat-bubble", CosmeticKinds.Eat)]
    [InlineData("kill-zap", CosmeticKinds.Kill)]
    public void ASoundIsBoughtAndWornLikeAnyCosmetic(string id, string kind)
    {
        var service = Service();
        Give(_player, 5000);

        Assert.True(service.Buy(_player.Id, id).Succeeded);
        var worn = service.Equip(_player.Id, kind, id);

        Assert.True(worn.Succeeded);
        Assert.Equal(id, service.WalletOf(_player.Id).Equipped[kind]);
        Assert.Equal(CosmeticErrors.NotOwned, service.Equip(_player.Id, CosmeticKinds.Skin, id).Error);
    }

    [Fact]
    public void WhatOtherPlayersAreToldOfAPlayer_NeverHasASound_NorTheBackground()
    {
        var service = Service();
        Give(_player, 20_000);
        foreach (var id in new[] { "music-calm", "eat-bubble", "kill-zap", "bg-midnight", "eyes-ember" })
        {
            Assert.True(service.Buy(_player.Id, id).Succeeded);
            var item = _catalog.All().Single(entry => entry.Id == id);
            Assert.True(service.Equip(_player.Id, item.Kind, id).Succeeded);
        }

        var worn = service.WornBy(_player.Id);

        Assert.Equal("eyes-ember", worn.Wears);
        Assert.Null(worn.Skin);
        Assert.Null(worn.Glow);
    }

    [Fact]
    public void ABotNeverBuysOneOfThem_SoNothingTellsItFromAPerson()
    {
        // Every roll picks the first thing that can be afforded, and the bot can afford everything: it still never takes a sound or a background.
        var service = Service(roll: 0.0);
        var bot = _bot;
        for (var life = 0; life < 80; life++)
        {
            Give(bot, 5000);
            service.Earn(bot, new Dictionary<string, long> { [Library.Commons.Game.Domain.Entities.StatKeys.Kills] = 10 }, null, 0);
        }

        var owned = _wallets.Get(bot.Id).Owned.Select(id => _catalog.All().Single(item => item.Id == id).Kind).ToList();
        Assert.NotEmpty(owned);
        Assert.DoesNotContain(owned, kind => CosmeticKinds.OwnerOnly.Contains(kind));
    }

    // What a browser can read

    [Fact]
    public void TheShop_ListsTheSoundsWithNoColours_AndNothingThatIsAboutAnAccount()
    {
        var shop = new CosmeticsController(Service(), null!);

        var listed = JsonSerializer.SerializeToElement(((OkObjectResult)shop.Shop()).Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var eat = listed.EnumerateArray().Single(item => item.GetProperty("id").GetString() == "eat-bubble");

        Assert.Equal("eat", eat.GetProperty("kind").GetString());
        Assert.Equal("bubble", eat.GetProperty("style").GetString());
        Assert.Equal(0, eat.GetProperty("colors").GetArrayLength());
        Assert.Equal(50, eat.GetProperty("price").GetInt32());
    }

    [Fact]
    public void TheAdminApi_MakesChangesAndListsTheSoundKinds()
    {
        var admin = new AdminCosmeticsController(_catalog);

        var made = admin.Put("eat-test", new CosmeticRequest { Kind = "eat", Price = 40, Style = "coin", Names = new Dictionary<string, string> { ["en"] = "Test", ["pt"] = "Teste" } });
        var coloured = admin.Put("eat-bad", new CosmeticRequest { Kind = "eat", Price = 40, Style = "coin", Colors = ["#ffffff"] });
        var noStyle = admin.Put("eat-none", new CosmeticRequest { Kind = "eat", Price = 40 });
        var listed = JsonSerializer.SerializeToElement(((OkObjectResult)admin.List()).Value);

        Assert.IsType<OkObjectResult>(made);
        Assert.Equal(400, ((ObjectResult)coloured).StatusCode);
        Assert.Equal(400, ((ObjectResult)noStyle).StatusCode);
        Assert.Equal(["skin", "glow", "background", "eyes", "trail", "burst", "music", "eat", "kill"], listed.GetProperty("kinds").EnumerateArray().Select(kind => kind.GetString()));
        Assert.Equal(6, listed.GetProperty("styles").GetProperty("eat").GetArrayLength());
        Assert.Equal(5, listed.GetProperty("styles").GetProperty("music").GetArrayLength());
    }
}
