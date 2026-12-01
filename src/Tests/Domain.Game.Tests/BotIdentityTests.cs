using System.Text.RegularExpressions;
using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class BotIdentityTests
{
    [Fact]
    public void PublicId_OfAPerson_IsItsConnectionId()
        => Assert.Equal("kq3PZt0dVn1xw8sLr2aYbA", BotIdentity.PublicId("kq3PZt0dVn1xw8sLr2aYbA"));

    [Fact]
    public void PublicId_OfABotSnake_DoesNotSayItIsOne_AndLooksLikeAConnectionId()
    {
        var id = BotIdentity.NewId();

        var shown = BotIdentity.PublicId(id);

        Assert.DoesNotContain("bot", shown, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(new Regex("^[A-Za-z0-9_-]{22}$"), shown);
        Assert.False(BotIdentity.IsBot(shown));
    }

    [Fact]
    public void PublicId_OfABotSnake_IsTheSameEveryTime_AndItsOwn()
    {
        var (one, other) = (BotIdentity.NewId(), BotIdentity.NewId());

        Assert.Equal(BotIdentity.PublicId(one), BotIdentity.PublicId(one));
        Assert.NotEqual(BotIdentity.PublicId(one), BotIdentity.PublicId(other));
    }

    [Fact]
    public void PublicId_OfNothing_IsNothing()
        => Assert.Null(BotIdentity.PublicId(null));
}
