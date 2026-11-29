namespace Application.Manager.Api.Accounts;

/// <summary>
/// The accounts bot snakes play on (docs/BOTS.md), so a bot has stats, achievements and a place on the ranking like a registered player.
/// One per bot name, made the first time a game server asks, marked <see cref="Account.IsBot"/>, with no phrase and no device: nobody can
/// sign in to one.
/// </summary>
public sealed class BotAccountService
{
    /// <summary>The most names looked at in one request; the rest are ignored.</summary>
    public const int MaxNames = 200;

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

    /// <summary>The account of each name, as it was given (case does not matter); the ones missing are made. A name that cannot have one is left out.</summary>
    public IReadOnlyDictionary<string, Guid> Ensure(IReadOnlyCollection<string>? names)
    {
        var wanted = (names ?? []).Where(IsUsable).Select(name => name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxNames).ToArray();
        var accounts = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        lock (_lock)
        {
            var known = Known();
            foreach (var name in wanted)
                if ((known.TryGetValue(name, out var id) ? id : Create(name)) is Guid account)
                    accounts[name] = account;
        }
        return accounts;
    }

    private static bool IsUsable(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength;

    private Dictionary<string, Guid?> Known()
    {
        var known = new Dictionary<string, Guid?>(StringComparer.OrdinalIgnoreCase);
        foreach (var bot in _store.Bots().OrderBy(account => account.CreatedAt).ThenBy(account => account.Id))
            known.TryAdd(bot.Username, bot.Id);
        return known;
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
