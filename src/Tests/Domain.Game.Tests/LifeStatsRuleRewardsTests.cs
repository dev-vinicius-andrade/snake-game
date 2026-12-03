using Domain.Game.Rules;
using Domain.Game.Stats;

namespace Domain.Game.Tests;

/// <summary>The coins and experience rule mechanics give a life (docs/RULE_MECHANICS.md): counted within the caps, reported, kept with a kept life.</summary>
public sealed class LifeStatsRuleRewardsTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void RuleCoinsAndXp_AreCountedUpToTheirCapAFiringAndALife()
    {
        var stats = LifeStats.Begin(Start, 10, 6);

        Assert.Equal(50, stats.AddRuleCoins(80));
        Assert.Equal(0, stats.AddRuleCoins(-5));
        Assert.Equal(100, stats.AddRuleXp(500));
        for (var firing = 0; firing < 10; firing++)
        {
            stats.AddRuleCoins(50);
            stats.AddRuleXp(100);
        }

        Assert.Equal((RuleMechanicLimits.MaxCoinsPerLife, RuleMechanicLimits.MaxXpPerLife), (stats.RuleCoins, stats.RuleXp));
    }

    [Fact]
    public void TheReport_CarriesThem_AndALifeWithoutThemReportsNone()
    {
        var stats = LifeStats.Begin(Start, 10, 6);
        stats.AddRuleCoins(30);
        stats.AddRuleXp(70);

        var report = stats.Finish(Start.AddMinutes(1), Guid.NewGuid());
        var none = LifeStats.Begin(Start, 10, 6).Finish(Start.AddMinutes(1), Guid.NewGuid());

        Assert.Equal((30L, 70L), (report.RuleCoins, report.RuleXp));
        Assert.Equal((0L, 0L), (none.RuleCoins, none.RuleXp));
    }

    [Fact]
    public void AKeptLife_KeepsThem_SoTheCapsOfALifeHoldAcrossIt()
    {
        var stats = LifeStats.Begin(Start, 10, 6);
        for (var firing = 0; firing < 3; firing++) stats.AddRuleCoins(50);

        var state = stats.Export(Start.AddMinutes(1));
        var resumed = LifeStats.Resume(state, Start.AddMinutes(5));

        Assert.True(state.IsPlausible());
        Assert.Equal(50, resumed.AddRuleCoins(50));
        Assert.Equal(0, resumed.AddRuleCoins(50));
        Assert.False((state with { RuleCoins = RuleMechanicLimits.MaxCoinsPerLife + 1 }).IsPlausible());
    }
}
