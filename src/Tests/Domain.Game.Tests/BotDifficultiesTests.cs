using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Tests;

public sealed class BotDifficultiesTests
{
    private static readonly double[] Rolls = [0, 0.2, 0.5, 0.8, 0.999];

    private static IEnumerable<BotSkill> All(BotDifficulty difficulty)
        => Rolls.SelectMany(sight => Rolls.SelectMany(aggression => Rolls.SelectMany(reaction => Rolls.Select(hand
            => BotDifficulties.SkillFor(difficulty, sight, aggression, reaction, aim: hand, greed: hand, composure: hand)))));

    [Fact]
    public void Normal_IsAsVariedAsTheBotsThatFillAPublicRoom()
    {
        foreach (var roll in Rolls)
            Assert.Equal(BotSkill.From(roll, 1 - roll, roll), BotDifficulties.SkillFor(BotDifficulty.Normal, roll, 1 - roll, roll));
    }

    [Fact]
    public void Easy_TheSharpestEasyBot_IsStillWorseThanTheClumsiestHardOne()
    {
        var sharpestEasy = BotDifficulties.SkillFor(BotDifficulty.Easy, 0.999, 0.999, 0, aim: 0.999, composure: 0.999);
        var clumsiestHard = BotDifficulties.SkillFor(BotDifficulty.Hard, 0, 0, 0.999, aim: 0, composure: 0);

        Assert.True(sharpestEasy.Lookahead < clumsiestHard.Lookahead);
        Assert.True(sharpestEasy.SenseRadius < clumsiestHard.SenseRadius);
        Assert.True(sharpestEasy.Aggression < clumsiestHard.Aggression);
        Assert.True(sharpestEasy.ReactionMilliseconds > clumsiestHard.ReactionMilliseconds);
        Assert.True(sharpestEasy.Aim < clumsiestHard.Aim);
        Assert.True(sharpestEasy.Composure < clumsiestHard.Composure);
    }

    [Fact]
    public void Easy_SeesLittle_ReactsSlowly_SeldomShoots_AimsBadly_AndSlipsOften()
    {
        Assert.All(All(BotDifficulty.Easy), skill =>
        {
            Assert.InRange(skill.Lookahead, 140, 196);
            Assert.InRange(skill.SenseRadius, 350, 508);
            Assert.InRange(skill.Aggression, 0, 0.3);
            Assert.InRange(skill.ReactionMilliseconds, 266, 350);
            Assert.InRange(skill.Aim, 0, 0.35);
            Assert.InRange(skill.Composure, 0, 0.35);
        });
    }

    [Fact]
    public void Hard_SeesFar_ReactsFast_ShootsOften_AimsWell_AndSeldomSlips()
    {
        Assert.All(All(BotDifficulty.Hard), skill =>
        {
            Assert.InRange(skill.Lookahead, 244, 300);
            Assert.InRange(skill.SenseRadius, 642, 800);
            Assert.InRange(skill.Aggression, 0.6, 1);
            Assert.InRange(skill.ReactionMilliseconds, 110, 194);
            Assert.InRange(skill.Aim, 0.65, 1);
            Assert.InRange(skill.Composure, 0.65, 1);
        });
    }

    [Theory]
    [InlineData(BotDifficulty.Easy)]
    [InlineData(BotDifficulty.Normal)]
    [InlineData(BotDifficulty.Hard)]
    public void Greed_IsATaste_NotASkill_AnyAtEveryDifficulty(BotDifficulty difficulty)
    {
        Assert.Equal(0, BotDifficulties.SkillFor(difficulty, 0.5, 0.5, 0.5, greed: 0).Greed);
        Assert.Equal(0.9, BotDifficulties.SkillFor(difficulty, 0.5, 0.5, 0.5, greed: 0.9).Greed, 9);
    }

    [Fact]
    public void Draw_TheSameSeed_GivesTheSamePersonality_OthersDiffer_AllInTheBandsOfTheDifficulty()
    {
        BotSkill DrawFrom(ulong seed, BotDifficulty difficulty)
        {
            var dice = new BotDice(seed);
            return BotDifficulties.Draw(difficulty, ref dice);
        }

        Assert.Equal(DrawFrom(9, BotDifficulty.Hard), DrawFrom(9, BotDifficulty.Hard));
        var hard = Enumerable.Range(0, 50).Select(seed => DrawFrom((ulong)seed, BotDifficulty.Hard)).ToArray();
        Assert.Equal(50, hard.Distinct().Count());
        Assert.All(hard, skill => Assert.InRange(skill.Aim, 0.65, 1));
        var normal = Enumerable.Range(0, 200).Select(seed => DrawFrom((ulong)seed, BotDifficulty.Normal)).ToArray();
        Assert.Contains(normal, skill => skill.Aim < 0.2);
        Assert.Contains(normal, skill => skill.Aim > 0.8);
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
