using Domain.Game.Rules;
using Library.Commons.Game.Domain.Interfaces.Services;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>The bots a host asked for in a private room play openly as bots, in that room only: nothing they do is kept anywhere.</summary>
public sealed partial class GameStateServiceTests
{
    [Fact]
    public async Task DisconnectPlayer_AnOpenBot_IsOnNoScoreBoard()
    {
        var scores = Substitute.For<IScoreReporter>();
        var service = Build(_perks, scoreReporter: scores);
        var bot = AddPlayer("BOT_luca_07", 500, 500, InitialLength, 30);
        bot.Id = BotIdentity.NewId();
        await service.MovePlayer(_state, bot);

        await service.DisconnectPlayer(_room, bot);

        scores.DidNotReceiveWithAnyArgs().Report(default!, default, default);
    }

    [Fact]
    public async Task DisconnectPlayer_ABotThatPassesForAPerson_IsOnTheScoreBoardsLikeOne()
    {
        var scores = Substitute.For<IScoreReporter>();
        var service = Build(_perks, scoreReporter: scores);
        var bot = AddPlayer("luca_07", 500, 500, InitialLength, 30);
        bot.Id = BotIdentity.NewId();
        await service.MovePlayer(_state, bot);

        await service.DisconnectPlayer(_room, bot);

        scores.Received(1).Report("luca_07", null, 30);
    }
}
