using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Interfaces.Entities;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>The skills of a snake's account count as much as its room lets them: not at all unless the room says so (docs/PROGRESSION.md).</summary>
public sealed partial class GameStateServiceTests
{
    private static readonly Dictionary<string, int> RangeSkills = new() { ["aim"] = 2, ["range"] = 5 };

    private async Task<double> RangeOfAShot(double cap, IReadOnlyDictionary<string, int> skills)
    {
        SizeRoom(5760, 3240);
        _room.Gameplay = new RoomGameplay { Skills = cap };
        var player = AddPlayer("shooter", 500, 500, score: 5);
        player.Skills = skills;
        double range = 0;
        _obstacleService.When(service => service.Create(
                Arg.Any<ITrackableId>(), Arg.Any<IRoom>(), Arg.Any<IPointAxis>(), Arg.Any<IMovementDirection>(), Arg.Any<int>(), Arg.Any<ITrackableId>(), Arg.Any<double>()))
            .Do(call => range = call.ArgAt<double>(6));

        await _service.Shoot(_state, _room, player);

        return range;
    }

    [Fact]
    public async Task Shoot_InARoomThatDoesNotCountSkills_TheRangeIsAsForAnyone()
        => Assert.Equal(900, await RangeOfAShot(0, RangeSkills), 6);

    [Fact]
    public async Task Shoot_InARoomThatCountsSkillsInFull_TheRangeSkillAddsItsShare()
        => Assert.Equal(900 * 1.15, await RangeOfAShot(1, RangeSkills), 6);

    [Fact]
    public async Task Shoot_InARoomThatCountsHalfOfThem_TheRangeSkillAddsHalf()
        => Assert.Equal(900 * 1.075, await RangeOfAShot(0.5, RangeSkills), 6);

    [Fact]
    public async Task Shoot_ASnakeWithoutSkills_IsAsAnyone_WhateverTheRoom()
        => Assert.Equal(900, await RangeOfAShot(1, new Dictionary<string, int>()), 6);

    [Fact]
    public async Task Shoot_AfterTheSkillNumbersChanged_TheSameSnakesNextShotHasTheNewRange()
    {
        SizeRoom(5760, 3240);
        _room.Gameplay = new RoomGameplay { Skills = 1 };
        var player = AddPlayer("shooter", 500, 500, score: 50);
        player.Skills = RangeSkills;
        var ranges = new List<double>();
        _obstacleService.When(service => service.Create(
                Arg.Any<ITrackableId>(), Arg.Any<IRoom>(), Arg.Any<IPointAxis>(), Arg.Any<IMovementDirection>(), Arg.Any<int>(), Arg.Any<ITrackableId>(), Arg.Any<double>()))
            .Do(call => ranges.Add(call.ArgAt<double>(6)));
        await _service.Shoot(_state, _room, player);

        _skillTree.Reconfigure(SkillTreeSettings.Defaults with { RangePerRank = 0.05 });
        player.ShotCooldownTicks = 0;
        await _service.Shoot(_state, _room, player);

        Assert.Equal(2, ranges.Count);
        Assert.Equal(900 * 1.15, ranges[0], 6);
        Assert.Equal(900 * 1.25, ranges[1], 6);
    }
}
