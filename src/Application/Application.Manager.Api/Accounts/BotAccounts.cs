using Library.Commons.Game.Domain.Entities;

namespace Application.Manager.Api.Accounts;

/// <summary>
/// The accounts bot snakes play on (docs/BOTS.md), so a bot has stats, achievements and a place on the ranking like a registered player.
/// One per bot name, made the first time a game server asks, marked <see cref="Account.IsBot"/>, with no phrase and no device: nobody can
/// sign in to one. A bot whose career is over (<see cref="BotCareer"/>) keeps its account and its name: no new bot is made under it.
/// </summary>
public sealed class BotAccountService
{
    /// <summary>The most names looked at in one request; the rest are ignored.</summary>
    public const int MaxNames = 500;

    /// <summary>The longest name a bot account is made for.</summary>
    public const int MaxNameLength = 32;

    private const int TagAttempts = 20;

    private readonly IAccountStore _store;
    private readonly TimeProvider _time;
    private readonly Func<int, int> _random;
    private readonly object _lock = new();

    /// <param name="random">A number from 0 to below the one given, for the tag; the shared random generator when left out.</param>
    public BotAccountService(IAccountStore store, TimeProvider time, Func<int, int>? random = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _time = time;
        _random = random ?? Random.Shared.Next;
    }

    /// <summary>
    /// The account of each name, as it was given (case does not matter); the ones missing are made. A name that cannot have one is left
    /// out, and so is the name of a bot that stopped playing, which is told apart in <see cref="BotRoster.Retired"/>.
    /// </summary>
    public BotRoster Ensure(IReadOnlyCollection<string>? names)
    {
        var wanted = (names ?? []).Where(IsUsable).Select(name => name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxNames).ToArray();
        var accounts = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var retired = new List<string>();
        lock (_lock)
        {
            var bots = _store.Bots();
            var playing = Named(bots.Where(bot => bot.BotRetiredAt is null));
            var stopped = Named(bots.Where(bot => bot.BotRetiredAt is not null));
            foreach (var name in wanted)
            {
                if (playing.TryGetValue(name, out var known)) accounts[name] = known;
                else if (stopped.ContainsKey(name)) retired.Add(name);
                else if (Create(name) is Guid made) accounts[name] = made;
            }
        }
        return new BotRoster(accounts, retired.AsReadOnly());
    }

    /// <summary>How far back the day a bot is said to play since may be from the day its account was made.</summary>
    public static readonly TimeSpan SinceSpread = TimeSpan.FromDays(30);

    /// <summary>
    /// Since when the account is said to play, on its page. For a person, when the account was made. Bot accounts are made many at
    /// once (when a room first fills, and whenever one stops playing), so the same day on all of them would give them away: each is
    /// said to play since a moment of its own, up to <see cref="SinceSpread"/> before it was made. It comes from the account id, so it
    /// is always the same for an account, and nothing stored changes.
    /// </summary>
    public static DateTimeOffset PlayingSince(Account account)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (!account.IsBot) return account.CreatedAt;
        var bytes = account.Id.ToByteArray();
        var unit = (BitConverter.ToUInt32(bytes, 4) ^ BitConverter.ToUInt32(bytes, 12)) / (double)uint.MaxValue;
        return account.CreatedAt - TimeSpan.FromMinutes(Math.Floor(unit * SinceSpread.TotalMinutes));
    }

    private static bool IsUsable(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength;

    private static Dictionary<string, Guid> Named(IEnumerable<Account> bots)
    {
        var named = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var bot in bots.OrderBy(account => account.CreatedAt).ThenBy(account => account.Id))
            named.TryAdd(bot.Username, bot.Id);
        return named;
    }

    private Guid? Create(string name)
    {
        var taken = _store.TagsOf(name);
        for (var attempt = 0; attempt < TagAttempts; attempt++)
        {
            var tag = Tags.Min + _random(Tags.Count);
            if (taken.Contains(tag)) continue;
            var account = new Account(Guid.NewGuid(), name, tag, Account.NoPhrase, _time.GetUtcNow(), [], IsBot: true);
            if (_store.TryAdd(account)) return account.Id;
        }
        return null;
    }
}
