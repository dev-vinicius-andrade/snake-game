using System.Text.Json.Serialization;
using Domain.Game.Settings;

namespace Domain.Game.Rules;

/// <summary>
/// Tunable bot snakes: the computer players that keep a room alive (docs/BOTS.md). The settings group <c>bots</c> of the gameplay config
/// (<see cref="GameSettings"/>), category Bots, <b>owner only</b> (docs/research/CONFIG_ENGINE.md, section 4): left out of the schema, the values,
/// presets, exports and the change log for anyone else, but kept in the config the game servers fetch, which play by it. Read live by
/// <see cref="BotRunner"/> and <see cref="BotBrain"/> through <see cref="LiveSettings{T}"/>, so a change counts from the next tick. It replaced the
/// game server's appsettings section <c>BotConfiguration</c>, whose values were these defaults; a variable that still sets one is ignored.
/// </summary>
public sealed record BotOptions : ISettingsGroup, IGameServerSettingsGroup
{
    /// <summary>Turns every bot off with one switch.</summary>
    [Setting("Bots on", Category = SettingCategories.Bots, Description = "Off: no room gets a computer player.", OwnerOnly = true)]
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Snakes a room is filled up to, people and bots together: each person that joins takes the place of a bot. A room that holds
    /// fewer people than this is filled up to what it holds, so a room full of people has no bot.
    /// </summary>
    [Setting("Snakes a room is filled to", Category = SettingCategories.Bots, Description = "Snakes a room is filled up to, people and computer players together: each person that joins takes the place of one. A smaller room is filled in proportion.", Min = 0, Max = 100, Step = 1, Unit = SettingUnits.Count, OwnerOnly = true)]
    public int TargetSnakes { get; init; } = 8;

    /// <summary>The most bots a room holds, whatever <see cref="TargetSnakes"/> says.</summary>
    [Setting("Most per room", Category = SettingCategories.Bots, Description = "The most computer players a room holds, whatever the target says.", Min = 0, Max = 100, Step = 1, Unit = SettingUnits.Count, OwnerOnly = true)]
    public int MaxBotsPerRoom { get; init; } = 8;

    /// <summary>Whether rooms joined by invite get bots too.</summary>
    [Setting("In private rooms", Category = SettingCategories.Bots, Description = "Whether rooms joined by invite are filled too (a host's own request is apart).", OwnerOnly = true)]
    public bool InPrivateRooms { get; init; }

    /// <summary>Seconds from one bot coming in to the next, so a room fills little by little and a dead bot is not back at once.</summary>
    [Setting("Time between two coming in", Category = SettingCategories.Bots, Description = "Seconds from one coming in to the next, so a room fills little by little and one that died is not back at once.", Min = 0, Max = 600, Step = 0.5, Unit = SettingUnits.Seconds, OwnerOnly = true)]
    public double SpawnIntervalSeconds { get; init; } = 4;

    /// <summary>
    /// Whether a room with no bot gets all of its bots at once when a person comes in, so the room is already running when the person
    /// sees it. Off: they come one at a time. A bot that died is always replaced one at a time.
    /// </summary>
    [Setting("Fill at once", Category = SettingCategories.Bots, Description = "The first person in a room finds it running: all come in at once. Off: one at a time.", OwnerOnly = true)]
    public bool FillAtOnce { get; init; } = true;

    /// <summary>The most mass a bot that fills a room at once starts with (each gets a random one up to it), as if it had played a while. 0: all start small.</summary>
    [Setting("Most start mass when filling", Category = SettingCategories.Bots, Description = "The most mass one that fills a room at once starts with (each a random one up to it), as if it had played a while.", Min = 0, Max = 100_000, Step = 5, Unit = SettingUnits.Mass, OwnerOnly = true)]
    public long MaxStartScore { get; init; } = 40;

    /// <summary>Seconds the bots stay after the last person left (or died), so a player that comes back finds the room as it was.</summary>
    [Setting("Time they stay without people", Category = SettingCategories.Bots, Description = "Seconds they stay after the last person left or died, so a player that comes back finds the room as it was.", Min = 0, Max = 3600, Step = 5, Unit = SettingUnits.Seconds, OwnerOnly = true)]
    public double LingerSeconds { get; init; } = 60;

