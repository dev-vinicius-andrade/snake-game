using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

/// <summary>Tunable bot snakes: the computer players that keep a room alive. See docs/BOTS.md. Bound from the <c>BotConfiguration</c> section.</summary>
public sealed record BotOptions
{
    public const string SectionName = "BotConfiguration";

    /// <summary>Turns every bot off with one switch.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Snakes a room is filled up to, people and bots together: each person that joins takes the place of a bot. A room that holds
    /// fewer people than this is filled up to what it holds, so a room full of people has no bot.
    /// </summary>
    public int TargetSnakes { get; init; } = 8;

    /// <summary>The most bots a room holds, whatever <see cref="TargetSnakes"/> says.</summary>
    public int MaxBotsPerRoom { get; init; } = 8;

    /// <summary>Whether rooms joined by invite get bots too.</summary>
    public bool InPrivateRooms { get; init; }

    /// <summary>Seconds from one bot coming in to the next, so a room fills little by little and a dead bot is not back at once.</summary>
    public double SpawnIntervalSeconds { get; init; } = 4;

    /// <summary>
    /// Whether a room with no bot gets all of its bots at once when a person comes in, so the room is already running when the person
    /// sees it. Off: they come one at a time. A bot that died is always replaced one at a time.
    /// </summary>
    public bool FillAtOnce { get; init; } = true;

    /// <summary>The most mass a bot that fills a room at once starts with (each gets a random one up to it), as if it had played a while. 0: all start small.</summary>
    public long MaxStartScore { get; init; } = 40;

    /// <summary>Seconds the bots stay after the last person left (or died), so a player that comes back finds the room as it was.</summary>
    public double LingerSeconds { get; init; } = 60;

    /// <summary>Mass a bot keeps before it spends any on shots.</summary>
    public long MinScoreToShoot { get; init; } = 6;

    /// <summary>
    /// How likely the most aggressive bot is to shoot each time it decides with another snake lined up, 0 to 1. Calmer bots shoot
    /// less, in proportion. 0: bots never shoot.
    /// </summary>
    public double ShotChance { get; init; } = 0.1;

    /// <summary>
    /// How many times as likely a bot is to shoot when what a shot would reach first is the head of another snake, not its body: a hit
    /// on the head takes about three times as much. The chance never passes 1.
    /// </summary>
    public double HeadShotEagerness { get; init; } = 3;

    /// <summary>Mass a bot keeps before it spends any on boosting.</summary>
    public long MinScoreToBoost { get; init; } = 15;

    /// <summary>
    /// How much the time a bot takes to react varies, and the time between two of its thoughts, as a share of its reaction time either way,
    /// 0 to 0.9. People are not clockwork: 0 makes a bot one.
    /// </summary>
    public double ReactionSpread { get; init; } = 0.3;

    /// <summary>
    /// How far off, in degrees, the aim of the clumsiest bot is at half the range of a shot: about two shots in three land within it. The
    /// sharpest bot errs 0.15 of it; every bot errs more the farther its target and the more its target turns. 0 to 45.
    /// </summary>
    public double MaxAimErrorDegrees { get; init; } = 8;

    /// <summary>How unsteady the hand of the least composed bot is when it steers, in degrees either way; the steadiest has none. 0 to 30.</summary>
    public double SteeringNoiseDegrees { get; init; } = 4;

    /// <summary>
    /// How often the least composed bot slips when it decides, 0 to 1: it overshoots a turn, or acts a beat late (and shoots late). The most
    /// composed slips 0.15 as often.
    /// </summary>
    public double SlipChance { get; init; } = 0.06;

    /// <summary>
    /// How long a bot keeps a goal (feeding on a pile, wandering) before it looks again at what to do, in seconds, on average: a hunt lasts
    /// half as long again, a prize four times, the vault six. It drops a goal sooner when it is done, hopeless, or something more urgent
    /// comes up. 1 to 60.
    /// </summary>
    public double GoalSeconds { get; init; } = 6;

    /// <summary>
    /// Mass a bot keeps before it goes for the vault or the turret: shooting them costs mass, and a snake's mass is its life. It stops
    /// shooting them under half of it.
    /// </summary>
    public long MinScoreForObjectives { get; init; } = 25;

