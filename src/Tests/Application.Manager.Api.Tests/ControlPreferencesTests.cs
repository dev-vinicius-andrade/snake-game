using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Tests.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>The control preferences of accounts (docs/ACCOUNTS.md): the document and its checks, the stores, the endpoints, the summary and the missing table.</summary>
public sealed class ControlPreferencesTests : IDisposable
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accountStore = new(null);
    private readonly AccountService _accounts;
    private readonly PersistenceTestHost _database = new();

    public ControlPreferencesTests()
    {
        _accounts = new AccountService(_accountStore, AccountThrottles.Create(_time), null, new RecoveryPhrase(), new SecretHasher(1), _time);
    }

    public void Dispose() => _database.Dispose();

    private long Now => _time.GetUtcNow().ToUnixTimeMilliseconds();

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private string Doc(string steering = "keyboard", long? at = null, string extra = "")
        => $$"""{"version":1,"updatedAt":{{at ?? Now}},"steering":"{{steering}}"{{extra}}}""";

    private ControlPreferenceService Service(IControlPreferenceStore? store = null) => new(store ?? new MemoryControlPreferenceStore(), _accountStore, _time);

    private Registration Register(string name = "Vini", int tag = 9291) => _accounts.Register(name, tag, null, "203.0.113.7").Value!;

    private ControlPreferencesController Controller(ControlPreferenceService service, string? token)
    {
        var http = new DefaultHttpContext();
        if (token is not null) http.Request.Headers.Authorization = $"Bearer {token}";
        return new ControlPreferencesController(service, _accounts) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    private static (int Status, JsonElement Body) Read(IActionResult result)
    {
        var answer = Assert.IsAssignableFrom<ObjectResult>(result);
        return (answer.StatusCode ?? StatusCodes.Status200OK, JsonSerializer.SerializeToElement(answer.Value, answer.Value!.GetType(), WebJson));
    }

    private sealed class BrokenStore : IControlPreferenceStore
    {
        public ControlPreferencesDocument? Get(Guid accountId) => throw new InvalidOperationException("relation \"account_preferences\" does not exist");

        public ControlPreferencesDocument Save(Guid accountId, ControlPreferencesDocument document) => throw new InvalidOperationException("no table");

        public IReadOnlyList<(Guid AccountId, string Steering)> Steerings() => throw new InvalidOperationException("no table");
    }

    // The checks

    [Fact]
    public void ADocument_WithOnlyWhatIsRequired_TakesTheDefaultsForTheRest()
    {
        var document = ControlPreferenceRules.Check(Json(Doc("mouse")), _time.GetUtcNow())!;

        Assert.Equal(("mouse", "head", false, 0.5, false, true), (document.Steering, document.FaceMode, document.Sound.Muted, document.Sound.Volume, document.Hud.Details, document.Hud.Minimap));
    }

    [Fact]
    public void ADocument_KeepsWhatIsChosen_AndDropsWhatIsUnknown()
    {
        var extra = """,  "faceMode":"eyes","sound":{"muted":true,"volume":0.25,"cameraId":"abc"},"hud":{"details":true,"minimap":false,"x":1},"cameraId":"device-1","calibration":[1,2,3],"email":"a@b.c" """;
        var raw = Json(Doc("keyboard", extra: extra));

        var written = ControlPreferenceRules.Write(ControlPreferenceRules.Check(raw, _time.GetUtcNow())!);

        Assert.DoesNotContain("cameraId", written);
        Assert.DoesNotContain("calibration", written);
        Assert.DoesNotContain("email", written);
        var kept = JsonDocument.Parse(written).RootElement;
        Assert.Equal(new[] { "faceMode", "hud", "sound", "steering", "updatedAt", "version" }, kept.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("eyes", true, 0.25, true, false), (kept.GetProperty("faceMode").GetString(), kept.GetProperty("sound").GetProperty("muted").GetBoolean(),
            kept.GetProperty("sound").GetProperty("volume").GetDouble(), kept.GetProperty("hud").GetProperty("details").GetBoolean(), kept.GetProperty("hud").GetProperty("minimap").GetBoolean()));
    }

    [Theory]
    [InlineData("eyes", "eyes")]
    [InlineData("head", "head")]
    public void SteeringWithTheFace_SaysWhichMode(string steering, string mode)
    {
        var document = ControlPreferenceRules.Check(Json(Doc(steering, extra: $$""","faceMode":"{{(mode == "eyes" ? "head" : "eyes")}}" """)), _time.GetUtcNow())!;

        Assert.Equal(mode, document.FaceMode);
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("\"text\"")]
    [InlineData("""{"version":2,"updatedAt":1,"steering":"keyboard"}""")]
    [InlineData("""{"version":1,"updatedAt":-5,"steering":"keyboard"}""")]
    [InlineData("""{"version":1,"updatedAt":"now","steering":"keyboard"}""")]
    [InlineData("""{"version":1,"updatedAt":1}""")]
    [InlineData("""{"version":1,"updatedAt":1,"steering":"telepathy"}""")]
    [InlineData("""{"version":1,"updatedAt":1,"steering":7}""")]
    [InlineData("""{"version":1,"updatedAt":1,"steering":"keyboard","faceMode":"nose"}""")]
    [InlineData("""{"version":1,"updatedAt":1,"steering":"keyboard","sound":{"volume":1.5}}""")]
    [InlineData("""{"version":1,"updatedAt":1,"steering":"keyboard","sound":{"volume":-0.1}}""")]
    [InlineData("""{"version":1,"updatedAt":1,"steering":"keyboard","sound":{"muted":"yes"}}""")]
    [InlineData("""{"version":1,"updatedAt":1,"steering":"keyboard","sound":5}""")]
    [InlineData("""{"version":1,"updatedAt":1,"steering":"keyboard","hud":{"details":1}}""")]
    public void ADocument_ThatIsNotValid_IsRefused(string text)
    {
        Assert.Null(ControlPreferenceRules.Check(Json(text), _time.GetUtcNow()));
    }

    [Fact]
    public void ATimeFarInTheFuture_IsCutBack_SoAWrongClockCannotWinEveryConflict()
    {
        var document = ControlPreferenceRules.Check(Json(Doc(at: Now + (long)TimeSpan.FromDays(3000).TotalMilliseconds)), _time.GetUtcNow())!;

        Assert.Equal(Now + (long)ControlPreferenceRules.MaxClockAhead.TotalMilliseconds, document.UpdatedAt);
    }

    // The store and the service

    [Fact]
    public void TheNewerDocumentIsKept_AndATieTakesTheNewOne()
    {
        var store = new MemoryControlPreferenceStore();
        var account = Guid.NewGuid();
        Document(store, account, "mouse", 200);

        var older = Document(store, account, "eyes", 100);
        var same = Document(store, account, "head", 200);

        Assert.Equal(("mouse", 200L), (older.Steering, older.UpdatedAt));
        Assert.Equal(("head", 200L), (same.Steering, same.UpdatedAt));
        Assert.Equal("head", store.Get(account)!.Steering);
    }

    private static ControlPreferencesDocument Document(IControlPreferenceStore store, Guid account, string steering, long at)
        => store.Save(account, new ControlPreferencesDocument { UpdatedAt = at, Steering = steering });

    [Fact]
    public void ADocumentTooBig_IsRefused_AndNothingIsKept()
    {
        var service = Service();
        var account = Guid.NewGuid();
        var big = Json(Doc(extra: $$""","padding":"{{new string('x', ControlPreferenceRules.MaxBytes)}}" """));

        var result = service.Save(account, big);

        Assert.Equal(ControlPreferenceErrors.TooLarge, result.Error);
        Assert.Null(service.Read(account));
    }

    [Fact]
    public void WithoutTheTable_ReadingFindsNothing_AndSavingSaysUnavailable_NeverThrowing()
    {
        var service = Service(new BrokenStore());
        var account = Guid.NewGuid();

        Assert.Null(service.Read(account));
        Assert.Equal(ControlPreferenceErrors.Unavailable, service.Save(account, Json(Doc())).Error);
        Assert.Null(service.Summary());
    }

    // The database

    [Fact]
    public void TheDatabaseStore_KeepsTheDocument_TheNewerWins_AndCopiesTheSteering()
    {
        var store = new EfControlPreferenceStore(_database.Factory);
        var account = Guid.NewGuid();
        Document(store, account, "eyes", 100);

        var older = Document(store, account, "mouse", 50);
        var newer = Document(store, account, "head", 300);

        Assert.Equal("eyes", older.Steering);
        Assert.Equal(("head", 300L), (newer.Steering, newer.UpdatedAt));
        Assert.Equal("head", store.Get(account)!.Steering);
        Assert.Equal([(account, "head")], store.Steerings());
        Assert.Null(store.Get(Guid.NewGuid()));
    }

    [Fact]
    public void WhenTheDatabaseHasNoTable_ThePlayerSeesNoError_AndEveryEndpointKeepsAnswering()
    {
        using (var context = _database.Factory.CreateDbContext()) context.Database.ExecuteSqlRaw("DROP TABLE account_preferences");
        var service = Service(new EfControlPreferenceStore(_database.Factory));
        var registration = Register();

        var mine = Controller(service, registration.Token).Mine();
        var saved = Controller(service, registration.Token).Save(Json(Doc("eyes")));

        Assert.IsType<NoContentResult>(mine);
        Assert.Equal((StatusCodes.Status503ServiceUnavailable, ControlPreferenceErrors.Unavailable), (Read(saved).Status, Read(saved).Body.GetProperty("error").GetString()));
        Assert.Null(service.Summary());
    }

    // The endpoints

    [Fact]
    public void Mine_NeedsASignedInPlayer()
    {
        var service = Service();

        Assert.Equal(StatusCodes.Status401Unauthorized, Read(Controller(service, null).Mine()).Status);
        Assert.Equal(StatusCodes.Status401Unauthorized, Read(Controller(service, "not-a-token").Mine()).Status);
        Assert.Equal(StatusCodes.Status401Unauthorized, Read(Controller(service, null).Save(Json(Doc()))).Status);
    }

    [Fact]
    public void Mine_IsNothingUntilSaved_ThenTheDocumentSaved()
    {
        var service = Service();
        var registration = Register();
        Assert.IsType<NoContentResult>(Controller(service, registration.Token).Mine());

        var saved = Read(Controller(service, registration.Token).Save(Json(Doc("head", extra: ""","sound":{"muted":true,"volume":0.2}"""))));
        var again = Read(Controller(service, registration.Token).Mine());

        Assert.Equal(StatusCodes.Status200OK, saved.Status);
        Assert.Equal("head", again.Body.GetProperty("steering").GetString());
        Assert.Equal("head", again.Body.GetProperty("faceMode").GetString());
        Assert.True(again.Body.GetProperty("sound").GetProperty("muted").GetBoolean());
        Assert.Equal(Now, again.Body.GetProperty("updatedAt").GetInt64());
    }

    [Fact]
    public void Save_ADocumentNotValid_Is400_AndOneTooBigIs413()
    {
        var service = Service();
        var token = Register().Token;

        var invalid = Read(Controller(service, token).Save(Json("""{"version":1,"updatedAt":1,"steering":"telepathy"}""")));
        var tooBig = Read(Controller(service, token).Save(Json(Doc(extra: $$""","padding":"{{new string('x', 3000)}}" """))));

        Assert.Equal((StatusCodes.Status400BadRequest, ControlPreferenceErrors.Invalid), (invalid.Status, invalid.Body.GetProperty("error").GetString()));
        Assert.Equal((StatusCodes.Status413PayloadTooLarge, ControlPreferenceErrors.TooLarge), (tooBig.Status, tooBig.Body.GetProperty("error").GetString()));
    }

    [Fact]
    public void Save_AnOlderDocument_AnswersWhatIsKept_SoThePlayersOtherDeviceWins()
    {
        var service = Service();
        var token = Register().Token;
        Controller(service, token).Save(Json(Doc("mouse", Now)));

        var answer = Read(Controller(service, token).Save(Json(Doc("eyes", Now - 60_000))));

        Assert.Equal("mouse", answer.Body.GetProperty("steering").GetString());
    }

    [Fact]
    public void Preferences_BelongToTheirAccount_AndNobodyElseSeesThem()
    {
        var service = Service();
        var first = Register("Vini", 1);
        var second = Register("Dani", 2);
        Controller(service, first.Token).Save(Json(Doc("eyes")));

        Assert.IsType<NoContentResult>(Controller(service, second.Token).Mine());
        Assert.Equal("eyes", Read(Controller(service, first.Token).Mine()).Body.GetProperty("steering").GetString());
    }

    [Fact]
    public void TheAnswer_HasNoCameraNoCalibrationAndNoAccountId()
    {
        var service = Service();
        var registration = Register();
        Controller(service, registration.Token).Save(Json(Doc("eyes", extra: ""","cameraId":"cam-1","calibration":{"a":1}""")));

        var text = Read(Controller(service, registration.Token).Mine()).Body.GetRawText().ToLowerInvariant();

        Assert.DoesNotContain("camera", text);
        Assert.DoesNotContain("calibration", text);
        Assert.DoesNotContain(registration.Account.Id.ToString(), text);
    }

    // The summary

    private void People(IControlPreferenceStore store, string steering, int count, bool bot = false)
    {
        for (var index = 0; index < count; index++)
        {
            var account = new Account(Guid.NewGuid(), $"{(bot ? "bot" : "p")}-{steering}-{index}", index + 100, Account.NoPhrase, _time.GetUtcNow(), [], null, IsBot: bot, BotRetiredAt: bot ? _time.GetUtcNow() : null);
            Assert.True(_accountStore.TryAdd(account));
            Document(store, account.Id, steering, 1);
        }
    }

    [Fact]
    public void TheSummary_CountsEachWay_AndNeverTellsAGroupSmallerThanFive()
    {
        var store = new MemoryControlPreferenceStore();
        People(store, "keyboard", 12);
        People(store, "mouse", 4);
        People(store, "eyes", 5);

        var counts = Service(store).Summary()!.Counts;

        Assert.Equal(12, counts["keyboard"]);
        Assert.Null(counts["mouse"]);
        Assert.Equal(0, counts["head"]);
        Assert.Equal(5, counts["eyes"]);
    }

    [Fact]
    public void TheSummary_NeverCountsBots_SoTheirNumberCannotBeWorkedOut()
    {
        var store = new MemoryControlPreferenceStore();
        People(store, "keyboard", 6);
        var before = Service(store).Summary()!.Counts.ToDictionary(pair => pair.Key, pair => pair.Value);

        People(store, "keyboard", 40, bot: true);
        People(store, "head", 3, bot: true);

        Assert.Equal(before, Service(store).Summary()!.Counts.ToDictionary(pair => pair.Key, pair => pair.Value));
        Assert.Equal(0, Service(store).Summary()!.Counts["head"]);
    }
}
