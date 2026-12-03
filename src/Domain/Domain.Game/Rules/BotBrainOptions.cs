using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// The constants of the bot brain (docs/BOTS.md): how a bot's personality is drawn, how far it sees, how it steers, aims, chooses its goals and
/// uses its perks. The settings group <c>botBrain</c> (<see cref="GameSettings"/>), category Bots, every setting <b>Advanced</b> and <b>owner only</b>
/// (docs/research/CONFIG_ENGINE.md, 2.7 and section 4): left out of everything a non-owner reads, kept in the config the game servers fetch. Read live
/// by <see cref="BotBrain"/>, <see cref="BotGoals"/>, <see cref="BotAim"/> and the bot runner through <see cref="LiveSettings{T}"/>: a change counts
/// from the next thought; the personality ones from the next bot born. The defaults are the numbers the brain always had. No setting names a bot or
/// a player.
/// </summary>
public sealed record BotBrainOptions : ISettingsGroup, IGameServerSettingsGroup
{
    private const string Bots = SettingCategories.Bots;

    /// <summary>The numbers the brain always had.</summary>
    public static BotBrainOptions Defaults { get; } = new();

    // --- Personality: drawn once when a bot is born (BotSkill.From, BotDifficulties) ---------------------------------------------------------

    [Setting("Lookahead of the shortest-sighted", Category = Bots, Description = "How far ahead the shortest-sighted one sees what is in its way.", Min = 0, Max = 2000, Step = 10, Unit = SettingUnits.WorldUnits, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double LookaheadLeast { get; init; } = 140;

    [Setting("Lookahead added by sight", Category = Bots, Description = "How much farther ahead the farthest-sighted one sees its way than the shortest-sighted.", Min = 0, Max = 2000, Step = 10, Unit = SettingUnits.WorldUnits, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double LookaheadMore { get; init; } = 160;

    [Setting("Sense of the shortest-sighted", Category = Bots, Description = "How far the shortest-sighted one senses food and the heads of others.", Min = 0, Max = 3000, Step = 10, Unit = SettingUnits.WorldUnits, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double SenseLeast { get; init; } = 350;

    [Setting("Sense added by sight", Category = Bots, Description = "How much farther the farthest-sighted one senses than the shortest-sighted. Piles of food are weighed up to 880 units each way.", Min = 0, Max = 3000, Step = 10, Unit = SettingUnits.WorldUnits, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double SenseMore { get; init; } = 450;

    [Setting("Reaction of the quickest", Category = Bots, Description = "How long the quickest one takes to act on what it sees, and between two thoughts, on average.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.Milliseconds, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double ReactionLeastMilliseconds { get; init; } = 110;

    [Setting("Reaction added by slowness", Category = Bots, Description = "How much longer the slowest one takes than the quickest.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.Milliseconds, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double ReactionMoreMilliseconds { get; init; } = 240;

    [Setting("Top of the low band", Category = Bots, Description = "Easy ones draw sight, aim and composure, and hard ones reaction, from 0 up to this share of the scale.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double LowBandTop { get; init; } = 0.35;

    [Setting("Bottom of the high band", Category = Bots, Description = "Hard ones draw sight, aim and composure, and easy ones reaction, from this share of the scale up. Never under the top of the low band.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double HighBandBottom { get; init; } = 0.65;

    [Setting("Most boldness of an easy one", Category = Bots, Description = "Easy ones draw their boldness from 0 up to this.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double EasyAggressionTop { get; init; } = 0.3;

    [Setting("Least boldness of a hard one", Category = Bots, Description = "Hard ones draw their boldness from this up to 1. Never under the most of an easy one.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Applies = SettingApplies.NextLife, Advanced = true, OwnerOnly = true)]
    public double HardAggressionBottom { get; init; } = 0.6;

    // --- What it sees (the runner) -------------------------------------------------------------------------------------------------------------

    [Setting("Sight", Category = Bots, Description = "How far it sees the bodies of others and what is in its way: farther than the longest lookahead and the range of a shot.", Min = 100, Max = 3000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double SightRadius { get; init; } = 460;

    [Setting("Points of a head's way", Category = Bots, Description = "How many points ahead of the head of another snake it keeps out of.", Min = 0, Max = 10, Step = 1, Unit = SettingUnits.Count, Advanced = true, OwnerOnly = true)]
    public int HeadWaySteps { get; init; } = 3;

    [Setting("Head sizes between a head's points", Category = Bots, Description = "Head sizes between two points of the way of another snake's head.", Min = 0, Max = 20, Step = 0.5, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double HeadWayStepHeads { get; init; } = 2;

    [Setting("Points of a shot's way", Category = Bots, Description = "How many points of the line of a shot it keeps out of, from the shot on.", Min = 0, Max = 20, Step = 1, Unit = SettingUnits.Count, Advanced = true, OwnerOnly = true)]
    public int ShotWaySteps { get; init; } = 6;

    [Setting("Head sizes between a shot's points", Category = Bots, Description = "Head sizes between two points of the line of a shot.", Min = 0, Max = 20, Step = 0.5, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double ShotWayStepHeads { get; init; } = 3;

    // --- Aim -------------------------------------------------------------------------------------------------------------------------------------

    [Setting("Error the sharpest keeps", Category = Bots, Description = "The share of the aim error the sharpest one keeps.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double SharpestAimShare { get; init; } = 0.15;

    [Setting("Lead of the clumsiest", Category = Bots, Description = "The share of the right lead on a moving target the clumsiest takes; the sharpest takes all of it.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double ClumsiestLead { get; init; } = 0.4;

    [Setting("Lead wobble", Category = Bots, Description = "How much the lead of the clumsiest wanders either way, as a share of the right one.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double LeadWobble { get; init; } = 0.2;

    [Setting("Line judged at", Category = Bots, Description = "The share of the range of a shot at which it judges whether a line straight ahead holds a snake.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double PerceivedRangeShare { get; init; } = 0.25;

    // --- Steering --------------------------------------------------------------------------------------------------------------------------------

    [Setting("Weight of danger", Category = Bots, Description = "How much a blocked way weighs against how much a way is wanted: above 2, a blocked way is taken only when all are.", Min = 0, Max = 100, Step = 0.5, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double DangerWeight { get; init; } = 4;

    [Setting("Danger at the end of sight", Category = Bots, Description = "What a blocked way costs at the far end of what it sees; it grows to 1 as the thing gets close.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double DangerAtSight { get; init; } = 0.55;

    [Setting("Width of its way", Category = Bots, Description = "How many times its own width it wants its way clear: it turns in a curve and cuts the corner.", Min = 0, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double WidthMargin { get; init; } = 1.5;

    [Setting("Cost of turning", Category = Bots, Description = "How much a way costs for each radian it turns from its heading.", Min = 0, Max = 10, Step = 0.01, Advanced = true, OwnerOnly = true)]
    public double TurnCostPerRadian { get; init; } = 0.05;

    [Setting("A big turn", Category = Bots, Description = "A turn past this sweeps ground worth a look halfway.", Min = 0, Max = 180, Step = 5, Unit = SettingUnits.Degrees, Advanced = true, OwnerOnly = true)]
    public double SweepTurnDegrees { get; init; } = 60;

    [Setting("Look halfway through a big turn", Category = Bots, Description = "How far it looks halfway through a big turn: about what the turn sweeps.", Min = 0, Max = 2000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double SweepReach { get; init; } = 110;

    [Setting("Quicker when alarmed", Category = Bots, Description = "The share of its reaction time it takes, to act and to look again, while something is in its way.", Min = 0.05, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double AlarmShare { get; init; } = 0.6;

    [Setting("Wander drift", Category = Bots, Description = "How much the way it wanders drifts at each thought, either way.", Min = 0, Max = 3.14, Step = 0.05, Unit = SettingUnits.Radians, Advanced = true, OwnerOnly = true)]
    public double WanderTurnRadians { get; init; } = 0.3;

    // --- Food ------------------------------------------------------------------------------------------------------------------------------------

    [Setting("Distance bias of food", Category = Bots, Description = "Added to the distance of a food when weighing it, so a near crumb does not always beat a rich food a little farther.", Min = 1, Max = 1000, Step = 5, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double FoodDistanceBias { get; init; } = 30;

    [Setting("Rich food", Category = Bots, Description = "A food worth this much or more is worth a boost to one that likes a chase.", Min = 0, Max = 10_000, Step = 1, Unit = SettingUnits.Mass, Advanced = true, OwnerOnly = true)]
    public double RichFoodValue { get; init; } = 5;

    [Setting("Nibble reach", Category = Bots, Description = "How close a food must be for a wandering one to eat it on its way.", Min = 0, Max = 2000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double NibbleReach { get; init; } = 120;

    [Setting("Pile reach", Category = Bots, Description = "How close to the middle of a pile a food must be to be part of it.", Min = 0, Max = 2000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double PileReach { get; init; } = 200;

    [Setting("Crowd reach", Category = Bots, Description = "With the head of another snake this near, it does not race for a rich food.", Min = 0, Max = 2000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double CrowdReach { get; init; } = 250;

    // --- Shooting --------------------------------------------------------------------------------------------------------------------------------

    [Setting("Farthest it shoots from", Category = Bots, Description = "The farthest it shoots from when shots fly farther: a person does not fire at what is half a screen away.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double ShotDistance { get; init; } = 420;

    [Setting("Boldness to chase", Category = Bots, Description = "The boldness from which it turns to heads it can hit and boosts after prey or rich food.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double ChaseAggression { get; init; } = 0.5;

    [Setting("Aim cone", Category = Bots, Description = "How far to either side of its heading it looks for a head to turn to.", Min = 0, Max = 180, Step = 5, Unit = SettingUnits.Degrees, Advanced = true, OwnerOnly = true)]
    public double AimConeDegrees { get; init; } = 30;

    [Setting("Aim tolerance", Category = Bots, Description = "How much of the width of a head its aim may be off by before it holds fire.", Min = 0, Max = 10, Step = 0.05, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double AimTolerance { get; init; } = 0.75;

    [Setting("Focus on its prey", Category = Bots, Description = "How many times as readily it fires at the snake it hunts, its aim on it.", Min = 0, Max = 20, Step = 0.5, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double HuntFocus { get; init; } = 2;

    [Setting("Size to finish", Category = Bots, Description = "How small, against itself, the snake it hunts must be for it to boost or dash to finish it.", Min = 0, Max = 10, Step = 0.05, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double KillShare { get; init; } = 0.6;

    [Setting("Width of a shot", Category = Bots, Description = "How far to the side of its line a shot still hits, beyond the width of the head, when it sees one coming.", Min = 0, Max = 500, Step = 1, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double ShotWidth { get; init; } = 15;

    // --- Slips -----------------------------------------------------------------------------------------------------------------------------------

    [Setting("Slips of the steadiest", Category = Bots, Description = "The share of the slip chance the most composed one keeps.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double SteadiestSlipShare { get; init; } = 0.15;

    [Setting("Least overshoot", Category = Bots, Description = "The least a slip overshoots a turn by; a smaller turn is not overshot.", Min = 0, Max = 180, Step = 1, Unit = SettingUnits.Degrees, Advanced = true, OwnerOnly = true)]
    public double OvershootLeastDegrees { get; init; } = 15;

    [Setting("Most overshoot", Category = Bots, Description = "The most a slip overshoots a turn by.", Min = 0, Max = 180, Step = 1, Unit = SettingUnits.Degrees, Advanced = true, OwnerOnly = true)]
    public double OvershootMostDegrees { get; init; } = 40;

    [Setting("Least lateness", Category = Bots, Description = "The least a slip that acts late adds, as a share of its reaction time.", Min = 0, Max = 10, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double LateLeastShare { get; init; } = 0.5;

    [Setting("Most lateness", Category = Bots, Description = "The most a slip that acts late adds, as a share of its reaction time.", Min = 0, Max = 10, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double LateMostShare { get; init; } = 1.2;

    // --- Hurt, heal and perks ----------------------------------------------------------------------------------------------------------------

    [Setting("Mass lost to feel hurt", Category = Bots, Description = "Mass it must lose between two thoughts to feel hurt: more than boosting and a shot spend.", Min = 1, Max = 100_000, Step = 1, Unit = SettingUnits.Mass, Advanced = true, OwnerOnly = true)]
    public long HurtMass { get; init; } = 3;

    [Setting("Heal after a hit", Category = Bots, Description = "How long after a hit a heal pulse is still what it reaches for.", Min = 0, Max = 60, Step = 0.5, Unit = SettingUnits.Seconds, Advanced = true, OwnerOnly = true)]
    public double HealAfterHurtSeconds { get; init; } = 3;

    [Setting("Heal anyway", Category = Bots, Description = "How likely one that is not hurt is, at a thought, to use a ready heal pulse anyway.", Min = 0, Max = 1, Step = 0.01, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double HealAnyway { get; init; } = 0.03;

    [Setting("Foods for a vacuum burst", Category = Bots, Description = "How many foods must lie within the reach of its vacuum for it to burst it.", Min = 1, Max = 1000, Step = 1, Unit = SettingUnits.Count, Advanced = true, OwnerOnly = true)]
    public int VacuumFoods { get; init; } = 4;

    [Setting("Warning of a shot", Category = Bots, Description = "How long ahead it sees a shot coming at its head, to raise a shield burst.", Min = 0, Max = 10, Step = 0.1, Unit = SettingUnits.Seconds, Advanced = true, OwnerOnly = true)]
    public double ShieldWarningSeconds { get; init; } = 0.5;

    // --- Objectives, hunting, escape -------------------------------------------------------------------------------------------------------------

    [Setting("Farthest it circles an objective", Category = Bots, Description = "The farthest from the vault or the turret it circles it.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double StandoffMost { get; init; } = 320;

    [Setting("Circling within its reach", Category = Bots, Description = "The share of the reach of its shots at which it circles an objective, up to the farthest above.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double StandoffShare { get; init; } = 0.8;

    [Setting("Too close to an objective", Category = Bots, Description = "The share of the distance it circles from under which it turns away from the objective.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double TooCloseShare { get; init; } = 0.55;

    [Setting("Turn away from an objective", Category = Bots, Description = "How far it turns off the objective when too close to it.", Min = 0, Max = 180, Step = 1, Unit = SettingUnits.Degrees, Advanced = true, OwnerOnly = true)]
    public double CircleTurnDegrees { get; init; } = 126;

    [Setting("Break-off distance of the least composed", Category = Bots, Description = "How close the least composed one comes to the head it hunts before it breaks off.", Min = 0, Max = 2000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double BreakOffLeast { get; init; } = 160;

    [Setting("Break-off distance added by composure", Category = Bots, Description = "How much farther off the most composed one breaks off.", Min = 0, Max = 2000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double BreakOffMore { get; init; } = 140;

    [Setting("Break-off turn", Category = Bots, Description = "How far it turns away when it breaks off.", Min = 0, Max = 180, Step = 1, Unit = SettingUnits.Degrees, Advanced = true, OwnerOnly = true)]
    public double BreakOffTurnDegrees { get; init; } = 108;

    [Setting("Escape boost reach", Category = Bots, Description = "How close the snake it flees must be for it to spend mass, or a dash, to get away.", Min = 0, Max = 3000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double EscapeBoostReach { get; init; } = 300;

    [Setting("Prize rush", Category = Bots, Description = "How near a prize it must be to boost for it, when another snake is near it too.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double PrizeRush { get; init; } = 500;

    [Setting("Contested margin", Category = Bots, Description = "Another snake this many times as far from a point as it is, or nearer, contests it.", Min = 0, Max = 10, Step = 0.05, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double ContestMargin { get; init; } = 1.2;

    [Setting("Shelter reach", Category = Bots, Description = "How near the snakes must be for one just born to keep away from them.", Min = 0, Max = 3000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double ShelterReach { get; init; } = 400;

    [Setting("Spare time under a strike", Category = Bots, Description = "The seconds it keeps to spare to get out of a strike before it falls, or it boosts.", Min = 0, Max = 10, Step = 0.1, Unit = SettingUnits.Seconds, Advanced = true, OwnerOnly = true)]
    public double StrikeSpare { get; init; } = 0.3;

    [Setting("Escape held after a strike", Category = Bots, Description = "How long past the fall of a strike it keeps getting away from it.", Min = 0, Max = 10, Step = 0.1, Unit = SettingUnits.Seconds, Advanced = true, OwnerOnly = true)]
    public double EscapeHoldSeconds { get; init; } = 0.3;

    // --- Goals -----------------------------------------------------------------------------------------------------------------------------------

    [Setting("Side of a patch of food", Category = Bots, Description = "The side of a patch of food weighed as one pile (11 patches across what it senses).", Min = 80, Max = 400, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double PatchSide { get; init; } = 160;

    [Setting("Distance that halves a pile", Category = Bots, Description = "A pile this far away is worth half as much, less the farther.", Min = 1, Max = 10_000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double PileDistanceScale { get; init; } = 400;

    [Setting("Least prey", Category = Bots, Description = "The least mass a snake must have to be worth hunting (unless wanted): a newcomer drops next to nothing.", Min = 0, Max = 100_000, Step = 1, Unit = SettingUnits.Mass, Advanced = true, OwnerOnly = true)]
    public long LeastPrey { get; init; } = 10;

    [Setting("Reconsider chance", Category = Bots, Description = "How likely it is, at a thought, to look again at what else it could do.", Min = 0, Max = 1, Step = 0.01, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double ReconsiderChance { get; init; } = 0.06;

    [Setting("Stickiness of a goal", Category = Bots, Description = "How many times more it likes the goal it has than a new one as good.", Min = 0, Max = 100, Step = 0.5, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double Stickiness { get; init; } = 2;

    [Setting("Weight of wandering", Category = Bots, Description = "How likely wandering is drawn against the other goals.", Min = 0, Max = 10, Step = 0.05, Advanced = true, OwnerOnly = true)]
    public double WanderWeight { get; init; } = 0.15;

    [Setting("Flee reach", Category = Bots, Description = "How near (beyond its width) a bigger snake coming at it must be for it to flee.", Min = 0, Max = 3000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double FleeReach { get; init; } = 260;

    [Setting("Coming cone", Category = Bots, Description = "How directly another snake must head at it to be coming for it.", Min = 0, Max = 180, Step = 5, Unit = SettingUnits.Degrees, Advanced = true, OwnerOnly = true)]
    public double ComingConeDegrees { get; init; } = 45;

    [Setting("Shooting cone", Category = Bots, Description = "How directly another snake must point at it, while it is being hurt, to be the one shooting it.", Min = 0, Max = 180, Step = 5, Unit = SettingUnits.Degrees, Advanced = true, OwnerOnly = true)]
    public double ShootingConeDegrees { get; init; } = 25;

    [Setting("Hurt remembered", Category = Bots, Description = "How long after a hit it still knows it is being hurt.", Min = 0, Max = 60, Step = 0.5, Unit = SettingUnits.Seconds, Advanced = true, OwnerOnly = true)]
    public double HurtForSeconds { get; init; } = 1.5;

    [Setting("Safe share of a zone", Category = Bots, Description = "The share of the radius of a closing zone it roams; near the edge it heads in.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double ZoneEdgeShare { get; init; } = 0.85;

    [Setting("Depth into a zone", Category = Bots, Description = "How deep into a closing zone it goes before it is done going in, as a share of its radius.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double ZoneDepth { get; init; } = 0.75;

    [Setting("Nearest to an announced zone", Category = Bots, Description = "How near the edge of the circle of an announced zone the most careful one draws.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double ApproachLeast { get; init; } = 150;

    [Setting("Farthest from an announced zone", Category = Bots, Description = "How near the edge of the circle of an announced zone the greediest draws. Never under the nearest.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double ApproachMost { get; init; } = 500;

    [Setting("Slack before setting out", Category = Bots, Description = "How much farther out it may be before it sets out for an announced zone, so it does not set out and stop at every thought.", Min = 0, Max = 5000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double ApproachSlack { get; init; } = 200;

    [Setting("Spread in a zone", Category = Bots, Description = "How far from the middle of the circle a zone closes to it picks its spot, as a share of the radius.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double ZoneSpread { get; init; } = 0.4;

    [Setting("Spare time before a zone", Category = Bots, Description = "The seconds it keeps to spare before the edge of a closing zone reaches it.", Min = 0, Max = 60, Step = 0.5, Unit = SettingUnits.Seconds, Advanced = true, OwnerOnly = true)]
    public double ZoneSpare { get; init; } = 2;

    [Setting("Crowded pile", Category = Bots, Description = "How near the middle of a pile the head of another snake makes it crowded (each halves, then thirds, what it is worth).", Min = 0, Max = 3000, Step = 10, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double PileCrowdReach { get; init; } = 250;

    [Setting("Shortest flight", Category = Bots, Description = "The fewest seconds a flight lasts, before the boldness factor.", Min = 0, Max = 60, Step = 0.5, Unit = SettingUnits.Seconds, Advanced = true, OwnerOnly = true)]
    public double FleeLeastSeconds { get; init; } = 1.5;

    [Setting("Longest flight", Category = Bots, Description = "The most seconds a flight lasts, before the boldness factor. Never under the shortest.", Min = 0, Max = 60, Step = 0.5, Unit = SettingUnits.Seconds, Advanced = true, OwnerOnly = true)]
    public double FleeMostSeconds { get; init; } = 3;

    [Setting("Flight of the most timid", Category = Bots, Description = "How many times as long the most timid one flees as the boldest.", Min = 1, Max = 10, Step = 0.1, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double FleeTimidFactor { get; init; } = 1.5;

    [Setting("Flight bias", Category = Bots, Description = "How far off straight away a flight may go, either way.", Min = 0, Max = 3.14, Step = 0.05, Unit = SettingUnits.Radians, Advanced = true, OwnerOnly = true)]
    public double FleeBiasRadians { get; init; } = 0.6;

    [Setting("Size to flee for the most timid", Category = Bots, Description = "How many times its mass a snake coming at the most timid one must have for it to flee (plus the margin).", Min = 0, Max = 100, Step = 0.1, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double ThreatOutsizeLeast { get; init; } = 1.2;

    [Setting("Size to flee added by boldness", Category = Bots, Description = "How much more the boldest one needs.", Min = 0, Max = 100, Step = 0.1, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double ThreatOutsizeMore { get; init; } = 1.3;

    [Setting("Mass margin to flee", Category = Bots, Description = "Mass a snake coming at it must have beyond the share above for it to flee.", Min = 0, Max = 100_000, Step = 1, Unit = SettingUnits.Mass, Advanced = true, OwnerOnly = true)]
    public double ThreatMassMargin { get; init; } = 10;

    [Setting("Size of a shooter to flee", Category = Bots, Description = "While hurt, it flees a snake pointing at it with at least this share of its mass.", Min = 0, Max = 100, Step = 0.05, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double ShooterLeastShare { get; init; } = 0.8;

    [Setting("Hunt kept while prey is up to", Category = Bots, Description = "It keeps hunting a snake up to this many times its mass, plus its boldness.", Min = 0, Max = 100, Step = 0.1, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double HuntKeepShare { get; init; } = 1.5;

    [Setting("Prize moved", Category = Bots, Description = "A prize farther than this from where it was set on is another one: the goal is dropped.", Min = 0, Max = 2000, Step = 5, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double PrizeMovedReach { get; init; } = 60;

    [Setting("Shortest goal", Category = Bots, Description = "The share of the time a goal is kept that the shortest goal lasts.", Min = 0, Max = 10, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double GoalLeastShare { get; init; } = 0.6;

    [Setting("Longest goal", Category = Bots, Description = "The share of the time a goal is kept that the longest goal lasts. Never under the shortest.", Min = 0, Max = 10, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double GoalMostShare { get; init; } = 1.4;

    [Setting("Feeding: base", Category = Bots, Description = "Added to its greed when weighing feeding on a pile.", Min = 0, Max = 10, Step = 0.05, Advanced = true, OwnerOnly = true)]
    public double FeedBase { get; init; } = 0.4;

    [Setting("Feeding: least weight of a pile", Category = Bots, Description = "What a pile weighs before its mass counts.", Min = 0, Max = 10, Step = 0.05, Advanced = true, OwnerOnly = true)]
    public double FeedLeastWeight { get; init; } = 0.3;

    [Setting("Feeding: most weight of a pile", Category = Bots, Description = "The most a pile weighs, however much it holds.", Min = 0, Max = 10, Step = 0.05, Advanced = true, OwnerOnly = true)]
    public double FeedMostWeight { get; init; } = 1.5;

    [Setting("Feeding: mass for one weight", Category = Bots, Description = "Mass of a pile that adds one to what it weighs.", Min = 0.1, Max = 10_000, Step = 0.5, Unit = SettingUnits.Mass, Advanced = true, OwnerOnly = true)]
    public double FeedMassPerWeight { get; init; } = 6;

    [Setting("Hunting: weight", Category = Bots, Description = "Times its boldness and the worth of the prey, how likely hunting is drawn.", Min = 0, Max = 10, Step = 0.05, Advanced = true, OwnerOnly = true)]
    public double HuntWeight { get; init; } = 1.5;

    [Setting("Hunting: time", Category = Bots, Description = "How many times the time a goal is kept a hunt lasts.", Min = 0, Max = 20, Step = 0.5, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double HuntSecondsFactor { get; init; } = 1.5;

    [Setting("Prize: base", Category = Bots, Description = "Added to its greed when weighing a prize.", Min = 0, Max = 10, Step = 0.05, Advanced = true, OwnerOnly = true)]
    public double PrizeBase { get; init; } = 0.3;

    [Setting("Prize: weight", Category = Bots, Description = "Times greed and nearness, how likely a prize is drawn.", Min = 0, Max = 10, Step = 0.05, Advanced = true, OwnerOnly = true)]
    public double PrizeWeight { get; init; } = 1.4;

    [Setting("Prize: distance that halves it", Category = Bots, Description = "A prize this far away weighs half as much.", Min = 1, Max = 100_000, Step = 50, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double PrizeNearScale { get; init; } = 1500;

    [Setting("Prize: time", Category = Bots, Description = "How many times the time a goal is kept the race to a prize lasts.", Min = 0, Max = 20, Step = 0.5, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double PrizeSecondsFactor { get; init; } = 4;

    [Setting("Vault: base", Category = Bots, Description = "Added to half its greed and boldness when weighing the vault.", Min = 0, Max = 10, Step = 0.05, Advanced = true, OwnerOnly = true)]
    public double VaultBase { get; init; } = 0.3;

    [Setting("Vault: weight", Category = Bots, Description = "Times the above and nearness, how likely the vault is drawn.", Min = 0, Max = 10, Step = 0.05, Advanced = true, OwnerOnly = true)]
    public double VaultWeight { get; init; } = 1.2;

    [Setting("Vault: distance that halves it", Category = Bots, Description = "The vault this far away weighs half as much.", Min = 1, Max = 100_000, Step = 50, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double VaultNearScale { get; init; } = 2000;

    [Setting("Vault: time", Category = Bots, Description = "How many times the time a goal is kept going for the vault lasts.", Min = 0, Max = 20, Step = 0.5, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double VaultSecondsFactor { get; init; } = 6;

    [Setting("Turret: least boldness", Category = Bots, Description = "The boldness from which it goes for the turret.", Min = 0, Max = 1, Step = 0.05, Unit = SettingUnits.Share, Advanced = true, OwnerOnly = true)]
    public double TurretLeastBoldness { get; init; } = 0.4;

    [Setting("Turret: distance that halves it", Category = Bots, Description = "The turret this far away weighs half as much.", Min = 1, Max = 100_000, Step = 50, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double TurretNearScale { get; init; } = 1500;

    [Setting("Turret: time", Category = Bots, Description = "How many times the time a goal is kept going for the turret lasts.", Min = 0, Max = 20, Step = 0.5, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double TurretSecondsFactor { get; init; } = 4;

    [Setting("Prey up to, for the most timid", Category = Bots, Description = "The most mass, as times its own, of a snake the most timid one hunts.", Min = 0, Max = 100, Step = 0.1, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double PreyOutsizeLeast { get; init; } = 1.2;

    [Setting("Prey up to, added by boldness", Category = Bots, Description = "How much more the boldest one takes on.", Min = 0, Max = 100, Step = 0.1, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public double PreyOutsizeMore { get; init; } = 0.6;

    [Setting("Prey: distance that halves it", Category = Bots, Description = "A snake this far away is worth half as much to hunt.", Min = 1, Max = 100_000, Step = 50, Unit = SettingUnits.WorldUnits, Advanced = true, OwnerOnly = true)]
    public double PreyNearScale { get; init; } = 500;

    // --- Skill points (spent by the manager for the accounts they play on) --------------------------------------------------------------------

    [Setting("Weight of the liked branch", Category = Bots, Description = "How many times as often a skill point goes to the branch of the skill tree it likes.", Min = 1, Max = 100, Step = 1, Unit = SettingUnits.Times, Advanced = true, OwnerOnly = true)]
    public int LikedBranchWeight { get; init; } = 3;

    /// <summary>Throws an <see cref="ArgumentException"/> naming the first number outside its range, or a least above its most.</summary>
    public void EnsureValid()
    {
        SettingRanges.EnsureInRange(this);
        EnsureNotBelow(HighBandBottom, LowBandTop, nameof(HighBandBottom), "the top of the low band");
        EnsureNotBelow(HardAggressionBottom, EasyAggressionTop, nameof(HardAggressionBottom), "the most boldness of an easy one");
        EnsureNotBelow(OvershootMostDegrees, OvershootLeastDegrees, nameof(OvershootMostDegrees), "the least overshoot");
        EnsureNotBelow(LateMostShare, LateLeastShare, nameof(LateMostShare), "the least lateness");
        EnsureNotBelow(ApproachMost, ApproachLeast, nameof(ApproachMost), "the nearest to an announced zone");
        EnsureNotBelow(FleeMostSeconds, FleeLeastSeconds, nameof(FleeMostSeconds), "the shortest flight");
        EnsureNotBelow(GoalMostShare, GoalLeastShare, nameof(GoalMostShare), "the shortest goal");
    }

    private static void EnsureNotBelow(double most, double least, string name, string leastName)
    {
        if (most < least) throw new ArgumentOutOfRangeException(name, most, $"Must not be under {leastName} ({least}).");
    }

    /// <summary>Degrees as radians, as the brain turns.</summary>
    internal static double Angle(double degrees) => Math.PI * (degrees / 180);
}
