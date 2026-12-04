using System.ComponentModel;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Library.Commons.Game.Domain.Entities;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// The players as the site shows them: rankings and public profiles, built from the same services and response shapes as the site's own public endpoints
/// (<c>/leaderboard</c>, <c>/players</c>), so a bot snake looks exactly like a person here too; and the achievements as the admin page lists them
/// (<c>GET /admin/achievements</c>), switched-off ones included, with how many players hold each (bot snakes count: they are players, as on <c>/badges</c>). Read only.
/// </summary>
[McpServerToolType]
public sealed class PlayerTools(LeaderboardService leaderboard, PlayerDirectory players, IAchievementCatalog catalog, BadgeService badges)
{
    [McpServerTool(Name = "rankings", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The rankings as the site shows them: 'all_time' and 'today' are the lobby's top scores (at most 10 each); 'players' is the list of every player by "
                 + "best score, paged, optionally only those with some text in their name. Use player_profile with a player's key for more. " + McpDescriptions.Data)]
    public CallToolResult Rankings(
        [Description("all_time, today or players.")] string board = "all_time",
        [Description("For 'players': the page, from 1.")] int page = 1,
        [Description("For 'players': players per page, 1 to 100. Default 25.")] int pageSize = PlayerDirectory.DefaultPageSize,
        [Description("For 'players': only players with this text in their name.")] string? search = null)
    {
        switch (GameplayParts.Normalize(board))
        {
            case "all_time":
                return McpResults.Ok(new { board = "all_time", entries = leaderboard.Top().Select(entry => (LeaderboardEntryResponse)entry).ToList() });
            case "today":
                return McpResults.Ok(new { board = "today", entries = leaderboard.Today().Select(entry => (LeaderboardEntryResponse)entry).ToList() });
            case "players":
                PlayersResponse list = players.Page(page, pageSize, search);
                return McpResults.Ok(new { board = "players", list.Total, list.Page, list.PageSize, list.Players });
            default:
                return McpResults.Error("board is all_time, today or players.");
        }
    }

    [McpServerTool(Name = "player_profile", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("A player's public profile as the site shows it: rank, best score, level, badge, stats, and the achievements unlocked with when. Ask by name; when "
                 + "several players match, the answer lists them with their keys, and you ask again with the key. " + McpDescriptions.Data)]
    public CallToolResult PlayerProfile(
        [Description("The player's name, or part of it.")] string? name = null,
        [Description("The player's key, as rankings and a list of matches give it.")] string? key = null)
    {
        if (!string.IsNullOrWhiteSpace(key))
            return players.Find(key) is { } found ? McpResults.Ok((PlayerResponse)found) : McpResults.Error("No player has that key.");
        if (string.IsNullOrWhiteSpace(name)) return McpResults.Error("Give the player's name or key.");
        var page = players.Page(1, 10, name);
        var exact = page.Players.Where(player => string.Equals(player.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 1 && players.Find(exact[0].Key) is { } player) return McpResults.Ok((PlayerResponse)player);
        if (page.Total == 1 && players.Find(page.Players[0].Key) is { } only) return McpResults.Ok((PlayerResponse)only);
        if (page.Total == 0) return McpResults.Error("No player has that name.");
        return McpResults.Ok(new
        {
            matches = page.Total,
            players = page.Players.Select(match => (PlayerSummaryResponse)match).ToList(),
            next = "Several players match. Ask again with the key of the one you mean.",
        });
    }

    [McpServerTool(Name = "achievements", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The achievement catalog as the admin page lists it, switched-off ones included: each achievement with what it asks for (conditions: every one must hold, each a "
                 + "stat at a threshold; scope: lifetime over the totals of the account, or oneLife, all in the same single life; stat and threshold are the first condition), "
                 + "its tier (common, uncommon, rare, epic, legendary, or unique for one holder), whether a unique one is a title that passes on, whether it is on (enabled: "
                 + "one that is off cannot be unlocked and is not shown on the site), its texts by language, and how many players hold it, out of how many players there are. "
                 + "writable is false when the achievements are the game's own list and cannot be changed. Paged. " + McpDescriptions.Data)]
    public CallToolResult Achievements(
        [Description("The page, from 1.")] int page = 1,
        [Description("Achievements per page, 1 to 100. Default 50.")] int pageSize = 50)
    {
        var all = catalog.All();
        var holders = badges.Holders();
        var size = Math.Clamp(pageSize, 1, 100);
        var pages = Math.Max(1, (all.Count + size - 1) / size);
        var number = Math.Clamp(page, 1, pages);
        return McpResults.Ok(new
        {
            players = players.Page(1, 1).Total,
            writable = catalog.IsWritable,
            total = all.Count,
            page = number,
            pages,
            achievements = all.Skip((number - 1) * size).Take(size).Select(entry => new
            {
                entry.Id,
                entry.Icon,
                entry.Scope,
                Conditions = entry.Conditions.Select(condition => new { condition.Stat, condition.Threshold }).ToList(),
                entry.Stat,
                entry.Threshold,
                Tier = entry.EffectiveTier,
                entry.Title,
                entry.Enabled,
                Holders = holders.GetValueOrDefault(entry.Id),
                Texts = (entry.Texts ?? new Dictionary<string, AchievementText>()).ToDictionary(text => text.Key, text => new { text.Value.Name, text.Value.Description }),
            }).ToList(),
        });
    }
}
