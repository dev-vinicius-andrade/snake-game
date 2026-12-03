using Domain.Game.Entities;
using Domain.Game.Keeping;
using Domain.Game.Rules;
using Domain.Game.Services;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Configurations;
using Library.Commons.Game.Domain.Enums;
using Library.Commons.Game.Domain.Interfaces.Entities;
using Library.Commons.Game.Domain.Interfaces.Services;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Domain.Game.Tests;

/// <summary>
/// The moments <see cref="GameStateService"/> tells the rule mechanics (docs/RULE_MECHANICS.md), each with its inputs, and the paths their effects go
/// through (<see cref="IRuleWorld"/>), on the real game state.
/// </summary>
public sealed partial class GameStateServiceTests
{
    /// <summary>A rule for every trigger, so the game tells every moment.</summary>
    private static RuleMechanicDefinition[] OnEveryTrigger() => Enum.GetValues<RuleTrigger>().Select(trigger => new RuleMechanicDefinition
    {
        Id = $"on-{trigger.ToString().ToLowerInvariant()}", Status = RuleMechanicStatus.Live, Trigger = trigger, EverySeconds = trigger == RuleTrigger.Tick ? 5 : null,
        Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.GiveMass, Amount = "0" }],
    }).ToArray();

    private (GameStateService Service, RuleMoments Moments) WithRules(MassDamageRules? damage = null, params RuleMechanicDefinition[] rules)
    {
        var moments = new RuleMoments(new RuleMechanicCatalog(rules));
        return (BuildWith(moments, damage), moments);
    }

    private GameStateService BuildWith(RuleMoments moments, MassDamageRules? damage = null, IStatsReporter? stats = null)
        => new(
            Options.Create(new ServerConfiguration()),
            Options.Create(new SnakeConfiguration { Speed = 15, HeadSize = HeadSize, InitialSnakeSize = InitialLength - 1 }),
            _playerService, _playerRooms, _roomsService, _states, new TrackableIdGeneratorService(), _knownDirections, _axes, _tickRate, _obstacleService,
            new SnakeSizeRules(_rules), new SnakeCollisionRules(), new DeathDropRules(_rules), new SnakeBodyRules(), new BodyShotRules(), new BoostRules(_rules),
            damage ?? _damage, _rules, new ShotCooldownRules(_rules), new HeadingRules(_rules), _perks, _clock, stats, ruleMoments: moments);

    /// <summary>The moments told for the room, in order, taken.</summary>
    private RuleMoment[] Told(RuleMoments moments)
    {
        var spare = new RuleMoment[16];
        var count = moments.Take(_room.Guid, ref spare);
        return spare.Take(count).ToArray();
    }

    private RuleMoment ToldOne(RuleMoments moments, RuleTrigger trigger) => Assert.Single(Told(moments), moment => moment.Trigger == trigger);

    [Fact]
    public async Task WithoutARule_NoMomentIsTold()
    {
        var (service, moments) = WithRules();
        var player = AddPlayer("a", 500, 500);
        AddFood(player.CurrentPosition.X, player.CurrentPosition.Y, 5);

        await service.CheckFoodCollision(_state, player);

        Assert.Empty(Told(moments));
    }

    [Fact]
    public async Task Eating_TellsEat_WithTheFoodsValue_AndTheSnakeAsItIsNow()
    {
        var (service, moments) = WithRules(rules: OnEveryTrigger());
        var player = AddPlayer("a", 500, 500, score: 10);
        player.IsBoosting = true;
        AddFood(player.CurrentPosition.X, player.CurrentPosition.Y, 5);

        await service.CheckFoodCollision(_state, player);

        var eat = ToldOne(moments, RuleTrigger.Eat);
        Assert.Same(player, eat.Snake);
        Assert.Equal((5.0, 15.0, (double)InitialLength, 1.0), (eat.A, eat.Self.Mass, eat.Self.Length, eat.Self.Boosting));
    }

    [Fact]
    public async Task TakingAPrize_TellsPickPerk_WithTheTierOfItsPerk_AndThePerksHeld()
    {
        var (service, moments) = WithRules(rules: OnEveryTrigger());
        var player = AddPlayer("a", 500, 500);
        AddFood(player.CurrentPosition.X, player.CurrentPosition.Y, 1, FoodKind.Prize, credit: 0, grants: "twin");

        await service.CheckFoodCollision(_state, player);

        var pick = ToldOne(moments, RuleTrigger.PickPerk);
        Assert.Equal((1.0, 1.0), (pick.A, pick.B));
    }

    [Fact]
    public async Task AShotOnTheBody_TellsHitToTheShooter_AndHurtToTheSnake_ByAShot()
    {
        var (service, moments) = WithRules(_shipped, OnEveryTrigger());
        var shooter = AddPlayer("shooter", 100, 900, score: 20);
        var target = AddPlayer("target", 500, 500, length: 10, score: 100);
        AddShot(shooter, target.Path[2].X, target.Path[2].Y);

        await service.CheckObstacleCollision(_state, target);

        var lost = 100 - target.Score;
        Assert.True(lost > 0);
        var told = Told(moments);
        var hit = Assert.Single(told, moment => moment.Trigger == RuleTrigger.Hit);
        Assert.Equal((shooter, target, 0.0, (double)lost, 100.0), ((Player)hit.Snake, (Player)hit.Other!, hit.A, hit.B, hit.C));
        var hurt = Assert.Single(told, moment => moment.Trigger == RuleTrigger.Hurt);
        Assert.Equal((target, shooter, 0.0, (double)lost, (double)RuleHurtCause.Shot), ((Player)hurt.Snake, (Player)hurt.Other!, hurt.A, hurt.B, hurt.C));
        Assert.Equal(target.Score, hurt.Self.Mass);
    }

    [Fact]
    public async Task AKillByAShot_TellsHit_Hurt_ThenKill()
    {
        var (service, moments) = WithRules(rules: OnEveryTrigger());
        var shooter = AddPlayer("shooter", 100, 900, score: 7);
        var target = AddPlayer("target", 500, 500, score: 40);
        AddShot(shooter, target.CurrentPosition.X, target.CurrentPosition.Y);

        await service.CheckObstacleCollision(_state, target);

        Assert.False(target.IsAlive);
        var told = Told(moments);
        Assert.Equal(new[] { RuleTrigger.Hit, RuleTrigger.Hurt, RuleTrigger.Kill }, told.Select(moment => moment.Trigger));
        Assert.Equal((1.0, 40.0, 40.0), (told[0].A, told[0].B, told[0].C));
        var kill = told[2];
        Assert.Equal((shooter, target, 40.0, (double)target.Path.Count, 7.0), ((Player)kill.Snake, (Player)kill.Other!, kill.A, kill.B, kill.Self.Mass));
    }

    [Fact]
    public async Task ASnakeThatRunsIntoABody_TellsKill_ToTheSnakeItRanInto()
    {
        var (service, moments) = WithRules(rules: OnEveryTrigger());
        var wall = AddPlayer("wall", 500, 500, length: 10, score: 30);
        var runner = AddPlayer("runner", 0, 0, score: 90);
        runner.Path = [At(wall.Path[3].X, wall.Path[3].Y)];
        runner.CurrentPosition = runner.Path[^1];

        await service.ResolveSnakeCollisions(_state);

        var kill = ToldOne(moments, RuleTrigger.Kill);
        Assert.Equal((wall, runner, 90.0, 30.0), ((Player)kill.Snake, (Player)kill.Other!, kill.A, kill.Self.Mass));
    }

    [Fact]
    public void AStrike_AMine_AndTheZone_TellHurt_WithTheirCause()
    {
        var (service, moments) = WithRules(rules: OnEveryTrigger());
        var player = AddPlayer("a", 500, 500, length: 11, score: 50);

        service.StrikeArea(_state, Middle(player.Path[2].X), Middle(player.Path[2].Y), 10, WorldStrikeKind.Lightning, headsToo: false);
        var strike = ToldOne(moments, RuleTrigger.Hurt);
        Assert.Equal((0.0, (double)RuleHurtCause.Strike), (strike.A, strike.C));
        Assert.True(strike.B > 0);

        AddMine(Middle(player.CurrentPosition.X), Middle(player.CurrentPosition.Y), radius: 20);
        service.ResolveMines(_state);
        Assert.Equal((double)RuleHurtCause.Mine, ToldOne(moments, RuleTrigger.Hurt).C);

        service.ApplyZoneDamage(_state, 1500, 900, 50, 2);
        var zone = ToldOne(moments, RuleTrigger.Hurt);
        Assert.Equal((2.0, (double)RuleHurtCause.Zone), (zone.B, zone.C));
        Assert.Null(zone.Other);
    }

    [Fact]
    public void AStrikeOnTheHead_TellsHurt_OnTheHead()
    {
        var (service, moments) = WithRules(_shipped, OnEveryTrigger());
        var player = AddPlayer("a", 500, 500, length: 11, score: 200);

        service.StrikeArea(_state, Middle(player.CurrentPosition.X), Middle(player.CurrentPosition.Y), 10);

        var hurt = ToldOne(moments, RuleTrigger.Hurt);
        Assert.Equal((1.0, (double)(200 - player.Score), (double)RuleHurtCause.Strike), (hurt.A, hurt.B, hurt.C));
    }

    [Fact]
    public async Task ABoostThatSpendsMass_TellsBoost_WithTheMassSpent()
    {
        var (service, moments) = WithRules(rules: OnEveryTrigger());
        var player = AddPlayer("a", 500, 500, score: 50);
        player.IsBoosting = true;

        for (var tick = 0; tick < _rules.BoostTicksPerMass; tick++) await service.MovePlayer(_state, player);

        var boost = ToldOne(moments, RuleTrigger.Boost);
        Assert.Equal((1.0, 1.0), (boost.A, boost.Self.Boosting));
    }

    [Fact]
    public async Task ABirth_IsToldLate_AndALifeThatCameBackSaysSo_Once()
    {
        var moments = new RuleMoments(new RuleMechanicCatalog(OnEveryTrigger()));
        var service = BuildWith(moments);
        ArrangeJoins();

        var player = await service.CreatePlayerInRoom("p", "p", _room.Guid);
        service.ResumeLife(_state, player!, new KeptLife { Score = 80, SecondsAlive = 30 });

        var spawn = ToldOne(moments, RuleTrigger.Spawn);
        Assert.True(spawn.Late);
        Assert.True(service.CameBack(player!));
        Assert.False(service.CameBack(player!));
        Assert.Equal((80.0, 30.0), (service.Describe(player!).Mass, service.Describe(player!).AliveSeconds));
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(40.0, service.Describe(player!).AliveSeconds);
    }

    [Fact]
    public void ALevelUp_IsToldAtTheAccountsNextSpawn_Once()
    {
        var (service, moments) = WithRules(rules: OnEveryTrigger());
        var account = Guid.NewGuid();
        moments.LeveledUp(account, 6);

        service.AttachAccount(AddPlayer("a", 500, 500), account);
        service.AttachAccount(AddPlayer("b", 700, 500), account);

        var levelUp = ToldOne(moments, RuleTrigger.LevelUp);
        Assert.Equal((true, 6.0), (levelUp.Late, levelUp.A));
    }

    [Fact]
    public void ALevelUp_IsTakenAtTheNextSpawn_EvenWithoutARule()
    {
        var (service, moments) = WithRules();
        var account = Guid.NewGuid();
        moments.LeveledUp(account, 6);

        service.AttachAccount(AddPlayer("a", 500, 500), account);

        Assert.False(moments.TakeLevelUp(account, out _));
    }

    // The paths of the effects.

    [Fact]
    public void TakeMass_TakesAtMost60PercentAFiring_AndWithoutCanKill_LeavesOneMass()
    {
        var (service, _) = WithRules();
        var player = AddPlayer("a", 500, 500, length: 11, score: 100);

        Assert.False(service.TakeMass(_state, player, 1000, canKill: false));
        Assert.Equal(40, player.Score);
        Assert.Equal(60, _state.Foods.Values.Sum(food => food.Value));
        player.Score = 1;
        service.TakeMass(_state, player, 1000, canKill: false);
        Assert.Equal(1, player.Score);
        Assert.True(player.IsAlive);
    }

    [Fact]
    public void TakeMass_WithCanKill_KillsASnakeItFindsNoMassOn_AsAHitDoes()
    {
        var (service, _) = WithRules();
        var player = AddPlayer("a", 500, 500, score: 0);

        Assert.True(service.TakeMass(_state, player, 5, canKill: true));
        Assert.False(player.IsAlive);
    }

    [Fact]
    public void TakeMass_LeavesASnakeThatCannotBeHurt_Alone()
    {
        var (service, _) = WithRules();
        var player = AddPlayer("a", 500, 500, score: 100);
        player.ProtectedUntil = _clock.GetUtcNow().AddSeconds(3);

        service.TakeMass(_state, player, 50, canKill: true);

        Assert.Equal(100, player.Score);
    }

    [Fact]
    public void GivePowerUp_GivesItAsARewardDoes_ForItsSeconds()
    {
        var (service, _) = WithRules();
        var player = AddPlayer("a", 500, 500);

        service.GivePowerUp(_state, player, "BoostSpeed", 2, 3);

        Assert.Equal(new ActivePowerUp("BoostSpeed", 2, _clock.GetUtcNow().AddSeconds(3)), Assert.Single(player.PowerUps));
    }

    [Fact]
    public void RuleCoinsAndXp_AreCountedForTheLife_WithinItsCaps_AndInItsReport()
    {
        var (service, _) = WithRules();
        var player = AddPlayer("a", 500, 500, score: 10);
        service.AttachAccount(player, Guid.NewGuid());

        Assert.Equal(50, service.CountRuleCoins(player, 70));
        for (var firing = 0; firing < 5; firing++) service.CountRuleCoins(player, 50);
        for (var firing = 0; firing < 5; firing++) service.CountRuleXp(player, 100);
        Assert.Equal(0, service.CountRuleXp(player, 100));
        AddShot(AddPlayer("s", 100, 900), player.CurrentPosition.X, player.CurrentPosition.Y);
        service.CheckObstacleCollision(_state, player).GetAwaiter().GetResult();

        var report = service.FinishedStatsOf(player)!;
        Assert.Equal((RuleMechanicLimits.MaxCoinsPerLife, RuleMechanicLimits.MaxXpPerLife), (report.RuleCoins, report.RuleXp));
    }

    [Fact]
    public void RuleCoins_GiveAGuestNothing()
    {
        var (service, _) = WithRules();

        Assert.Equal(0, service.CountRuleCoins(AddPlayer("guest", 500, 500), 10));
    }

    [Fact]
    public void GiveMass_GivesItToALivingSnake()
    {
        var (service, _) = WithRules();
        var player = AddPlayer("a", 500, 500, score: 10);

        Assert.Equal(7, service.GiveMass(_state, player, 7));
        Assert.Equal(17, player.Score);
    }

    [Fact]
    public async Task TheExampleOfTheDesign_OnTheGameState_AKillOfABigSnakeGivesSpeed()
    {
        var catalog = new RuleMechanicCatalog([RuleMechanicRulesTests.GiantSlayer() with { Status = RuleMechanicStatus.Live }]);
        var moments = new RuleMoments(catalog);
        var service = BuildWith(moments);
        var runner = new RuleRunner(catalog, moments, service, service, new EventMassLedger(), _clock);
        var wall = AddPlayer("wall", 500, 500, length: 10, score: 30);
        var big = AddPlayer("big", 0, 0, score: 60);
        big.Path = [At(wall.Path[3].X, wall.Path[3].Y)];
        big.CurrentPosition = big.Path[^1];

        await service.ResolveSnakeCollisions(_state);
        runner.Update(_state);

        Assert.Equal(new ActivePowerUp("BoostSpeed", 2, _clock.GetUtcNow().AddSeconds(3)), Assert.Single(wall.PowerUps));
    }
}
