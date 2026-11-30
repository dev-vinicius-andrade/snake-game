namespace Library.Commons.Game.Domain.Entities;

/// <summary>
/// How good the bots a host asked for in a private room are (docs/BOTS.md). <see cref="Normal"/> is the default: the bots are as varied as
/// the ones that fill a public room.
/// </summary>
public enum BotDifficulty
{
    Normal = 0,
    Easy = 1,
    Hard = 2
}
