using System.Text.Json;
using Application.Game.Server.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Server.Entities.Hub.Events;

namespace Application.Game.Server.Tests;

/// <summary>The tally of the own life on the wire (<see cref="SnapshotEvent.Me"/>): small, only for the player it is about, and absent while empty.</summary>
public sealed class SnapshotTallyTests
{
    private static readonly JsonSerializerOptions Options = GameJsonOptions.Create();

    private static SnapshotEvent Whole() => new() { Room = new SnapshotRoom { Guid = Guid.NewGuid(), Width = 1920, Height = 1080 }, Snakes = [], Shots = [] };

    [Fact]
    public void AnEmptyTally_ChangesNothing_NotEvenTheInstance_AndTheJsonHasNoMe()
    {
        var whole = Whole();

        var mine = SnapshotBuilder.WithTally(whole, LifeTally.None);

        Assert.Same(whole, mine);
        Assert.Equal(JsonSerializer.Serialize(whole, Options), JsonSerializer.Serialize(mine, Options));
        Assert.DoesNotContain("\"me\"", JsonSerializer.Serialize(mine, Options));
    }

    [Fact]
    public void ATally_IsSentWithShortKeys_OnlyForWhatIsAboveZero()
    {
        var mine = SnapshotBuilder.WithTally(Whole(), new LifeTally(Kills: 3, Turrets: 0, Vaults: 0, Prizes: 1, Bounties: 0));

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(mine, Options));
        Assert.Equal("{\"k\":3,\"p\":1}", json.RootElement.GetProperty("me").GetRawText());
    }

    [Fact]
    public void ATally_IsAllFiveKeys_WhenAllFiveAreAboveZero()
    {
        var mine = SnapshotBuilder.WithTally(Whole(), new LifeTally(1, 2, 3, 4, 5));

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(mine, Options));
        Assert.Equal("{\"k\":1,\"t\":2,\"v\":3,\"p\":4,\"b\":5}", json.RootElement.GetProperty("me").GetRawText());
    }

    [Fact]
    public void ATally_NeverChangesTheSnapshotOfTheRoom_ThatOtherPlayersAreSent()
    {
        var whole = Whole();

        var mine = SnapshotBuilder.WithTally(whole, new LifeTally(1, 0, 0, 0, 0));

        Assert.NotSame(whole, mine);
        Assert.Null(whole.Me);
        Assert.DoesNotContain("\"me\"", JsonSerializer.Serialize(whole, Options));
    }

    [Fact]
    public void ATally_IsNotInTheSnakesOfTheSnapshot()
    {
        var mine = SnapshotBuilder.WithTally(Whole() with { Snakes = [new SnapshotSnake { Guid = Guid.NewGuid() }] }, new LifeTally(9, 9, 9, 9, 9));

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(mine, Options));
        Assert.DoesNotContain("\"k\"", json.RootElement.GetProperty("snakes").GetRawText());
    }
}