    /// <summary>Mass a bot keeps before it spends any on shots.</summary>
    [Setting("Mass kept before shooting", Category = SettingCategories.Bots, Description = "Mass one keeps before it spends any on shots (twice it for a shot at a body).", Min = 0, Max = 100_000, Step = 1, Unit = SettingUnits.Mass, OwnerOnly = true)]
    public long MinScoreToShoot { get; init; } = 6;

    /// <summary>
    /// How likely the most aggressive bot is to shoot each time it decides with another snake lined up, 0 to 1. Calmer bots shoot
    /// less, in proportion. 0: bots never shoot.
    /// </summary>
    [Setting("Shot chance", Category = SettingCategories.Bots, Description = "How likely the boldest one is to shoot each time it decides with another snake lined up; calmer ones less, in proportion. 0: never.", Min = 0, Max = 1, Step = 0.01, Unit = SettingUnits.Share, OwnerOnly = true)]
    public double ShotChance { get; init; } = 0.1;

    /// <summary>
    /// How many times as likely a bot is to shoot when what a shot would reach first is the head of another snake, not its body: a hit
    /// on the head takes about three times as much. The chance never passes 1.
    /// </summary>
    [Setting("Eagerness for a head shot", Category = SettingCategories.Bots, Description = "How many times as likely to shoot when a shot would reach a head first, not a body. The chance never passes 1.", Min = 0, Max = 1000, Step = 0.5, Unit = SettingUnits.Times, OwnerOnly = true)]
    public double HeadShotEagerness { get; init; } = 3;

    /// <summary>Mass a bot keeps before it spends any on boosting.</summary>
    [Setting("Mass kept before boosting", Category = SettingCategories.Bots, Description = "Mass one keeps before it spends any on boosting.", Min = 0, Max = 100_000, Step = 1, Unit = SettingUnits.Mass, OwnerOnly = true)]
    public long MinScoreToBoost { get; init; } = 15;

    /// <summary>
    /// How much the time a bot takes to react varies, and the time between two of its thoughts, as a share of its reaction time either way,
    /// 0 to 0.9. People are not clockwork: 0 makes a bot one.
    /// </summary>
    [Setting("Reaction spread", Category = SettingCategories.Bots, Description = "How much the time to react, and between two thoughts, varies either way, as a share of the reaction time. 0 is clockwork.", Min = 0, Max = 0.9, Step = 0.05, Unit = SettingUnits.Share, OwnerOnly = true)]
    public double ReactionSpread { get; init; } = 0.3;

    /// <summary>
    /// How far off, in degrees, the aim of the clumsiest bot is at half the range of a shot: about two shots in three land within it. The
    /// sharpest bot errs 0.15 of it; every bot errs more the farther its target and the more its target turns. 0 to 45.
    /// </summary>
    [Setting("Aim error of the clumsiest", Category = SettingCategories.Bots, Description = "How far off the aim of the clumsiest one is at half the range of a shot (two shots in three land within it); more the farther and the more the target turns.", Min = 0, Max = 45, Step = 0.5, Unit = SettingUnits.Degrees, OwnerOnly = true)]
    public double MaxAimErrorDegrees { get; init; } = 8;

    /// <summary>How unsteady the hand of the least composed bot is when it steers, in degrees either way; the steadiest has none. 0 to 30.</summary>
    [Setting("Steering noise", Category = SettingCategories.Bots, Description = "How unsteady the hand of the least composed one is when it steers, either way; the steadiest has none.", Min = 0, Max = 30, Step = 0.5, Unit = SettingUnits.Degrees, OwnerOnly = true)]
    public double SteeringNoiseDegrees { get; init; } = 4;

    /// <summary>
    /// How often the least composed bot slips when it decides, 0 to 1: it overshoots a turn, or acts a beat late (and shoots late). The most
    /// composed slips <see cref="BotBrainOptions.SteadiestSlipShare"/> as often.
    /// </summary>
    [Setting("Slip chance", Category = SettingCategories.Bots, Description = "How often the least composed one slips when it decides: it overshoots a turn, or acts a beat late.", Min = 0, Max = 1, Step = 0.01, Unit = SettingUnits.Share, OwnerOnly = true)]
    public double SlipChance { get; init; } = 0.06;

