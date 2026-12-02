using System.Reflection;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Tests.Mcp;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Keeping;
using Library.Commons.Api.Attributes.Filters;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>Lives in keeping at the manager (docs/GAME_DESIGN.md, 5c; docs/DATABASE.md, <c>kept_lives</c>): kept, taken once, expired, and nothing without the table.</summary>
public sealed class KeptLivesTests : IDisposable
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly AchievementService _achievements;
    private readonly PersistenceTestHost _database = new();
    private readonly Account _account;

    public KeptLivesTests()
    {
        _achievements = new AchievementService(_accounts, _stats, _time);
        _account = new Account(Guid.NewGuid(), "Vini", 4711, Account.NoPhrase, _time.GetUtcNow(), [], null);
        Assert.True(_accounts.TryAdd(_account));
    }

    public void Dispose() => _database.Dispose();

    public static TheoryData<string> Stores => new() { "memory", "database" };

    private IKeptLifeStore Store(string kind) => kind == "memory" ? new MemoryKeptLifeStore() : new EfKeptLifeStore(_database.Factory);

    private KeptLifeService Service(IKeptLifeStore store) => new(store, new KeptLifeOptions(), _achievements, _time);

    private static readonly string Device = "d:" + KeptLifeRules.HashKey("Abc_def-0123456789ABCDEFGHIJKLMNOPQRSTUVWXY");
    private string AccountOwner => KeptLifeRules.OwnerOf(_account.Id, null)!;

    private static string Life(long score = 240) => KeptLifeCodec.Write(new KeptLife { Score = score, FoodsEaten = 12 });

    private KeptLifeDeposit Deposit(string? owner = null, string origin = KeptLifeRules.OpenOrigin, string kind = KeptLifeKinds.Dropped, long score = 240,
        bool report = false)
        => new(owner ?? Device, origin, kind, Life(score), report ? _account.Id : null,
            report ? new KeptLifeReport { ReportId = Guid.NewGuid(), Counters = new() { [StatKeys.Games] = 1, [StatKeys.Kills] = 2 } } : null);

    private long Games => _stats.Get(_account.Id).Counters.GetValueOrDefault(StatKeys.Games);

    [Theory]
    [MemberData(nameof(Stores))]
    public void AKeptLife_IsTakenOnce_TwoTabsOrAReplayGetNothing(string kind)
    {
        var service = Service(Store(kind));
        Assert.Null(service.Keep(Deposit()));

        var first = service.Take(Device, KeptLifeRules.OpenOrigin);
        var second = service.Take(Device, KeptLifeRules.OpenOrigin);

        Assert.Equal(240, KeptLifeCodec.TryRead(first)!.Score);
        Assert.Null(second);
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public void ALifeOfAPrivateRoom_ComesBackOnlyThere_AndStaysKeptMeanwhile(string kind)
    {
        var service = Service(Store(kind));
        var room = "private:" + Guid.NewGuid().ToString("N");
        service.Keep(Deposit(origin: room));

        Assert.Null(service.Take(Device, KeptLifeRules.OpenOrigin));
        Assert.Null(service.Take(Device, "private:" + Guid.NewGuid().ToString("N")));
        Assert.NotNull(service.Take(Device, room));
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public void AnExpiredLife_IsNotGiven_AndItsReportIsAppliedOnce(string kind)
    {
        var service = Service(Store(kind));
        service.Keep(Deposit(AccountOwner, report: true));
        _time.Advance(TimeSpan.FromMinutes(11));

        Assert.Null(service.Take(AccountOwner, KeptLifeRules.OpenOrigin));
        Assert.Equal(0, service.ExpireDue());
        Assert.Equal(1, Games);
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public void ALifeThatIsTaken_NeverSendsItsReport_SoTheLifeIsCountedOnceWhenItReallyEnds(string kind)
    {
        var service = Service(Store(kind));
        service.Keep(Deposit(AccountOwner, report: true));

        Assert.NotNull(service.Take(AccountOwner, KeptLifeRules.OpenOrigin));
        _time.Advance(TimeSpan.FromHours(1));
        service.ExpireDue();

        Assert.Equal(0, Games);
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public void OneOwnerHasOneLife_ANewerOneEndsTheOlder_WhoseReportIsNotLost(string kind)
    {
        var service = Service(Store(kind));
        service.Keep(Deposit(AccountOwner, score: 100, report: true));
        _time.Advance(TimeSpan.FromSeconds(5));
        service.Keep(Deposit(AccountOwner, score: 300, report: true));

        Assert.Equal(300, KeptLifeCodec.TryRead(service.Take(AccountOwner, KeptLifeRules.OpenOrigin))!.Score);
        Assert.Null(service.Take(AccountOwner, KeptLifeRules.OpenOrigin));
        Assert.Equal(1, Games);
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public void TheCounts_AreByKind_AndOfTheLastDay(string kind)
    {
        var service = Service(Store(kind));
        service.Keep(Deposit(Device));
        service.Keep(Deposit(AccountOwner, kind: KeptLifeKinds.Restart));
        service.Take(Device, KeptLifeRules.OpenOrigin);

        var counts = service.Counts()!;

        Assert.Equal(0, counts.InKeeping[KeptLifeKinds.Dropped]);
        Assert.Equal(1, counts.InKeeping[KeptLifeKinds.Restart]);
        Assert.Equal(1, counts.GivenBack);
        _time.Advance(TimeSpan.FromMinutes(20));
        service.ExpireDue();
        Assert.Equal(1, service.Counts()!.Expired);
        _time.Advance(TimeSpan.FromDays(3));
        service.ExpireDue();
        Assert.Equal((0, 0), (service.Counts()!.GivenBack, service.Counts()!.Expired));
    }

    public static TheoryData<KeptLifeDeposit> Refused => new()
    {
        new KeptLifeDeposit("someone", KeptLifeRules.OpenOrigin, KeptLifeKinds.Dropped, Life(), null, null),
        new KeptLifeDeposit(Device, "anywhere", KeptLifeKinds.Dropped, Life(), null, null),
        new KeptLifeDeposit(Device, KeptLifeRules.OpenOrigin, "nap", Life(), null, null),
        new KeptLifeDeposit(Device, KeptLifeRules.OpenOrigin, KeptLifeKinds.Dropped, "{\"version\":1,\"score\":-5}", null, null),
        new KeptLifeDeposit(Device, KeptLifeRules.OpenOrigin, KeptLifeKinds.Dropped, "{\"version\":9}", null, null),
        new KeptLifeDeposit(Device, KeptLifeRules.OpenOrigin, KeptLifeKinds.Dropped, Life(), null, new KeptLifeReport()),
        new KeptLifeDeposit(Device, KeptLifeRules.OpenOrigin, KeptLifeKinds.Dropped, Life(), Guid.NewGuid(), null),
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void ALifeThatIsNotOneOurServerWrites_IsRefused(KeptLifeDeposit deposit)
        => Assert.Equal(KeptLifeErrors.Invalid, Service(new MemoryKeptLifeStore()).Keep(deposit));

    [Fact]
    public void ADocumentPastTheSizeCap_IsRefused()
    {
        var deposit = Deposit() with { Document = Life()[..^1] + ",\"pad\":\"" + new string('a', KeptLifeService.MaxDocument) + "\"}" };

        Assert.Equal(KeptLifeErrors.TooLarge, Service(new MemoryKeptLifeStore()).Keep(deposit));
    }

    [Fact]
    public void WithoutTheTable_NothingIsKept_NothingIsGiven_AndNothingThrows()
    {
        using (var context = _database.Factory.CreateDbContext()) context.Database.ExecuteSqlRaw("DROP TABLE kept_lives");
        var service = Service(new EfKeptLifeStore(_database.Factory));

        Assert.Equal(KeptLifeErrors.Unavailable, service.Keep(Deposit()));
        Assert.Null(service.Take(Device, KeptLifeRules.OpenOrigin));
        Assert.Equal(0, service.ExpireDue());
        Assert.Null(service.Counts());
    }

    [Fact]
    public void OnlyAGameServer_PutsInOrTakesALife()
    {
        foreach (var name in new[] { nameof(KeptLivesController.Keep), nameof(KeptLivesController.Take) })
            Assert.NotNull(typeof(KeptLivesController).GetMethod(name)!.GetCustomAttribute<ApiKeyAuth>());
    }

    [Fact]
    public void TheEndpoints_AnswerAsTheServiceSays()
    {
        var controller = new KeptLivesController(Service(new MemoryKeptLifeStore())) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

        Assert.IsType<NoContentResult>(controller.Keep(new KeptLifeRequest { Owner = Device, Origin = KeptLifeRules.OpenOrigin, Kind = KeptLifeKinds.Dropped, Document = Life() }));
        Assert.IsType<BadRequestObjectResult>(controller.Keep(new KeptLifeRequest { Owner = "x" }));
        var taken = Assert.IsType<OkObjectResult>(controller.Take(new TakeKeptLifeRequest { Owner = Device, Origin = KeptLifeRules.OpenOrigin }));
        Assert.Equal(Life(), ((KeptLifeResponse)taken.Value!).Document);
        Assert.IsType<NoContentResult>(controller.Take(new TakeKeptLifeRequest { Owner = Device, Origin = KeptLifeRules.OpenOrigin }));
    }

    [Fact]
    public async Task TheMcpTool_TellsCountsAndSettings_AndNoOwner()
    {
        await using var host = await McpTestHost.StartAsync();
        var service = host.Services.GetRequiredService<KeptLifeService>();
        service.Keep(Deposit(Device));
        service.Keep(Deposit(AccountOwner, kind: KeptLifeKinds.Paused));
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var result = await client.CallToolAsync("kept_lives", new Dictionary<string, object?>());
        var text = McpTestHost.TextOf(result);
        var json = JsonDocument.Parse(text).RootElement;

        Assert.Equal(1, json.GetProperty("inKeepingNow").GetProperty("dropped").GetInt32());
        Assert.Equal(1, json.GetProperty("inKeepingNow").GetProperty("paused").GetInt32());
        Assert.Equal(10, json.GetProperty("settings").GetProperty("keptMinutesAfterADropOrRestart").GetInt32());
        Assert.Equal(24, json.GetProperty("settings").GetProperty("keptHoursWhenPaused").GetInt32());
        Assert.DoesNotContain(_account.Id.ToString("N"), text);
        Assert.DoesNotContain(Device[2..], text);
    }
}

/// <summary>A life put away on purpose (docs/GAME_DESIGN.md, 5d), as the manager keeps it and as the lobby shows it to its owner.</summary>
public sealed class PausedLivesTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _store = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly AccountService _accounts;
    private readonly KeptLifeService _kept;
    private const string Key = "Abc_def-0123456789ABCDEFGHIJKLMNOPQRSTUVWXY";
    private static readonly string Device = "d:" + KeptLifeRules.HashKey(Key);

    public PausedLivesTests()
    {
        _accounts = new AccountService(_store, AccountThrottles.Create(_time), null, new RecoveryPhrase(), new SecretHasher(1), _time);
        _kept = new KeptLifeService(new MemoryKeptLifeStore(), new KeptLifeOptions(), new AchievementService(_store, _stats, _time), _time);
    }

    private static string Life() => KeptLifeCodec.Write(new KeptLife { Score = 240, PerkCount = 3, Paused = true });

    private KeptLivesController Controller(string? key = null, string? token = null)
    {
        var http = new DefaultHttpContext();
        if (key is not null) http.Request.Headers[KeptLivesController.KeepKeyHeader] = key;
        if (token is not null) http.Request.Headers.Authorization = $"Bearer {token}";
        return new KeptLivesController(_kept, _accounts) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    [Fact]
    public void APausedLife_IsKeptADay_ADroppedOneTenMinutes()
    {
        _kept.Keep(new KeptLifeDeposit(Device, KeptLifeRules.OpenOrigin, KeptLifeKinds.Paused, Life(), null, null));

        Assert.Equal(_time.GetUtcNow().AddHours(24), _kept.Waiting(Device)!.KeptUntil);
        _time.Advance(TimeSpan.FromHours(23));
        Assert.NotNull(_kept.Take(Device, KeptLifeRules.OpenOrigin));
    }

    [Fact]
    public void TheLobby_ShowsItsOwnerTheLifeWaiting_AndNobodyElse()
    {
        _kept.Keep(new KeptLifeDeposit(Device, KeptLifeRules.OpenOrigin, KeptLifeKinds.Paused, Life(), null, null));

        var mine = Assert.IsType<OkObjectResult>(Controller(Key).Mine());
        var shown = (WaitingLifeResponse)mine.Value!;

        Assert.Equal((240L, 3, "paused"), (shown.Score, shown.Perks, shown.Kind));
        Assert.Null(shown.Room);
        Assert.IsType<NoContentResult>(Controller("Zyx_wvu-9876543210ZYXWVUTSRQPONMLKJIHGFEDCB").Mine());
        Assert.IsType<NoContentResult>(Controller().Mine());
    }

    [Fact]
    public void ASignedInPlayer_SeesTheLifeOfItsAccount()
    {
        var registration = _accounts.Register("Vini", 9291, null, "203.0.113.7").Value!;
        var account = _accounts.Authenticate(registration.Token)!;
        _kept.Keep(new KeptLifeDeposit(KeptLifeRules.OwnerOf(account.Id, null), KeptLifeRules.OpenOrigin, KeptLifeKinds.Paused, Life(), account.Id, null));

        Assert.IsType<OkObjectResult>(Controller(token: registration.Token).Mine());
    }

    [Fact]
    public void StartingFresh_EndsTheLifeForGood_AndCountsItsReportOnce()
    {
        var registration = _accounts.Register("Vini", 9291, null, "203.0.113.7").Value!;
        var account = _accounts.Authenticate(registration.Token)!;
        var report = new KeptLifeReport { ReportId = Guid.NewGuid(), Counters = new() { [StatKeys.Games] = 1 } };
        _kept.Keep(new KeptLifeDeposit(KeptLifeRules.OwnerOf(account.Id, null), KeptLifeRules.OpenOrigin, KeptLifeKinds.Paused, Life(), account.Id, report));

        Assert.IsType<NoContentResult>(Controller(token: registration.Token).StartFresh());
        Controller(token: registration.Token).StartFresh();

        Assert.IsType<NoContentResult>(Controller(token: registration.Token).Mine());
        Assert.Null(_kept.Take(KeptLifeRules.OwnerOf(account.Id, null), KeptLifeRules.OpenOrigin));
        Assert.Equal(1, _stats.Get(account.Id).Counters[StatKeys.Games]);
    }

    [Fact]
    public void AGameServer_AsksWhetherALifeIsWaiting_BeforeAStepAway()
    {
        Assert.False(Read(Controller().Peek(new TakeKeptLifeRequest { Owner = Device })));
        _kept.Keep(new KeptLifeDeposit(Device, KeptLifeRules.OpenOrigin, KeptLifeKinds.Dropped, Life(), null, null));

        Assert.True(Read(Controller().Peek(new TakeKeptLifeRequest { Owner = Device })));
        Assert.NotNull(typeof(KeptLivesController).GetMethod(nameof(KeptLivesController.Peek))!.GetCustomAttribute<ApiKeyAuth>());
    }

    [Fact]
    public void APausedLifeReplacingAWaitingOne_IsNotSilent_TheOlderReportIsApplied()
    {
        var registration = _accounts.Register("Vini", 9291, null, "203.0.113.7").Value!;
        var account = _accounts.Authenticate(registration.Token)!;
        var owner = KeptLifeRules.OwnerOf(account.Id, null);
        _kept.Keep(new KeptLifeDeposit(owner, KeptLifeRules.OpenOrigin, KeptLifeKinds.Dropped, Life(), account.Id,
            new KeptLifeReport { ReportId = Guid.NewGuid(), Counters = new() { [StatKeys.Games] = 1 } }));

        _kept.Keep(new KeptLifeDeposit(owner, KeptLifeRules.OpenOrigin, KeptLifeKinds.Paused, Life(), account.Id, null));

        Assert.Equal(1, _stats.Get(account.Id).Counters[StatKeys.Games]);
        Assert.Equal("paused", _kept.Waiting(owner)!.Kind);
    }

    private static bool Read(IActionResult result)
        => JsonSerializer.SerializeToElement(((OkObjectResult)result).Value).GetProperty("waiting").GetBoolean();
}
