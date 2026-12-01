using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

public sealed partial class GameStateServiceTests
{
    [Fact]
    public void StrikeArea_OfACustomEventWithoutHeads_SparesTheHead_AndNeverKills()
    {
        var victim = AddPlayer("victim", 500, 500, length: 15, score: 9);

        var died = _service.StrikeArea(_state, Middle(500), Middle(500), 5, WorldStrikeKind.Lightning, headsToo: false);

        Assert.Empty(died);
        Assert.True(victim.IsAlive);
        Assert.Equal(9, victim.Score);
    }

    [Fact]
    public void StrikeArea_OfACustomEventWithoutHeads_StillTakesTheBodyItReaches()
    {
        var victim = AddPlayer("victim", 500, 500, length: 15, score: 20);

        _service.StrikeArea(_state, Middle(victim.Path[1].X), Middle(500), HeadSize * 1.2, WorldStrikeKind.Meteor, headsToo: false);

        Assert.True(victim.Score < 20);
        Assert.Equal(20 - victim.Score, _state.Foods.Values.Sum(food => food.Value));
    }

    [Fact]
    public void StrikeArea_OfACustomEventWithHeads_IsTheStrikeOfLightning()
    {
        var victim = AddPlayer("victim", 500, 500, length: 15, score: 9);

        var died = _service.StrikeArea(_state, Middle(500), Middle(500), 5, WorldStrikeKind.Lightning, headsToo: true);

        Assert.Same(victim, Assert.Single(died));
    }

    [Fact]
    public void RainFood_PutsFoodOfThatValueThere_UntilTheRoomHoldsItsShare()
    {
        var service = Build(_perks, server: new Library.Commons.Game.Domain.Entities.Configurations.ServerConfiguration
        {
            RoomsConfiguration = new Library.Commons.Game.Domain.Entities.Configurations.RoomsConfiguration { MaxFoods = 1, Width = 1920, Height = 1080 }
        });
        var food = service.RainFood(_state, 300.4, 200.6, 4, 1.5);

        Assert.NotNull(food);
        Assert.Equal(4, food!.Value);
        Assert.Equal((300.0, 201.0), (food.Position.X, food.Position.Y));
        Assert.Same(food, _state.Foods[food.Guid]);
        Assert.NotNull(service.RainFood(_state, 300, 200, 4, 1.5));
        Assert.Null(service.RainFood(_state, 300, 200, 4, 1.5));
    }

    [Fact]
    public void RefreshPowerUp_GivesTheEffectForAWhile_AndAutoFireShows()
    {
        var snake = AddPlayer("snake", 500, 500);
        var until = _clock.GetUtcNow().AddMilliseconds(600);

        _service.RefreshPowerUp(_state, snake, "AutoFire", 0, until);

        Assert.Equal(new ActivePowerUp("AutoFire", 0, until), Assert.Single(snake.PowerUps));
        Assert.True(snake.AutoFire);
    }

    [Fact]
    public void RefreshPowerUp_Invulnerable_ProtectsTheSnakeAsARewardDoes()
    {
        var snake = AddPlayer("snake", 500, 500);
        var until = _clock.GetUtcNow().AddMilliseconds(600);

        _service.RefreshPowerUp(_state, snake, PowerUpKind.Invulnerable, 0, until);

        Assert.Equal(until, snake.ProtectedUntil);
    }
}
