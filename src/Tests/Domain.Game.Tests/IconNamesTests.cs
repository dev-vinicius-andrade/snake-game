using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

/// <summary>The one definition of the icon names the server accepts (docs/ACHIEVEMENTS.md, Icons).</summary>
public sealed class IconNamesTests
{
    [Theory]
    [InlineData("game-icons:magnet")]
    [InlineData("pixelarticons:trophy")]
    [InlineData("pixelarticons:4k-box")]
    [InlineData("ph:crown-simple-fill")]
    [InlineData("ph:arrow-up-bold")]
    [InlineData("mdi-star-four-points")]
    public void AValidName_IsAccepted(string icon) => Assert.True(IconNames.IsValid(icon));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("trophy")]
    [InlineData("ph:")]
    [InlineData("ph:Crown")]
    [InlineData("ph:crown--fill")]
    [InlineData("ph:-crown")]
    [InlineData("pixelarticons:tro phy")]
    [InlineData("pixelarticons:trophy\"><script>")]
    [InlineData("PH:crown")]
    [InlineData("phosphor:crown")]
    [InlineData("lucide:trophy")]
    [InlineData("mdi-")]
    [InlineData("mdi_trophy")]
    public void AnythingElse_IsRefused(string? icon) => Assert.False(IconNames.IsValid(icon));

    [Fact]
    public void TheShippedSetsAreTheThreeTheClientDraws() => Assert.Equal(["game-icons:", "pixelarticons:", "ph:"], IconNames.SetPrefixes);
}
