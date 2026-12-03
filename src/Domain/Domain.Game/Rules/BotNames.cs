using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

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
