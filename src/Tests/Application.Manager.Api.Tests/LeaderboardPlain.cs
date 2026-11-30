using Application.Manager.Api.Accounts;

namespace Application.Manager.Api.Tests;

internal static class LeaderboardPlain
{
    /// <summary>The entries without the key and the level of their player, which are not what most tests of the ranking are about.</summary>
    public static IReadOnlyList<LeaderboardEntry> Plain(this IReadOnlyList<LeaderboardEntry> entries)
        => entries.Select(entry => entry with { Player = null, Level = null }).ToList();
}
