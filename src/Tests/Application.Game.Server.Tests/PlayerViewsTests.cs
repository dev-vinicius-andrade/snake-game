using Application.Game.Server.Services;

namespace Application.Game.Server.Tests;

public sealed class PlayerViewsTests
{
    private readonly PlayerViews _views = new();

    [Fact]
    public void Of_AConnectionThatSaidNothing_IsNothing()
    {
        Assert.Null(_views.Of("c1"));
    }

    [Fact]
    public void Set_KeepsWhatTheConnectionSaid()
    {
        _views.Set("c1", 1200, 700);

        Assert.Equal(new ViewSize(1200, 700), _views.Of("c1"));
    }

    [Fact]
    public void Set_CutsAClaimToWhatAScreenCanShow()
    {
        _views.Set("c1", 1_000_000, 1);

        Assert.Equal(new ViewSize(PlayerViews.Largest, PlayerViews.Smallest), _views.Of("c1"));
    }

    [Theory]
    [InlineData(double.NaN, 700)]
    [InlineData(1200, double.PositiveInfinity)]
    public void Set_IgnoresWhatIsNotANumber(double width, double height)
    {
        _views.Set("c1", width, height);

        Assert.Null(_views.Of("c1"));
    }

    [Fact]
    public void Remove_ForgetsTheConnection()
    {
        _views.Set("c1", 1200, 700);

        _views.Remove("c1");

        Assert.Null(_views.Of("c1"));
    }
}
