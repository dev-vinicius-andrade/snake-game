using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

public sealed class BotDifficultiesTests
{
    private static readonly double[] Rolls = [0, 0.2, 0.5, 0.8, 0.999];

    private static IEnumerable<BotSkill> All(BotDifficulty difficulty)
        => Rolls.SelectMany(sight => Rolls.SelectMany(aggression => Rolls.Select(reaction => BotDifficulties.SkillFor(difficulty, sight, aggression, reaction))));

    [Fact]
    public void Normal_IsAsVariedAsTheBotsThatFillAPublicRoom()
    {
        foreach (var roll in Rolls)
            Assert.Equal(BotSkill.From(roll, 1 - roll, roll), BotDifficulties.SkillFor(BotDifficulty.Normal, roll, 1 - roll, roll));
    }

    [Fact]
    public void Easy_TheSharpestEasyBot_IsStillWorseThanTheClumsiestHardOne()
    {
        var sharpestEasy = BotDifficulties.SkillFor(BotDifficulty.Easy, 0.999, 0.999, 0);
        var clumsiestHard = BotDifficulties.SkillFor(BotDifficulty.Hard, 0, 0, 0.999);

        Assert.True(sharpestEasy.Lookahead < clumsiestHard.Lookahead);
        Assert.True(sharpestEasy.SenseRadius < clumsiestHard.SenseRadius);
        Assert.True(sharpestEasy.Aggression < clumsiestHard.Aggression);
        Assert.True(sharpestEasy.ReactionMilliseconds > clumsiestHard.ReactionMilliseconds);
    }

    [Fact]
    public void Easy_SeesLittle_ReactsSlowly_AndSeldomShoots()
    {
        Assert.All(All(BotDifficulty.Easy), skill =>
        {
            Assert.InRange(skill.Lookahead, 140, 196);
            Assert.InRange(skill.SenseRadius, 350, 508);
            Assert.InRange(skill.Aggression, 0, 0.3);
            Assert.InRange(skill.ReactionMilliseconds, 266, 350);
        });
    }

    [Fact]
    public void Hard_SeesFar_ReactsFast_AndShootsOften()
    {
        Assert.All(All(BotDifficulty.Hard), skill =>
        {
            Assert.InRange(skill.Lookahead, 244, 300);
            Assert.InRange(skill.SenseRadius, 642, 800);
            Assert.InRange(skill.Aggression, 0.6, 1);
            Assert.InRange(skill.ReactionMilliseconds, 110, 194);
        });
    }

    [Theory]
    [InlineData(BotDifficulty.Easy)]
    [InlineData(BotDifficulty.Normal)]
    [InlineData(BotDifficulty.Hard)]
    public void AnyDifficulty_StaysBetweenTheClumsiestAndTheSharpestBot(BotDifficulty difficulty)
    {
        var (clumsiest, sharpest) = (BotSkill.From(0, 0, 1), BotSkill.From(1, 1, 0));

        Assert.All(All(difficulty), skill =>
        {
            Assert.InRange(skill.Lookahead, clumsiest.Lookahead, sharpest.Lookahead);
            Assert.InRange(skill.Aggression, clumsiest.Aggression, sharpest.Aggression);
            Assert.InRange(skill.ReactionMilliseconds, sharpest.ReactionMilliseconds, clumsiest.ReactionMilliseconds);
        });
    }

    [Fact]
    public void Names_AreTheOnesTheWireUses_InTheOrderAHostSeesThem()
        => Assert.Equal(["easy", "normal", "hard"], BotDifficulties.Names);
}
