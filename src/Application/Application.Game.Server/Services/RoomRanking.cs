using System.Text.Json.Serialization;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Application.Game.Server.Services;

/// <summary>A row of the ranking of a room, as a player is sent it.</summary>
public sealed record RankingEntry : IScore
{
    [JsonPropertyName("currentScore")]
    public long CurrentScore { get; set; }

    [JsonPropertyName("nickname")]
    public string Nickname { get; set; } = string.Empty;

    [JsonPropertyName("badge")]
    public string? Badge { get; set; }

    [JsonPropertyName("badgeId")]
    public string? BadgeId { get; set; }

    /// <summary>The place of the snake in the room, 1 for the biggest.</summary>
    [JsonPropertyName("rank")]
    public int Rank { get; set; }

    /// <summary>True on the row of the player it is sent to.</summary>
    [JsonPropertyName("me")]
    public bool Me { get; set; }
}

/// <summary>
/// The ranking of a room as one player sees it: the biggest snakes with their place, its own row marked, and its own row added after
/// them when it is not among them, so a player always knows where it stands.
/// </summary>
public static class RoomRanking
{
    /// <summary>How many of the biggest snakes everyone is shown.</summary>
    public const int Top = 10;

    /// <summary>The snakes of a room, the biggest first. Snakes as big as each other keep the order they are given in.</summary>
    public static IReadOnlyList<IPlayer> Ordered(IEnumerable<IPlayer> players)
    {
        ArgumentNullException.ThrowIfNull(players);
        return players.OrderByDescending(player => player.Score).ToArray();
    }

    /// <summary>The ranking for <paramref name="viewer"/>, from the snakes as <see cref="Ordered"/> gives them.</summary>
    public static IList<IScore> For(IReadOnlyList<IPlayer> ordered, IPlayer viewer, int top = Top)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        ArgumentNullException.ThrowIfNull(viewer);
        var shown = Math.Min(Math.Max(top, 0), ordered.Count);
        var rows = new List<IScore>(shown + 1);
        var own = -1;
        for (var index = 0; index < ordered.Count; index++)
        {
            var mine = ReferenceEquals(ordered[index], viewer);
            if (mine) own = index;
            if (index < shown) rows.Add(Row(ordered[index], index + 1, mine));
            else if (own >= 0) break;
        }
        if (own >= shown) rows.Add(Row(ordered[own], own + 1, true));
        return rows;
    }

    /// <summary>What tells two rankings apart: a player is sent its ranking again only when this changes.</summary>
    public static string Signature(IEnumerable<IScore> ranking)
        => string.Join('|', ranking.Select(entry => $"{entry.Rank}:{entry.Nickname}:{entry.CurrentScore}:{entry.Badge}:{(entry.Me ? 1 : 0)}"));

    private static RankingEntry Row(IPlayer player, int rank, bool me)
        => new() { CurrentScore = player.Score, Nickname = player.Name, Badge = player.Badge, BadgeId = player.BadgeId, Rank = rank, Me = me };
}
