using Application.Manager.Api.Accounts;

namespace Application.Manager.Api.Tests;

internal static class LeaderboardPlain
{
    /// <summary>The entries without the key of their player, which is not what most tests of the ranking are about.</summary>
    public static IReadOnlyList<LeaderboardEntry> Plain(this IReadOnlyList<LeaderboardEntry> entries)
        => entries.Select(entry => entry with { Player = null }).ToList();
}
