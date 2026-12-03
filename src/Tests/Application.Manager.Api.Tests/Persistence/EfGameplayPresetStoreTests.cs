using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Persistence;
using Domain.Game.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Persistence;

/// <summary>The presets in <c>gameplay_presets</c>, and a database that does not have the table yet (the migration GameplayPresets not applied).</summary>
public sealed class EfGameplayPresetStoreTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private EfGameplayPresetStore Store() => new(_host.Factory);

    private static GameplayPreset Preset(string name, long cost, string by = "admin")
        => new(name, new Dictionary<string, JsonElement> { ["snakeRules.shotCostMass"] = JsonSerializer.SerializeToElement(cost) }, by,
            new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void APreset_IsSaved_ReadBackInAnyCase_ReplacedOnlyWhenAsked_AndDeleted()
    {
        var store = Store();

        Assert.Null(store.Unavailable);
        Assert.Equal(PresetSaveStatus.Saved, store.Save(Preset("Night", 3), replace: false));
        Assert.Equal(PresetSaveStatus.Exists, Store().Save(Preset("night", 4), replace: false));
        var read = Store().Get("NIGHT")!;
        Assert.Equal(("Night", 3L, "admin"), (read.Name, read.Values["snakeRules.shotCostMass"].GetInt64(), read.CreatedBy));
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero), read.CreatedAt);

        Assert.Equal(PresetSaveStatus.Saved, Store().Save(Preset("night", 4, "admin-1"), replace: true));
        var replaced = Assert.Single(Store().List());
        Assert.Equal(("night", 4L, "admin-1"), (replaced.Name, replaced.Values["snakeRules.shotCostMass"].GetInt64(), replaced.CreatedBy));

        Assert.True(Store().Delete("NIGHT"));
        Assert.Empty(Store().List());
        Assert.False(Store().Delete("night"));
    }

    [Fact]
    public void WithoutTheTable_NoneIsListed_NoneIsSaved_WithTheReason_AndTheConfigStillWorks()
    {
        using (var context = _host.Factory.CreateDbContext()) context.Database.ExecuteSqlRaw("DROP TABLE gameplay_presets");
        var store = Store();

        Assert.Equal(EfGameplayPresetStore.NoTable, store.Unavailable);
        Assert.Empty(store.List());
        Assert.Null(store.Get("night"));
        Assert.Equal(PresetSaveStatus.NotKept, store.Save(Preset("night", 3), replace: false));
        Assert.False(store.Delete("night"));
        var config = new EfGameplayConfigStore(_host.Factory, new FakeTimeProvider());
        var saved = config.Update(GameplayConfig.Defaults with { Rooms = new RoomLifetimeOptions { EmptyPrivateRoomMinutes = 9, MaxPrivateRoomMinutes = 90 } });
        Assert.Equal(saved.Revision, config.Current.Revision);
    }

    [Fact]
    public void ThroughTheTransfer_WithoutTheTable_SavingSaysWhy()
    {
        using (var context = _host.Factory.CreateDbContext()) context.Database.ExecuteSqlRaw("DROP TABLE gameplay_presets");
        var transfer = new GameSettingsTransfer(new GameSettingsService(new GameplayConfigStore()), Store());

        var saved = transfer.SavePreset("night", false, new GameSettingsActor(GameSettingsChannels.Admin, "admin"), isOwner: false);

        Assert.Equal(PresetSaveStatus.NotKept, saved.Status);
        Assert.Equal(EfGameplayPresetStore.NoTable, saved.Error);
        Assert.Equal(EfGameplayPresetStore.NoTable, transfer.PresetsUnavailable);
    }
}
