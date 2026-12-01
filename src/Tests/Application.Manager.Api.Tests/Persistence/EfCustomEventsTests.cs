using Application.Manager.Api.Persistence;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Persistence;

/// <summary>The custom events in <c>custom_events</c>, and a database that does not have the table yet.</summary>
public sealed class EfCustomEventsTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => _host.Dispose();

    private EfGameplayConfigStore Store() => new(_host.Factory, _time);

    private static CustomEventDefinition Rush() => new()
    {
        Id = "gold-rush", Status = CustomEventStatus.Live, NameEn = "Gold rush", NamePt = "Corrida do ouro", TextEn = "{n}: {s}s",
        Icon = "game-icons:two-coins", Colour = "#ffd23f", Sound = "shower", TintColour = "#000000", TintAlpha = 0.3, Compass = false,
        MinIntervalSeconds = 120, MaxIntervalSeconds = 240, MinPlayers = 2, DurationSeconds = 30, WarningSeconds = 4, Place = CustomEventPlace.AroundSnake, Radius = 250,
        Effects =
        [
            new CustomEventEffect { Block = CustomEventBlock.FoodRain, PerSecond = 12, ValueFactor = 4, FromSecond = 2, ToSecond = 20 },
            new CustomEventEffect { Block = CustomEventBlock.Strikes, Count = 8, StrikeRadius = 90, Look = WorldStrikeKind.Meteor, HeadsToo = true },
            new CustomEventEffect { Block = CustomEventBlock.AreaEffect, Effect = "Regeneration", Amount = 20 },
        ],
    };

    [Fact]
    public void ASavedRecipe_IsReadBackTheSame_ByAnotherManager()
    {
        Store().Update(GameplayConfig.Defaults with { CustomEvents = [Rush(), Rush() with { Id = "second", Status = CustomEventStatus.Off }] });

        var read = Store().Current.Config.CustomEvents;

        Assert.Equal(["gold-rush", "second"], read.Select(definition => definition.Id));
        Assert.True(CustomEventRules.Same(Rush(), read[0]), System.Text.Json.JsonSerializer.Serialize(read[0], GameplayConfig.Json));
        using var context = _host.Factory.CreateDbContext();
        var row = context.CustomEvents.Single(row => row.Id == "gold-rush");
        Assert.Equal(2, row.Status);
        Assert.True(row.Danger > 0);
        Assert.True(row.CostBytes > 0);
        Assert.Contains("\"effects\"", row.Definition);
    }

    [Fact]
    public void ASaveKeepsWhenARecipeWasFirstMade()
    {
        var store = Store();
        store.Update(GameplayConfig.Defaults with { CustomEvents = [Rush()] });
        _time.Advance(TimeSpan.FromHours(1));
        store.Update(GameplayConfig.Defaults with { CustomEvents = [Rush() with { Radius = 300 }] });

        using var context = _host.Factory.CreateDbContext();
        var row = context.CustomEvents.Single();
        Assert.Equal(row.CreatedAt.AddHours(1), row.UpdatedAt);
    }

    private void DropTheTable()
    {
        using var context = _host.Factory.CreateDbContext();
        context.Database.ExecuteSqlRaw("DROP TABLE custom_events");
    }

    [Fact]
    public void WithoutTheTable_TheConfigIsReadAndSavedAsBefore_WithNoCustomEvents()
    {
        Store().Update(GameplayConfig.Defaults);
        DropTheTable();

        var store = Store();
        Assert.Empty(store.Current.Config.CustomEvents);
        var saved = store.Update(store.Current.Config with { WorldEvents = store.Current.Config.WorldEvents with { Enabled = false } });

        Assert.False(Store().Current.Config.WorldEvents.Enabled);
        Assert.Equal(saved.Revision, Store().Current.Revision);
    }

    [Fact]
    public void WithoutTheTable_SavingCustomEvents_IsRefusedWithTheReason_AndNothingChanges()
    {
        var before = Store().Current.Revision;
        DropTheTable();

        var refused = Assert.Throws<ArgumentException>(() => Store().Update(GameplayConfig.Defaults with { CustomEvents = [Rush()] }));

        Assert.Contains("CustomEvents", refused.Message);
        Assert.Equal(before, Store().Current.Revision);
    }

    [Fact]
    public void WithoutTheTable_AnEmptyDatabaseIsStillSeeded()
    {
        DropTheTable();

        Assert.NotEmpty(Store().Current.Revision);
    }
}
