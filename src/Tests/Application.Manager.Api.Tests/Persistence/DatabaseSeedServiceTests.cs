using Application.Manager.Api.Accounts;
using Application.Manager.Api.Persistence;
using Library.Commons.Game.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Manager.Api.Tests.Persistence;

public sealed class DatabaseSeedServiceTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private DatabaseSeedService Seed()
    {
        var catalog = new EfAchievementCatalog(_host.Factory, TimeProvider.System);
        var achievements = new AchievementService(_host.Accounts(), _host.Stats(), TimeProvider.System, catalog: catalog);
        return new DatabaseSeedService(_host.Factory, achievements, new ConfigurationBuilder().Build(), new ServiceCollection().BuildServiceProvider(),
            NullLogger<DatabaseSeedService>.Instance);
    }

    private List<string> Ids()
    {
        using var context = _host.Factory.CreateDbContext();
        return context.Achievements.OrderBy(row => row.SortOrder).Select(row => row.Id).ToList();
    }

    [Fact]
    public async Task Start_OnATableThatHasOnlySomeOfTheAchievementsOfTheCode_AddsTheOthersAfterThem()
    {
        AchievementCatalog.Sync(_host.Factory, Achievements.Defaults.Take(3).ToList());

        await Seed().StartAsync(CancellationToken.None);

        Assert.Equal(Achievements.Defaults.Select(definition => definition.Id), Ids());
    }

    [Fact]
    public async Task Start_Twice_AddsNothingTheSecondTime()
    {
        await Seed().StartAsync(CancellationToken.None);
        await Seed().StartAsync(CancellationToken.None);

        Assert.Equal(Achievements.Defaults.Count, Ids().Count);
    }
}