    /// <summary>How likely a bot set on the vault or the turret is to fire at it each time it decides with its aim on it, 0 to 1. 0: never.</summary>
    public double ObjectiveShotChance { get; init; } = 0.6;

    /// <summary>The names bots play under. Left empty, the built-in ones are used.</summary>
    public List<string> Names { get; init; } = [];

    /// <summary>Refuses numbers a bot could not play with. The settings of before these numbers get their defaults, which are valid.</summary>
    public void EnsureValid()
    {
        EnsureWithin(ReactionSpread, 0, 0.9, nameof(ReactionSpread));
        EnsureWithin(MaxAimErrorDegrees, 0, 45, nameof(MaxAimErrorDegrees));
        EnsureWithin(SteeringNoiseDegrees, 0, 30, nameof(SteeringNoiseDegrees));
        EnsureWithin(SlipChance, 0, 1, nameof(SlipChance));
        EnsureWithin(GoalSeconds, 1, 60, nameof(GoalSeconds));
        EnsureWithin(MinScoreForObjectives, 0, 100000, nameof(MinScoreForObjectives));
        EnsureWithin(ObjectiveShotChance, 0, 1, nameof(ObjectiveShotChance));
    }

    private static void EnsureWithin(double value, double least, double most, string name)
    {
        if (!(value >= least && value <= most)) throw new ArgumentOutOfRangeException(name, value, $"Must be {least} to {most}.");
    }

    /// <summary>The names in force.</summary>
    public IReadOnlyList<string> NamesInForce() => Names.Count > 0 ? Names : BotNames.Default;

    /// <summary>
    /// The names in force and, when they are the built-in ones, as many more made up after them: a bot that stopped playing leaves its
    /// name unused for good (docs/BOTS.md), so the list grows by the names that were used up. Names given in the settings are never added to.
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

/// <summary>
/// The names bots play under when the settings give none: the kind of nickname people type in, so a room does not read as a
/// room of bots.
/// </summary>
public static class BotNames
{
    public static IReadOnlyList<string> Default { get; } =
    [
        "luca_07", "Mari", "pedro.h", "Kaito", "bia", "gabriel2011", "Sofi", "anna", "Mike", "juju",
        "leozin", "rafa", "Nina", "tomas", "vitoria", "dudu", "Kev", "sam", "matheus_br", "Yuki",
        "zeca", "isa", "Bruno", "fer", "carol", "Theo", "max", "enzo", "lari", "guto",
        "Alex", "pri", "noah", "mia", "davi", "Lena", "joao_p", "clara", "Tiago", "ben",
        "helo", "Marco", "oli", "nath", "caio", "Emma", "jp", "duda", "Igor", "lia"
    ];

    private static readonly string[] Roots =
    [
        "ana", "beto", "cadu", "dani", "edu", "fabi", "gui", "hugo", "iris", "juca", "kaue", "lu", "malu", "nico", "otto", "paula",
        "quel", "rui", "sara", "teo", "vini", "will", "yago", "zoe", "alice", "bruna", "cris", "diego", "elis", "fred", "gabi", "heitor",
        "ivo", "jade", "kim", "leo", "manu", "nanda", "pietro", "rosa"
    ];

    /// <summary>
    /// The first <paramref name="size"/> names of a list without end: the built-in ones, then made-up ones of the same kind
    /// (<c>dani_42</c>, <c>Hugo</c>, <c>xteox</c>, <c>juca2012</c>). Always the same list, on every server, so a name is one bot.
    /// </summary>
    public static IReadOnlyList<string> Pool(int size)
    {
        var names = new List<string>(Math.Max(0, size));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in Default.Concat(MadeUp()))
        {
            if (names.Count >= size) break;
            if (seen.Add(name)) names.Add(name);
        }
        return names.AsReadOnly();
    }

    private static IEnumerable<string> MadeUp()
    {
        for (var index = 0; ; index++)
        {
            var root = Roots[index % Roots.Length];
            var number = (index * 37 + 11) % 100;
            yield return ((index / Roots.Length) % 8) switch
            {
                0 => $"{root}_{number:D2}",
                1 => char.ToUpperInvariant(root[0]) + root[1..],
                2 => $"x{root}x",
                3 => $"{root}{2005 + number % 12}",
                4 => $"{root}.{(char)('a' + number % 26)}",
                5 => $"{root}{number}",
                6 => $"{char.ToUpperInvariant(root[0]) + root[1..]}_{(char)('A' + number % 26)}",
                _ => $"{root}_{index}",
            };
        }
    }
}

