namespace Library.Commons.Game.Domain.Entities;

/// <summary>The bot snakes the manager knows (docs/BOTS.md), for a list of names a game server asked about.</summary>
/// <param name="Accounts">The account each name plays on, for the bots still playing. Case of the names does not matter.</param>
/// <param name="Retired">The names of bots whose career is over: no bot plays under one again.</param>
public sealed record BotRoster(IReadOnlyDictionary<string, Guid> Accounts, IReadOnlyCollection<string> Retired);
