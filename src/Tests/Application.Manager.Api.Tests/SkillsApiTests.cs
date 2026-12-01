using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Hubs;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Library.Commons.Api.Entities.Requests.Join;
using Library.Commons.Eventbus.RabbitMq.Interfaces;
using Library.Commons.Game.Domain.Entities.Eventbus.Payloads;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using RabbitMQ.Client;

namespace Application.Manager.Api.Tests;

/// <summary>The skill tree of accounts through the manager (docs/PROGRESSION.md): what a browser and a game server see.</summary>
public sealed class SkillsApiTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _store = new(null);
    private readonly MemoryProgressStore _progress = new();
    private readonly MemorySkillStore _ranks = new();
    private readonly AccountService _accounts;
    private readonly ProgressionService _progression;
    private readonly SkillService _skills;

    public SkillsApiTests()
    {
        _accounts = new AccountService(_store, AccountThrottles.Create(_time), null, new RecoveryPhrase(), new SecretHasher(1), _time);
        _progression = new ProgressionService(_progress, _time);
        _skills = new SkillService(_ranks, _progression);
    }

    private Registration Register(int level = 1)
    {
        var registration = _accounts.Register("Vini", 9291, null, "203.0.113.7").Value!;
        AtLevel(registration.Account.Id, level);
        return registration;
    }

    private void AtLevel(Guid accountId, int level) => _progress.Change(accountId, _ => new Progress(XpRules.XpToReach(level)));

    private static ControllerContext Context(string? token)
    {
        var http = new DefaultHttpContext();
        if (token is not null) http.Request.Headers.Authorization = $"Bearer {token}";
        return new ControllerContext { HttpContext = http };
    }

    private SkillsController Controller(string? token = null) => new(_skills, _accounts) { ControllerContext = Context(token) };

    private static (int Status, JsonElement Body) Read(IActionResult result)
    {
        var answer = Assert.IsAssignableFrom<ObjectResult>(result);
        return (answer.StatusCode ?? StatusCodes.Status200OK, JsonSerializer.SerializeToElement(answer.Value, answer.Value!.GetType(), WebJson));
    }

    private static void AssertError(IActionResult result, int status, string error)
    {
        var (actual, body) = Read(result);
        Assert.Equal((status, error), (actual, body.GetProperty("error").GetString()));
    }

    // The service

    [Fact]
    public void ANewAccount_HasNoPointsAndNoRanks()
    {
        var sheet = _skills.SheetOf(Register().Account.Id);

        Assert.Equal((1, 0, 0, 0), (sheet.Standing.Level, sheet.Points, sheet.Spent, sheet.Free));
        Assert.Empty(sheet.Ranks);
    }

    [Fact]
    public void Spend_PutsAPointInTheSkill_AndKeepsIt()
    {
        var account = Register(level: 4).Account.Id;

        var spent = _skills.Spend(account, "aim");

        Assert.True(spent.Succeeded);
        Assert.Equal((3, 1, 2), (spent.Value.Points, spent.Value.Spent, spent.Value.Free));
        Assert.Equal(1, _skills.SheetOf(account).Ranks["aim"]);
    }

    [Theory]
    [InlineData("flight", SkillErrors.UnknownSkill)]
    [InlineData("range", SkillErrors.PrerequisiteMissing)]
    public void Spend_ARefusedPoint_ChangesNothing(string skill, string error)
    {
        var account = Register(level: 10).Account.Id;

        var spent = _skills.Spend(account, skill);

        Assert.Equal(error, spent.Error);
        Assert.Empty(_skills.SheetOf(account).Ranks);
    }

    [Fact]
    public void Spend_WithoutAFreePoint_IsRefused()
    {
        var account = Register(level: 2).Account.Id;
        _skills.Spend(account, "aim");

        Assert.Equal(SkillErrors.NotEnoughPoints, _skills.Spend(account, "aim").Error);
    }

    [Fact]
    public void Reset_TakesEveryPointBack_ToBeSpentAgain()
    {
        var account = Register(level: 3).Account.Id;
        _skills.Spend(account, "aim");
        _skills.Spend(account, "aim");

        var sheet = _skills.Reset(account);

        Assert.Equal((2, 0, 2), (sheet.Points, sheet.Spent, sheet.Free));
        Assert.True(_skills.Spend(account, "magnet").Succeeded);
    }

    [Fact]
    public void RanksToPlayWith_AreTheRanksAsTheyTravel_AndNoneWithoutAny()
    {
        var account = Register(level: 4).Account.Id;
        Assert.Null(_skills.RanksToPlayWith(account));

        _skills.Spend(account, "aim");
        _skills.Spend(account, "aim");
        _skills.Spend(account, "range");

        Assert.Equal("aim:2,range:1", _skills.RanksToPlayWith(account));
    }

    [Fact]
    public void RanksToPlayWith_MoreThanTheLevelGives_AreNone()
    {
        var account = Register(level: 2).Account.Id;
        _ranks.Change(account, _ => new Dictionary<string, int> { ["aim"] = 3 });

        Assert.Null(_skills.RanksToPlayWith(account));
    }

    [Fact]
    public void BotRanks_SpendEveryPointOfTheLevel_AlwaysTheSameForTheAccount()
    {
        var bot = Guid.NewGuid();

        var ranks = _skills.BotRanks(bot, 12);

        Assert.Equal(ranks, _skills.BotRanks(bot, 12));
        Assert.Equal(11, SkillTree.Spent(SkillRanks.Parse(ranks)));
        Assert.Null(_skills.BotRanks(bot, 1));
    }

    // The controller

    [Fact]
    public void TheTree_IsReadByAnyone_WithItsSkillsAndThePointsALevelGives()
    {
        var (status, body) = Read(Controller().Tree());

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Equal(1, body.GetProperty("pointsPerLevel").GetInt32());
        var skills = body.GetProperty("skills").EnumerateArray().ToList();
        Assert.Equal(SkillTree.Default.Skills.Select(skill => skill.Id), skills.Select(skill => skill.GetProperty("id").GetString()));
        var range = skills.Single(skill => skill.GetProperty("id").GetString() == "range");
        Assert.Equal(("shooting", "ShotRange", 5, "aim", 2), (range.GetProperty("branch").GetString(), range.GetProperty("effect").GetString(),
            range.GetProperty("maxRanks").GetInt32(), range.GetProperty("requires").GetString(), range.GetProperty("requiresRank").GetInt32()));
        Assert.False(skills[0].TryGetProperty("requires", out _));
    }

    [Fact]
    public void TheSheet_SaysTheLevelThePointsAndTheRanks()
    {
        var registration = Register(level: 5);
        _skills.Spend(registration.Account.Id, "magnet");

        var (status, body) = Read(Controller(registration.Token).Sheet());

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Equal((5, 4, 1, 3), (body.GetProperty("level").GetInt32(), body.GetProperty("points").GetInt32(), body.GetProperty("spent").GetInt32(), body.GetProperty("free").GetInt32()));
        Assert.Equal(1, body.GetProperty("ranks").GetProperty("magnet").GetInt32());
        Assert.NotEmpty(body.GetProperty("skills").EnumerateArray());
    }

    [Fact]
    public void TheSheet_SpendAndReset_WithoutAnAccount_AreRefused()
    {
        AssertError(Controller().Sheet(), StatusCodes.Status401Unauthorized, AccountErrors.InvalidToken);
        AssertError(Controller("nope").Spend("aim"), StatusCodes.Status401Unauthorized, AccountErrors.InvalidToken);
        AssertError(Controller().Reset(), StatusCodes.Status401Unauthorized, AccountErrors.InvalidToken);
    }

    [Fact]
    public void Spend_AnswersTheSheet_OrWhyNot()
    {
        var registration = Register(level: 2);

        var (status, body) = Read(Controller(registration.Token).Spend("aim"));

        Assert.Equal((StatusCodes.Status200OK, 1), (status, body.GetProperty("ranks").GetProperty("aim").GetInt32()));
        AssertError(Controller(registration.Token).Spend("aim"), StatusCodes.Status409Conflict, SkillErrors.NotEnoughPoints);
        AssertError(Controller(registration.Token).Spend("flight"), StatusCodes.Status404NotFound, SkillErrors.UnknownSkill);
    }

    [Fact]
    public void Reset_AnswersTheSheetWithEveryPointFree()
    {
        var registration = Register(level: 3);
        _skills.Spend(registration.Account.Id, "armor");

        var (status, body) = Read(Controller(registration.Token).Reset());

        Assert.Equal((StatusCodes.Status200OK, 2, 0), (status, body.GetProperty("free").GetInt32(), body.GetProperty("spent").GetInt32()));
        Assert.Empty(body.GetProperty("ranks").EnumerateObject());
    }

    // Where skills travel

    [Fact]
    public void AJoin_OfASignedInPlayer_TellsTheGameServersItsSkills_AndAGuestHasNone()
    {
        var registration = Register(level: 3);
        _skills.Spend(registration.Account.Id, "aim");
        var publisher = Substitute.For<IEventbusPublisher<IBasicProperties>>();
        JoinController Join(string? token) => new(new JsonSerializerOptions(), publisher, Substitute.For<IHubContext<ManagerHub>>(), new RoomRegistry(_time), _accounts,
            skills: _skills)
        {
            ControllerContext = Context(token),
        };

        Join(registration.Token).Join(new JoinRequest { Id = "c1", Nickname = "x" });
        Join(null).Join(new JoinRequest { Id = "c2", Nickname = "ana" });

        var published = publisher.ReceivedCalls().SelectMany(call => call.GetArguments()).OfType<PlayerJoinPayload>().ToList();
        Assert.Equal(new[] { "aim:1", null }, published.Select(payload => payload.Skills));
    }

    [Fact]
    public void AJoin_WhoseSkillsCannotBeRead_StillGoesThrough_WithoutThem()
    {
        var registration = Register(level: 3);
        var broken = Substitute.For<ISkillStore>();
        broken.Get(default).ReturnsForAnyArgs(_ => throw new InvalidOperationException("down"));
        var publisher = Substitute.For<IEventbusPublisher<IBasicProperties>>();
        var join = new JoinController(new JsonSerializerOptions(), publisher, Substitute.For<IHubContext<ManagerHub>>(), new RoomRegistry(_time), _accounts,
            skills: new SkillService(broken, _progression))
        {
            ControllerContext = Context(registration.Token),
        };

        Assert.IsType<OkResult>(join.Join(new JoinRequest { Id = "c1", Nickname = "x" }));

        Assert.Null(publisher.ReceivedCalls().SelectMany(call => call.GetArguments()).OfType<PlayerJoinPayload>().Single().Skills);
    }

    [Fact]
    public void TheAccountsOfBots_ComeWithSkills_SpentForTheirLevel()
    {
        var bots = new BotAccountService(_store, _time);
        var luca = bots.Ensure(["luca_07"]).Accounts["luca_07"];
        AtLevel(luca, 8);

        var answer = Assert.IsType<JsonResult>(new BotAccountsController(bots, skills: _skills, progression: _progression)
            .Ensure(new AccountNamesRequest { Names = ["luca_07"] }));

        var listed = JsonSerializer.SerializeToElement(answer.Value, WebJson).GetProperty("bots").EnumerateArray().Single();
        Assert.Equal(_skills.BotRanks(luca, 8), listed.GetProperty("skills").GetString());
        Assert.Equal(7, SkillTree.Spent(SkillRanks.Parse(listed.GetProperty("skills").GetString())));
    }
}