/// <summary>
/// Names bots must not play under: the ones accounts have (asked of the manager now and then), so a bot is never taken for a real
/// player. Case does not matter. Set from a worker and read from the game loops.
/// </summary>
public sealed class ReservedNames
{
    private volatile HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

    public void Set(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        _names = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public bool Contains(string name) => _names.Contains(name);
}

/// <summary>
/// The account each bot name plays on (the manager makes them, docs/BOTS.md), so a bot has stats, achievements and a place on the ranking
/// like a registered player. Case does not matter. Set from a worker and read from the game loops.
/// </summary>
public sealed class BotAccounts
{
    private volatile Dictionary<string, Guid> _accounts = new(StringComparer.OrdinalIgnoreCase);
    private volatile IReadOnlyList<string> _names = [];
    private volatile Dictionary<string, PlayerLook> _looks = new(StringComparer.OrdinalIgnoreCase);
    private volatile Dictionary<string, IReadOnlyDictionary<string, int>> _skills = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="names">The names bots play under now; left out, the ones of the settings stay.</param>
    /// <param name="looks">What the bots that wear something wear, by name; left out, none wears anything.</param>
    /// <param name="skills">The ranks of the skills of the bots that have any, by name, as they travel (<see cref="SkillRanks"/>); left out, none has any.</param>
    public void Set(IReadOnlyDictionary<string, Guid> accounts, IReadOnlyList<string>? names = null, IReadOnlyDictionary<string, PlayerLook>? looks = null,
        IReadOnlyDictionary<string, string>? skills = null)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        _accounts = new Dictionary<string, Guid>(accounts, StringComparer.OrdinalIgnoreCase);
        _looks = new Dictionary<string, PlayerLook>(looks ?? new Dictionary<string, PlayerLook>(), StringComparer.OrdinalIgnoreCase);
        _skills = (skills ?? new Dictionary<string, string>())
            .Select(pair => (pair.Key, Ranks: SkillRanks.Parse(pair.Value)))
            .Where(pair => pair.Ranks.Count > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Ranks, StringComparer.OrdinalIgnoreCase);
        if (names is not null) _names = names.ToArray();
    }

    /// <summary>The names bots play under now, when the manager told (the ones of the settings and the ones made up after them); else none.</summary>
    public IReadOnlyList<string> Names => _names;

    /// <summary>The account of the name; null when it has none (yet).</summary>
    public Guid? IdOf(string name) => _accounts.TryGetValue(name, out var id) ? id : null;

    /// <summary>What the bot of the name bought with its coins and wears (docs/COSMETICS.md); null when it wears nothing.</summary>
    public PlayerLook? LookOf(string name) => _looks.GetValueOrDefault(name);

    /// <summary>
    /// The ranks of the skills of the bot of the name (docs/PROGRESSION.md): the manager spends the points of its level for it, as a person
    /// would. Null when it has none.
    /// </summary>
    public IReadOnlyDictionary<string, int>? SkillsOf(string name) => _skills.GetValueOrDefault(name);
}

/// <summary>
/// Tells bots from people. A bot has no connection, so the id a person's connection gives a player is made up for it, with a
/// prefix no connection id has.
/// </summary>
public static class BotIdentity
{
    private const string Prefix = "bot:";

    public static string NewId() => Prefix + Guid.NewGuid().ToString("N");

    public static bool IsBot(string? playerId) => playerId is not null && playerId.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>
    /// The id of a snake as anything outside the server is told it. A person's is its connection id. A bot snake's own id says what it
    /// is, so it is never sent: what is sent in its place is made from it, always the same for the same snake, and has the shape of a
    /// connection id (22 characters of the url-safe base64 alphabet), so the two cannot be told apart.
    /// </summary>
    public static string? PublicId(string? playerId)
    {
        if (!IsBot(playerId)) return playerId;
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(playerId!));
        return Convert.ToBase64String(hash, 0, 16).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
