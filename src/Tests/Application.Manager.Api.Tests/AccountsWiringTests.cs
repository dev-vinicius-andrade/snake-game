using Application.Manager.Api.Accounts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Application.Manager.Api.Tests;

public sealed class AccountsWiringTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "snake-accounts-wiring-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static ServiceProvider Provider(string? storePath)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [AccountsServiceCollectionExtensions.StorePathKey] = storePath })
            .Build();
        return new ServiceCollection().AddLogging().AddAccounts(configuration).BuildServiceProvider();
    }

    [Fact]
    public void AddAccounts_ResolvesOneAccountServiceWithEverythingItNeeds()
    {
        using var provider = Provider(string.Empty);

        var service = provider.GetRequiredService<AccountService>();

        Assert.Same(service, provider.GetRequiredService<AccountService>());
        Assert.IsType<FileAccountStore>(provider.GetRequiredService<IAccountStore>());
        Assert.Same(SimpleWordFilter.Default, provider.GetRequiredService<IWordFilter>());
        Assert.True(service.Availability("Vini", null, "203.0.113.7").Value!.Available);
    }

    [Fact]
    public void AddAccounts_WithoutADatabase_KeepsSkillsInMemory()
    {
        using var provider = Provider(string.Empty);

        Assert.IsType<MemorySkillStore>(provider.GetRequiredService<ISkillStore>());
        Assert.NotNull(provider.GetRequiredService<SkillService>());
    }

    [Fact]
    public void AddAccounts_TheSkillTree_IsTheOneOfTheGameplayConfigInForce()
    {
        var gameplay = NSubstitute.Substitute.For<Application.Manager.Api.Gameplay.IGameplayConfigStore>();
        var config = new Domain.Game.Rules.GameplayConfig();
        gameplay.Current.Returns(_ => new Domain.Game.Rules.GameplayDocument("r1", config));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [AccountsServiceCollectionExtensions.StorePathKey] = string.Empty })
            .Build();
        using var provider = new ServiceCollection().AddLogging().AddSingleton(gameplay).AddAccounts(configuration).BuildServiceProvider();
        var skills = provider.GetRequiredService<SkillService>();
        Assert.Equal(1, skills.Tree.PointsPerLevel);

        config = Domain.Game.Settings.GameSettings.Apply(config, [new Domain.Game.Settings.SettingChange("skillTree.pointsPerLevel", 3)]);

        Assert.Equal(3, skills.Tree.PointsPerLevel);
        Assert.Equal(6, skills.Tree.PointsAt(3));
    }

    [Fact]
    public void AddAccounts_TheSkillsOfABot_FollowTheBotBrainOfTheGameplayConfigInForce()
    {
        var gameplay = NSubstitute.Substitute.For<Application.Manager.Api.Gameplay.IGameplayConfigStore>();
        var config = new Domain.Game.Rules.GameplayConfig();
        gameplay.Current.Returns(_ => new Domain.Game.Rules.GameplayDocument("r1", config));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [AccountsServiceCollectionExtensions.StorePathKey] = string.Empty })
            .Build();
        using var provider = new ServiceCollection().AddLogging().AddSingleton(gameplay).AddAccounts(configuration).BuildServiceProvider();
        var skills = provider.GetRequiredService<SkillService>();
        var accounts = Enumerable.Range(1, 30).Select(index => new Guid(index, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7)).ToArray();
        var before = accounts.Select(account => skills.BotRanks(account, 20)).ToArray();
        Assert.Equal(accounts.Select(account => Domain.Game.Rules.SkillRanks.Format(skills.Tree.AutoSpend(20, Seed(account)))), before);

        config = Domain.Game.Settings.GameSettings.Apply(config, [new Domain.Game.Settings.SettingChange("botBrain.likedBranchWeight", 50)]);

        Assert.NotEqual(before, accounts.Select(account => skills.BotRanks(account, 20)).ToArray());
    }

    /// <summary>The seed the skill service draws a bot's points from, as it works it out.</summary>
    private static int Seed(Guid accountId)
    {
        var bytes = accountId.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 8);
    }

    [Fact]
    public void AddAccounts_WithoutAGameplayStore_TheSkillTreeIsTheBuiltIn()
    {
        using var provider = Provider(string.Empty);

        Assert.Same(Domain.Game.Rules.SkillTree.Default, provider.GetRequiredService<SkillService>().Tree);
    }

    [Fact]
    public void AddAccounts_WithAStorePath_KeepsTheAccountsInThatFile()
    {
        var path = Path.Combine(_folder, "accounts.json");
        Guid id;
        using (var provider = Provider(path))
            id = provider.GetRequiredService<AccountService>().Register("Vini", null, null, "203.0.113.7").Value!.Account.Id;

        using var restarted = Provider(path);

        Assert.True(File.Exists(path));
        Assert.NotNull(restarted.GetRequiredService<IAccountStore>().Find(id));
    }

    [Fact]
    public void AddAccounts_ReadsTheSocialLoginKeysFromTheOAuthSection_AndOffersOnlyThoseThatAreComplete()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OAuth:PublicApiUrl"] = "https://snake.example.com/api",
                ["OAuth:Providers:github:ClientId"] = "id",
                ["OAuth:Providers:github:ClientSecret"] = "secret",
                ["OAuth:Providers:discord:ClientId"] = "id-only",
            })
            .Build();
        using var provider = new ServiceCollection().AddLogging().AddAccounts(configuration).BuildServiceProvider();

        var providers = provider.GetRequiredService<Application.Manager.Api.Accounts.OAuth.OAuthService>().Providers();

        Assert.Equal(new[] { "github" }, providers.Select(entry => entry.Id));
    }

    [Fact]
    public void AddAccounts_WithNoOAuthSection_OffersNoSocialLogin()
    {
        using var provider = Provider(string.Empty);

        Assert.Empty(provider.GetRequiredService<Application.Manager.Api.Accounts.OAuth.OAuthService>().Providers());
    }
}
