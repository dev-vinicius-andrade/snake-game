using Application.Manager.Api.Persistence;
using Library.Commons.Game.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Application.Manager.Api.Tests.Persistence;

public sealed class AchievementCatalogTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static readonly IReadOnlyList<AchievementDefinition> Definitions =
    [
        new("first-steps", "game-icons:snake", "games", 1),
        new("hunter", "game-icons:crosshair", "kills", 25),
    ];

    private List<AchievementRow> Rows()
    {
        using var context = _host.Factory.CreateDbContext();
        return context.Achievements.AsNoTracking().OrderBy(row => row.SortOrder).ToList();
    }

    [Fact]
    public void Sync_PutsEveryDefinitionInTheCatalog_InTheOrderOfTheList()
    {
        AchievementCatalog.Sync(_host.Factory, Definitions);

        Assert.Equal(new[] { "first-steps", "hunter" }, Rows().Select(row => row.Id));
        Assert.Equal(new[] { 0, 1 }, Rows().Select(row => row.SortOrder));
    }

    [Fact]
    public void Sync_TheDefaultsOfTheGame_AllGoIn()
    {
        AchievementCatalog.Sync(_host.Factory, Achievements.Defaults);

        Assert.Equal(Achievements.Defaults.Select(definition => definition.Id), Rows().Select(row => row.Id));
    }

    private static readonly AchievementRework Rework = new(
        new("pioneer", "mdi-flag-checkered", "bestScore", 10000, AchievementTiers.Unique),
        new("pioneer", "mdi-flag-checkered", "bestFoodsInLife", 300, AchievementTiers.Unique, Title: true));

    private void Unlock(Guid account, string achievement)
    {
        using var context = _host.Factory.CreateDbContext();
        context.UnlockedAchievements.Add(new UnlockedAchievementRow { AccountId = account, AchievementId = achievement, UnlockedAt = DateTimeOffset.UnixEpoch });
        context.SaveChanges();
    }

    private List<string> Unlocked()
    {
        using var context = _host.Factory.CreateDbContext();
        return context.UnlockedAchievements.AsNoTracking().Select(row => row.AchievementId).OrderBy(id => id).ToList();
    }

    [Fact]
    public void Sync_AnAchievementTheGameReworked_IsChangedInTheCatalog_WhenItIsStillAsTheGameMadeIt()
    {
        AchievementCatalog.Sync(_host.Factory, [Rework.Was, Definitions[1]]);

        AchievementCatalog.Sync(_host.Factory, [Rework.Is, Definitions[1]], [Rework]);

        var row = Rows().Single(row => row.Id == "pioneer");
        Assert.Equal(("bestFoodsInLife", 300L, true), (row.Stat, row.Threshold, row.Title));
        Assert.Equal(0, row.SortOrder);
    }

    [Fact]
    public void Sync_AReworkedAchievement_IsTakenFromWhoeverHeldItForWhatItUsedToBe()
    {
        AchievementCatalog.Sync(_host.Factory, [Rework.Was, Definitions[1]]);
        Unlock(Guid.NewGuid(), "pioneer");
        Unlock(Guid.NewGuid(), "hunter");

        AchievementCatalog.Sync(_host.Factory, [Rework.Is, Definitions[1]], [Rework]);

        Assert.Equal(new[] { "hunter" }, Unlocked());
    }

    [Fact]
    public void Sync_AReworkedAchievementAnAdminChanged_IsLeftAsTheAdminMadeIt()
    {
        AchievementCatalog.Sync(_host.Factory, [Rework.Was with { Threshold = 7777 }]);
        Unlock(Guid.NewGuid(), "pioneer");

        AchievementCatalog.Sync(_host.Factory, [Rework.Is], [Rework]);

        Assert.Equal(("bestScore", 7777L, false), (Rows().Single().Stat, Rows().Single().Threshold, Rows().Single().Title));
        Assert.Equal(new[] { "pioneer" }, Unlocked());
    }

    [Fact]
    public void Sync_AReworkAlreadyDone_IsNotDoneAgain_SoWhoHoldsItNowKeepsIt()
    {
        AchievementCatalog.Sync(_host.Factory, [Rework.Was]);
        AchievementCatalog.Sync(_host.Factory, [Rework.Is], [Rework]);
        Unlock(Guid.NewGuid(), "pioneer");

        AchievementCatalog.Sync(_host.Factory, [Rework.Is], [Rework]);

        Assert.Equal(new[] { "pioneer" }, Unlocked());
    }

    [Fact]
    public void TheReworksOfTheGame_EachChangeAnAchievementOfTheGame_IntoWhatItIsNow()
    {
        Assert.All(Achievements.Reworks, rework =>
        {
            Assert.Equal(rework.Was.Id, rework.Is.Id);
            Assert.Equal(rework.Is, Achievements.Defaults.Single(definition => definition.Id == rework.Is.Id));
            Assert.NotEqual((rework.Was.Stat, rework.Was.Threshold, rework.Was.Title), (rework.Is.Stat, rework.Is.Threshold, rework.Is.Title));
        });
    }

    [Fact]
    public void TheUniqueAchievementsOfTheGame_AreAllTitles_SoNoneIsOutOfReachOnceSomebodyHasIt()
        => Assert.All(Achievements.Defaults.Where(definition => definition.IsUnique), definition => Assert.True(definition.Title));

    [Fact]
    public void Sync_RunTwice_ChangesNothing()
    {
        AchievementCatalog.Sync(_host.Factory, Definitions);
        AchievementCatalog.Sync(_host.Factory, Definitions);

        Assert.Equal(2, Rows().Count);
    }

    [Fact]
    public void Sync_ADefinitionThatChangedInTheCode_DoesNotOverwriteWhatIsInTheDatabase_BecauseAnAdminMayHaveEditedIt()
    {
        AchievementCatalog.Sync(_host.Factory, Definitions);

        AchievementCatalog.Sync(_host.Factory, [new("first-steps", "game-icons:snake", "games", 3), Definitions[1]]);

        Assert.Equal(1, Rows().Single(row => row.Id == "first-steps").Threshold);
    }

    [Fact]
    public void Sync_ANewDefinition_IsAddedAtTheEnd_WithoutTouchingTheOthers()
    {
        AchievementCatalog.Sync(_host.Factory, Definitions);

        AchievementCatalog.Sync(_host.Factory, [.. Definitions, new("new-one", "game-icons:snake", "games", 9)]);

        Assert.Equal(new[] { "first-steps", "hunter", "new-one" }, Rows().Select(row => row.Id));
    }

    [Fact]
    public void Sync_ADefinitionThatWasRemoved_StaysBecausePlayersMayHaveUnlockedIt()
    {
        AchievementCatalog.Sync(_host.Factory, Definitions);

        AchievementCatalog.Sync(_host.Factory, [Definitions[0]]);

        Assert.Contains(Rows(), row => row.Id == "hunter");
    }
}