    /// <summary>
    /// How long a bot keeps a goal (feeding on a pile, wandering) before it looks again at what to do, in seconds, on average: a hunt lasts
    /// half as long again, a prize four times, the vault six (<see cref="BotBrainOptions"/>). It drops a goal sooner when it is done, hopeless,
    /// or something more urgent comes up. 1 to 60.
    /// </summary>
    [Setting("Time a goal is kept", Category = SettingCategories.Bots, Description = "Seconds a goal (feeding on a pile, wandering) is kept, on average, before looking again at what to do; a hunt, a prize and the vault longer.", Min = 1, Max = 60, Step = 0.5, Unit = SettingUnits.Seconds, OwnerOnly = true)]
    public double GoalSeconds { get; init; } = 6;

    /// <summary>
    /// Mass a bot keeps before it goes for the vault or the turret: shooting them costs mass, and a snake's mass is its life. It stops
    /// shooting them under half of it.
    /// </summary>
    [Setting("Mass kept before objectives", Category = SettingCategories.Bots, Description = "Mass one keeps before it goes for the vault or the turret; it stops shooting them under half of it.", Min = 0, Max = 100_000, Step = 1, Unit = SettingUnits.Mass, OwnerOnly = true)]
    public long MinScoreForObjectives { get; init; } = 25;

    /// <summary>How likely a bot set on the vault or the turret is to fire at it each time it decides with its aim on it, 0 to 1. 0: never.</summary>
    [Setting("Objective shot chance", Category = SettingCategories.Bots, Description = "How likely one set on the vault or the turret is to fire at it each time it decides with its aim on it. 0: never.", Min = 0, Max = 1, Step = 0.01, Unit = SettingUnits.Share, OwnerOnly = true)]
    public double ObjectiveShotChance { get; init; } = 0.6;

    /// <summary>
    /// The names bots play under, for code and tests only: never a setting, never stored nor sent (no setting names a player). Left empty, the
    /// built-in ones are used, which is all the game does.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>Refuses numbers a bot could not play with: each must be inside the range of its setting.</summary>
    public void EnsureValid() => SettingRanges.EnsureInRange(this);

    /// <summary>The names in force.</summary>
    public IReadOnlyList<string> NamesInForce() => Names.Count > 0 ? Names : BotNames.Default;

    /// <summary>
    /// The names in force and, when they are the built-in ones, as many more made up after them: a bot that stopped playing leaves its
    /// name unused for good (docs/BOTS.md), so the list grows by the names that were used up. Names given in code are never added to.
    /// </summary>
    public IReadOnlyList<string> NamePool(int more) => Names.Count > 0 ? Names : BotNames.Pool(BotNames.Default.Count + Math.Max(0, more));

    /// <summary>
    /// Bots the room should hold with this many people in it: fewer the more people there are, and none once it is full of them. A room
    /// for fewer people than the server's rooms (<paramref name="fullCapacity"/>) has a smaller map (<see cref="RoomSizeRules"/>), and is
    /// filled up to a share of <see cref="TargetSnakes"/> in proportion, rounded up.
    /// </summary>
    /// <param name="capacity">The most people the room takes; zero or less when it has no limit.</param>
    /// <param name="fullCapacity">The most people a room of the server takes; zero or less when not known, and the room is filled up to the target.</param>
    public int BotsWanted(int people, int capacity = 0, int fullCapacity = 0)
    {
        var snakes = capacity <= 0 ? TargetSnakes : Math.Min(capacity, TargetFor(capacity, fullCapacity));
        return Math.Clamp(snakes - people, 0, Math.Max(0, MaxBotsPerRoom));
    }

    private int TargetFor(int capacity, int fullCapacity)
        => fullCapacity <= 0 || capacity >= fullCapacity ? TargetSnakes : (int)Math.Ceiling((double)TargetSnakes * capacity / fullCapacity);
}
