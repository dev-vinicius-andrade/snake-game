using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The tier of each achievement of the game, pinned: it says how hard the achievement is by the rubric of docs/ACHIEVEMENTS.md, so a change of
/// a tier is a decision, not an accident. And no achievement asks for what a snake cannot be.
/// </summary>
public sealed class AchievementDifficultyTests
{
    private const string C = AchievementTiers.Common, U = AchievementTiers.Uncommon, R = AchievementTiers.Rare, E = AchievementTiers.Epic,
        L = AchievementTiers.Legendary, Q = AchievementTiers.Unique;

    private static readonly Dictionary<string, string> Expected = new()
    {
        ["first-steps"] = C, ["regular"] = C, ["marathon"] = U, ["first-blood"] = C, ["hunter"] = U, ["slayer"] = R, ["rampage"] = R,
        ["glutton"] = C, ["big-snake"] = C, ["giant"] = U, ["high-score"] = U, ["champion"] = R, ["treasure-hunter"] = C,
        ["boss-slayer"] = U, ["boss-hunter"] = R, ["lightning-rod"] = U, ["meteor-magnet"] = U, ["veteran"] = R, ["hooked"] = R,
        ["apex"] = E, ["fruit-fanatic"] = U, ["never-give-up"] = U, ["legend"] = E, ["world-eater"] = E, ["prize-hoarder"] = U,
        ["turret-terror"] = E, ["trigger-happy"] = C, ["bullet-storm"] = U, ["sharpshooter"] = C, ["dead-eye"] = U,
        ["wrecking-ball"] = U, ["demolition"] = R, ["chop-chop"] = C, ["butcher"] = C, ["speed-demon"] = C, ["afterburner"] = R,
        ["survivor"] = C, ["ghost-snake"] = R, ["all-you-can-eat"] = C, ["bottomless"] = R, ["first-prize"] = C, ["centurion"] = E,
        ["die-hard"] = E, ["high-roller"] = E, ["massacre"] = E, ["harvest"] = E, ["jackpot"] = R, ["storm-chaser"] = R, ["crater"] = R,
        ["arsenal"] = E, ["sniper"] = R, ["shredder"] = U, ["annihilator"] = E, ["lightspeed"] = E, ["turret-nemesis"] = L,
        ["black-hole"] = E, ["immortal"] = E, ["warlord"] = L, ["no-lifer"] = L, ["unstoppable"] = L, ["titan"] = L, ["myth"] = L,
        ["bounty-hunter"] = U, ["maze-runner"] = U, ["eye-of-the-storm"] = C, ["cannibal"] = U, ["headhunter"] = E,
        ["labyrinth-lord"] = E, ["last-one-standing"] = R, ["devourer"] = E, ["blitz"] = R, ["killing-spree"] = E,
        ["one-snake-army"] = L, ["exterminator"] = L, ["siege-breaker"] = E, ["turret-crusher"] = L, ["lucky-streak"] = U,
        ["manhunt"] = L, ["feast"] = E, ["meat-grinder"] = R, ["gunslinger"] = E, ["deathless"] = L,
        ["storm-warrior"] = E, ["alpha-wolf"] = E, ["triple-threat"] = L, ["reign-of-terror"] = L,
        ["pioneer"] = Q, ["first-reaper"] = Q, ["first-siege"] = Q, ["score-king"] = Q, ["apex-killer"] = Q, ["eternal"] = Q,
    };

    [Fact]
    public void EveryAchievementOfTheGame_HasTheTierTheRubricGivesIt()
    {
        Assert.Equal(Expected.Count, Achievements.Defaults.Count);
        foreach (var definition in Achievements.Defaults)
            Assert.Equal(Expected[definition.Id], definition.Tier);
    }

    [Fact]
    public void Manhunt_ThreeBountiesInOneLife_IsLegendary()
        => Assert.Equal(AchievementTiers.Legendary, Achievements.TierOf("manhunt"));

    [Fact]
    public void TheTiers_AreSpreadOut_NoneIsEmptyAndNoneHasMoreThanAThirdOfTheGame()
    {
        var counts = Achievements.Defaults.GroupBy(definition => definition.Tier).ToDictionary(group => group.Key, group => group.Count());

        Assert.All(AchievementTiers.All, tier => Assert.True(counts.GetValueOrDefault(tier) >= 6, tier));
        Assert.All(counts, pair => Assert.True(pair.Value <= Achievements.Defaults.Count / 3, pair.Key));
    }

    [Fact]
    public void NoAchievement_AsksForALengthTheGameDoesNotAllow()
    {
        var longest = new SnakeRulesOptions().MaxLength;

        Assert.All(Achievements.Defaults.Where(definition => definition.Stat == StatKeys.LongestSnake),
            definition => Assert.True(definition.Threshold <= longest, definition.Id));
    }

    [Fact]
    public void AnAchievementThatAskedForALengthNoSnakeHas_IsReworkedToAScore()
    {
        foreach (var id in new[] { "world-eater", "titan" })
        {
            var rework = Achievements.Reworks.Single(candidate => candidate.Is.Id == id);

            Assert.Equal(StatKeys.LongestSnake, rework.Was.Stat);
            Assert.Equal(StatKeys.BestScore, rework.Is.Stat);
            Assert.Equal(Achievements.Defaults.Single(definition => definition.Id == id), rework.Is);
        }
    }
}
