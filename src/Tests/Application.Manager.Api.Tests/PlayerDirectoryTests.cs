using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;
using System.Reflection;
using System.Text.Json;

namespace Application.Manager.Api.Tests;

public sealed class PlayerDirectoryTests
{
    private static readonly IReadOnlyList<AchievementDefinition> Definitions =
    [
        new("first-steps", "game-icons:snake", StatKeys.Games, 1),
        new("high-score", "game-icons:trophy", StatKeys.BestScore, 200),
    ];

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly AchievementService _achievements;
    private readonly PlayerDirectory _players;
    private int _nextTag = 4711;

    public PlayerDirectoryTests()
    {
        _achievements = new AchievementService(_accounts, _stats, _time, Definitions);
        _players = new PlayerDirectory(_accounts, _stats, _achievements, new BadgeService(_achievements, _stats, _time), _time);
    }

    private Account Player(string username, long bestScore, bool isBot = false, bool retired = false, string? displayName = null)
    {
        var account = new Account(Guid.NewGuid(), username, _nextTag++, Account.NoPhrase, _time.GetUtcNow(), [], displayName, IsBot: isBot,
            BotRetiredAt: retired ? _time.GetUtcNow() : null);
        Assert.True(_accounts.TryAdd(account));
        _achievements.Report(account.Id, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = 1, [StatKeys.Kills] = 2 },
            new Dictionary<string, long> { [StatKeys.BestScore] = bestScore });
        return account;
    }

    private JsonElement Json(IActionResult result)
    {
        var ok = Assert.IsType<OkObjectResult>(result);
        return JsonSerializer.SerializeToElement(ok.Value, ok.Value!.GetType(), WebJson);
    }

    [Fact]
    public void Page_NobodyScored_IsEmpty()
    {
        var page = _players.Page();

        Assert.Equal((0, 1, PlayerDirectory.DefaultPageSize), (page.Total, page.Page, page.PageSize));
        Assert.Empty(page.Players);
    }

    [Fact]
    public void Page_ListsEveryoneThatScored_BestFirst_PeopleAndBotsAlike_EvenTheBotsThatStopped()
    {
        Player("Lucio", 206);
        Player("enzo", 1541, isBot: true, retired: true);
        Player("lia", 88, isBot: true);
        Player("idle", 0);

        var players = _players.Page().Players;

        Assert.Equal(new[] { (1, "enzo", 1541L), (2, "Lucio", 206L), (3, "lia", 88L) }, players.Select(player => (player.Rank, player.Name, player.Score)));
        Assert.Equal(new[] { 2, 2, 1 }, players.Select(player => player.Achievements));
        Assert.Equal(new[] { "high-score", "high-score", "first-steps" }, players.Select(player => player.Badge!.Id));
    }

    [Fact]
    public void Page_GoesByPages_AndStaysWithinWhatThereIs()
    {
        foreach (var number in Enumerable.Range(1, 7)) Player($"p{number}", number * 10);

        var second = _players.Page(2, 3);
        var beyond = _players.Page(99, 3);
        var odd = _players.Page(0, 0);

        Assert.Equal((7, 2, 3), (second.Total, second.Page, second.PageSize));
        Assert.Equal(new[] { 4, 5, 6 }, second.Players.Select(player => player.Rank));
        Assert.Equal(3, beyond.Page);
        Assert.Equal(new[] { 7 }, beyond.Players.Select(player => player.Rank));
        Assert.Equal((1, PlayerDirectory.DefaultPageSize), (odd.Page, odd.PageSize));
        Assert.Equal(PlayerDirectory.MaxPageSize, _players.Page(1, 100000).PageSize);
    }

    [Fact]
    public void Page_LookingForAName_KeepsTheRankOfTheWholeList()
    {
        Player("Ana", 300);
        Player("Bianca", 200);
        Player("Mariana", 100);

        var found = _players.Page(search: " AN ");

        Assert.Equal(new[] { (1, "Ana"), (2, "Bianca"), (3, "Mariana") }, found.Players.Select(player => (player.Rank, player.Name)));
        Assert.Equal(2, _players.Page(search: "ana").Total);
        Assert.Empty(_players.Page(search: "zzz").Players);
    }

    [Fact]
    public void Find_GivesThePlaceTheStatsAndWhatThePlayerUnlocked()
    {
        Player("Ana", 300);
        var lucio = Player("lucio", 250, displayName: "Lucio");

        var player = _players.Find(PlayerDirectory.KeyOf(lucio.Id).ToUpperInvariant())!;

        Assert.Equal((2, "Lucio", 250L, 2), (player.Summary.Rank, player.Summary.Name, player.Summary.Score, player.Summary.Achievements));
        Assert.Equal((250L, 2L, 1L), (player.Stats[StatKeys.BestScore], player.Stats[StatKeys.Kills], player.Stats[StatKeys.Games]));
        Assert.Equal(new[] { "first-steps", "high-score" }, player.Achievements.Select(unlocked => unlocked.Id).Order());
        Assert.Equal(_time.GetUtcNow(), player.Since);
    }

    [Fact]
    public void Find_BotsMadeAtTheSameMoment_AreEachSaidToPlaySinceADayOfTheirOwn_BeforeTheyWereMade_AndAlwaysTheSame()
    {
        var bots = Enumerable.Range(1, 12).Select(number => Player($"bot_{number:00}", 100 + number, isBot: true)).ToList();

        var since = bots.Select(bot => _players.Find(PlayerDirectory.KeyOf(bot.Id))!.Since).ToList();

        Assert.All(since, moment => Assert.InRange(moment, _time.GetUtcNow() - BotAccountService.SinceSpread, _time.GetUtcNow()));
        Assert.True(since.Select(moment => moment.UtcDateTime.Date).Distinct().Count() >= 6, "the bots share too few days");
        Assert.Equal(since, bots.Select(bot => _players.Find(PlayerDirectory.KeyOf(bot.Id))!.Since));
        Assert.Equal(since, bots.Select(BotAccountService.PlayingSince));
    }

    [Fact]
    public void Find_APerson_PlaysSinceTheAccountWasMade()
    {
        var person = Player("Ana", 300);

        Assert.Equal(person.CreatedAt, BotAccountService.PlayingSince(person));
        Assert.Equal(person.CreatedAt, _players.Find(PlayerDirectory.KeyOf(person.Id))!.Since);
    }

    [Fact]
    public void Find_AKeyOfNobody_IsNull()
    {
        Player("Ana", 300);

        Assert.Null(_players.Find("0123456789abcdef"));
        Assert.Null(_players.Find(""));
        Assert.Null(_players.Find(null));
    }

    [Fact]
    public void KeyOf_IsTheSameForTheSameAccount_AndSaysNothingOfIt()
    {
        var id = Guid.NewGuid();

        Assert.Equal(PlayerDirectory.KeyOf(id), PlayerDirectory.KeyOf(id));
        Assert.NotEqual(PlayerDirectory.KeyOf(id), PlayerDirectory.KeyOf(Guid.NewGuid()));
        Assert.Matches("^[0-9a-f]{16}$", PlayerDirectory.KeyOf(id));
        Assert.DoesNotContain(PlayerDirectory.KeyOf(id), id.ToString("N"));
    }

    [Fact]
    public void Answers_NeverGiveTheAccountIdTheTagOrWhoIsABot()
    {
        var person = Player("Lucio", 206);
        var bot = Player("enzo", 1541, isBot: true, retired: true);
        var controller = new PlayersController(_players);

        var list = Json(controller.List());
        var one = Json(controller.One(PlayerDirectory.KeyOf(bot.Id)));
        var text = list.GetRawText() + one.GetRawText();

        Assert.Equal(new[] { "key", "rank", "name", "score", "achievements", "level", "badge", "badgeId" }, list.GetProperty("players")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(new[] { "since", "stats", "unlocked", "key", "rank", "name", "score", "achievements", "level", "badge", "badgeId" }, one.EnumerateObject().Select(property => property.Name));
        Assert.DoesNotContain("bot", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("retired", text, StringComparison.OrdinalIgnoreCase);
        foreach (var account in new[] { person, bot })
        {
            Assert.DoesNotContain(account.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(account.Id.ToString("N"), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(account.Tag.ToString(), text);
        }
    }

    [Fact]
    public void One_AnUnknownKey_Is404_AndBothAreOpenToAnyone()
    {
        Assert.IsType<NotFoundResult>(new PlayersController(_players).One("nobody"));
        Assert.NotNull(typeof(PlayersController).GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Fact]
    public void Leaderboard_GivesTheKeyOfAnAccount_SoItsPlayerCanBeLookedAt_AndNoneForAGuest()
    {
        var lucio = Player("Lucio", 206);
        var boards = new MemoryScoreBoardStore();
        new ScoreIntake(_accounts, boards, _time).Take([new ReportedScore("Zeca", null, 90)]);

        var top = new LeaderboardService(_accounts, _stats, _time, boards).Top();

        Assert.Equal(new[] { PlayerDirectory.KeyOf(lucio.Id), null }, top.Select(entry => entry.Player));
    }
}
