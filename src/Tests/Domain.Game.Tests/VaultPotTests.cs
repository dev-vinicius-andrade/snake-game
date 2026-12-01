using Domain.Game.Rules;

namespace Domain.Game.Tests;

public sealed class VaultPotTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Bo = Guid.NewGuid();
    private static readonly Guid Cy = Guid.NewGuid();

    private static long MassOf(IReadOnlyList<VaultShare> shares, Guid snake) => shares.Single(share => share.Snake == snake).Mass;

    [Fact]
    public void Split_InProportionToTheDamage_WhenItDividesEvenly()
    {
        var shares = VaultPot.Split(160, [new VaultDamage(Ana, 25), new VaultDamage(Bo, 10), new VaultDamage(Cy, 5)]);

        Assert.Equal((100L, 40L, 20L), (MassOf(shares, Ana), MassOf(shares, Bo), MassOf(shares, Cy)));
    }

    [Fact]
    public void Split_OneSnakeAlone_TakesTheWholePot()
    {
        var shares = VaultPot.Split(160, [new VaultDamage(Ana, 40)]);

        Assert.Equal(160, Assert.Single(shares).Mass);
    }

    [Fact]
    public void Split_TheMassLeftByRounding_GoesToTheLargestRemainders_SoNothingIsMadeOrLost()
    {
        // 100 / 3 is 33.33 each: 99 by rounding down, and the 1 left goes to one of them.
        var shares = VaultPot.Split(100, [new VaultDamage(Ana, 1), new VaultDamage(Bo, 1), new VaultDamage(Cy, 1)]);

        Assert.Equal(100, shares.Sum(share => share.Mass));
        Assert.Equal([34L, 33L, 33L], shares.Select(share => share.Mass).ToArray());
    }

    [Fact]
    public void Split_ARemainderGoesFirstToTheBiggerFraction()
    {
        // 10 * 7 / 9 = 7.78 and 10 * 2 / 9 = 2.22: 7 and 2 by rounding down, and the 1 left goes to the 0.78.
        var shares = VaultPot.Split(10, [new VaultDamage(Ana, 2), new VaultDamage(Bo, 7)]);

        Assert.Equal((2L, 8L), (MassOf(shares, Ana), MassOf(shares, Bo)));
    }

    [Fact]
    public void Split_EqualFractions_FavourMoreDamage_ThenWhoHitFirst()
    {
        // 7 * 3 / 6 = 3.5 and 7 * 3 / 6 = 3.5 tie with nothing between them: the first in the list wins the one left.
        var tie = VaultPot.Split(7, [new VaultDamage(Bo, 3), new VaultDamage(Ana, 3)]);
        Assert.Equal((4L, 3L), (MassOf(tie, Bo), MassOf(tie, Ana)));

        // 5 * 1 / 4 = 1.25 and 5 * 3 / 4 = 3.75, then 1 left: it goes to the 0.75.
        var bigger = VaultPot.Split(5, [new VaultDamage(Ana, 1), new VaultDamage(Bo, 3)]);
        Assert.Equal((1L, 4L), (MassOf(bigger, Ana), MassOf(bigger, Bo)));
    }

    [Theory]
    [InlineData(160, new[] { 13, 7, 11, 9 })]
    [InlineData(1, new[] { 1, 1, 1 })]
    [InlineData(9999, new[] { 3, 5, 7, 11, 13 })]
    [InlineData(10000, new[] { 10000, 1 })]
    [InlineData(37, new[] { 1 })]
    public void Split_AlwaysSharesOutExactlyThePot(long pot, int[] hits)
    {
        var damage = hits.Select(hit => new VaultDamage(Guid.NewGuid(), hit)).ToArray();

        var shares = VaultPot.Split(pot, damage);

        Assert.Equal(pot, shares.Sum(share => share.Mass));
        Assert.All(shares, share => Assert.InRange(share.Mass, 0, pot));
        Assert.Equal(damage.Select(entry => entry.Snake), shares.Select(share => share.Snake));
    }

    [Fact]
    public void Split_NoPot_GivesEveryoneNothing()
    {
        var shares = VaultPot.Split(0, [new VaultDamage(Ana, 3), new VaultDamage(Bo, 1)]);

        Assert.All(shares, share => Assert.Equal(0, share.Mass));
    }

    [Fact]
    public void Split_NobodyDamagedIt_SharesNothing()
    {
        Assert.Empty(VaultPot.Split(160, []));
    }

    [Fact]
    public void Split_ASnakeWithNoDamage_GetsNothing_AndTheOthersShareAll()
    {
        var shares = VaultPot.Split(90, [new VaultDamage(Ana, 0), new VaultDamage(Bo, 2), new VaultDamage(Cy, 1)]);

        Assert.Equal((0L, 60L, 30L), (MassOf(shares, Ana), MassOf(shares, Bo), MassOf(shares, Cy)));
    }
}
