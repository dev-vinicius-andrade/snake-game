using Domain.Game.Rules;

namespace Application.Manager.Api.Accounts;

/// <summary>Where the skills accounts put their points in are kept: the database, or memory when there is none.</summary>
public interface ISkillStore
{
    /// <summary>The ranks of the account, by skill id; empty when it spent nothing.</summary>
    IReadOnlyDictionary<string, int> Get(Guid accountId);

    /// <summary>
    /// Changes the ranks in one atomic step: <paramref name="change"/> is given what is kept and answers what to keep, or null to leave it
    /// as it is. It may be asked more than once (when two changes of one account meet), so it must only read what it is given. Answers the
    /// ranks as they now are. Throws when they cannot be saved, and then nothing changed.
    /// </summary>
    IReadOnlyDictionary<string, int> Change(Guid accountId, Func<IReadOnlyDictionary<string, int>, IReadOnlyDictionary<string, int>?> change);
}

/// <summary>Skills in memory, gone at restart: what a manager without a database has.</summary>
public sealed class MemorySkillStore : ISkillStore
{
    private static readonly IReadOnlyDictionary<string, int> None = new Dictionary<string, int>();
    private readonly Dictionary<Guid, IReadOnlyDictionary<string, int>> _ranks = [];
    private readonly object _lock = new();

    public IReadOnlyDictionary<string, int> Get(Guid accountId)
    {
        lock (_lock) return _ranks.GetValueOrDefault(accountId, None);
    }

    public IReadOnlyDictionary<string, int> Change(Guid accountId, Func<IReadOnlyDictionary<string, int>, IReadOnlyDictionary<string, int>?> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            var kept = _ranks.GetValueOrDefault(accountId, None);
            if (change(kept) is not { } wanted) return kept;
            var copy = new Dictionary<string, int>(wanted.Where(pair => pair.Value > 0).ToDictionary(pair => pair.Key, pair => pair.Value));
            _ranks[accountId] = copy;
            return copy;
        }
    }
}

/// <summary>
/// Where an account stands in the skill tree: its level, the points the level gives, the points spent and on what. <see cref="Free"/> are
/// the points left to spend.
/// </summary>
public sealed record SkillSheet(Standing Standing, int Points, IReadOnlyDictionary<string, int> Ranks)
{
    public int Spent => SkillTree.Spent(Ranks);

    public int Free => Math.Max(0, Points - Spent);
}

/// <summary>
/// The skill tree of accounts (docs/PROGRESSION.md, round 2): a point for each level past the first, spent one at a time on the skills of
/// <see cref="SkillTree"/>, taken back all at once for free. What a snake does with them is the game server's (round 3), as much as its room
/// lets them count. Nobody but the owner is ever told the skills of an account.
/// </summary>
public sealed class SkillService
{
    private readonly ISkillStore _store;
    private readonly ProgressionService _progression;
    private readonly Func<SkillTree> _treeInForce;
    private readonly Func<BotBrainOptions> _botBrainInForce;

    public SkillService(ISkillStore store, ProgressionService progression, SkillTree? tree = null)
        : this(store, progression, () => tree ?? SkillTree.Default)
    {
    }

    /// <param name="treeInForce">The tree now, asked on every call: the one of the gameplay config in force, so a change of its numbers counts at once.</param>
    /// <param name="botBrainInForce">The bot brain settings now (<c>botBrain.*</c>, owner only), asked on every call; the defaults when left out.</param>
    public SkillService(ISkillStore store, ProgressionService progression, Func<SkillTree> treeInForce, Func<BotBrainOptions>? botBrainInForce = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(progression);
        ArgumentNullException.ThrowIfNull(treeInForce);
        _store = store;
        _progression = progression;
        _treeInForce = treeInForce;
        _botBrainInForce = botBrainInForce ?? (() => BotBrainOptions.Defaults);
    }

    /// <summary>The tree in force.</summary>
    public SkillTree Tree => _treeInForce();

    /// <summary>Where the account stands in the tree.</summary>
    public SkillSheet SheetOf(Guid accountId)
    {
        var standing = _progression.StandingOf(accountId);
        return new SkillSheet(standing, Tree.PointsAt(standing.Level), _store.Get(accountId));
    }

    /// <summary>Puts one point in the skill. Fails with one of <see cref="SkillErrors"/>, and then nothing changed.</summary>
    public AccountResult<SkillSheet> Spend(Guid accountId, string? skillId)
    {
        var standing = _progression.StandingOf(accountId);
        string? refused = null;
        var ranks = _store.Change(accountId, kept =>
        {
            var spent = Tree.Spend(kept, skillId ?? "", standing.Level);
            refused = spent.Error;
            return spent.Error is null ? spent.Ranks : null;
        });
        return refused is null
            ? AccountResult<SkillSheet>.Success(new SkillSheet(standing, Tree.PointsAt(standing.Level), ranks))
            : AccountResult<SkillSheet>.Failure(refused);
    }

    /// <summary>Takes back every point, for free: they can be spent again at once.</summary>
    public SkillSheet Reset(Guid accountId)
    {
        var standing = _progression.StandingOf(accountId);
        var ranks = _store.Change(accountId, kept => kept.Count == 0 ? null : new Dictionary<string, int>());
        return new SkillSheet(standing, Tree.PointsAt(standing.Level), ranks);
    }

    /// <summary>
    /// The ranks a snake of the account plays with, as they travel to a game server (<see cref="SkillRanks"/>); null for none. Only what the
    /// tree counts, and none at all when the ranks are more than the level gives (which only a tree changed by hand could leave).
    /// </summary>
    public string? RanksToPlayWith(Guid accountId)
    {
        var sheet = SheetOf(accountId);
        var counted = Tree.Counted(sheet.Ranks);
        return SkillTree.Spent(counted) > sheet.Points ? null : SkillRanks.Format(counted);
    }

    /// <summary>
    /// The ranks of a bot snake's account (docs/BOTS.md): every point its level gives, spent the way a player might, always the same for
    /// the account. A bot has the skills of a person of its level who spends them all, and nothing of it is stored.
    /// </summary>
    public string? BotRanks(Guid accountId, int level) => SkillRanks.Format(Tree.AutoSpend(level, SeedOf(accountId), _botBrainInForce() ?? BotBrainOptions.Defaults));

    private static int SeedOf(Guid accountId)
    {
        var bytes = accountId.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 8);
    }
}