/// <summary>Skills in the database.</summary>
public sealed class EfSkillStoreTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();
    private readonly Guid _account = Guid.NewGuid();

    public void Dispose() => _host.Dispose();

    private EfSkillStore Store() => new(_host.Factory);

    [Fact]
    public void AnAccountThatSpentNothing_HasNoRanks()
        => Assert.Empty(Store().Get(_account));

    [Fact]
    public void Ranks_AreKept_AndReadBackByAnotherStore()
    {
        Store().Change(_account, _ => new Dictionary<string, int> { ["aim"] = 2, ["range"] = 1 });

        Assert.Equal(new Dictionary<string, int> { ["aim"] = 2, ["range"] = 1 }, Store().Get(_account));
    }

    [Fact]
    public void AChange_ThatAnswersNull_LeavesThemAsTheyWere()
    {
        Store().Change(_account, _ => new Dictionary<string, int> { ["aim"] = 1 });

        var kept = Store().Change(_account, _ => null);

        Assert.Equal(new Dictionary<string, int> { ["aim"] = 1 }, kept);
    }

    [Fact]
    public void AReset_KeepsNoRanks()
    {
        Store().Change(_account, _ => new Dictionary<string, int> { ["aim"] = 1 });

        Store().Change(_account, _ => new Dictionary<string, int>());

        Assert.Empty(Store().Get(_account));
    }

    [Fact]
    public void TheSkillService_SpendsAndResetsThroughIt()
    {
        var progress = new MemoryProgressStore();
        progress.Change(_account, _ => new Progress(XpRules.XpToReach(4)));
        var skills = new SkillService(Store(), new ProgressionService(progress, TimeProvider.System));

        skills.Spend(_account, "aim");
        skills.Spend(_account, "aim");
        skills.Spend(_account, "reload");

        Assert.Equal("aim:2,reload:1", skills.RanksToPlayWith(_account));
        Assert.Equal(3, skills.Reset(_account).Free);
        Assert.Empty(Store().Get(_account));
    }
}
