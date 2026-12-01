using Application.Manager.Api.Mcp;
using Application.Manager.Api.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Persistence;

/// <summary>The stored history of MCP changes (<c>mcp_changes</c>): what is kept, how much, and what happens without a database or without the table.</summary>
public sealed class McpChangeLogTests : IDisposable
{
    private static readonly McpAccess Admin = new(McpLevel.Admin, "admin-1");

    private readonly PersistenceTestHost _host = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly Tests.Mcp.LogCapture _logs = new();

    public void Dispose() => _host.Dispose();

    private ILogger<McpChangeLog> Logger() => new LoggerFactory([_logs]).CreateLogger<McpChangeLog>();

    private McpChangeLog Log(IDbContextFactory<SnakeDbContext>? factory = null) => new(factory ?? _host.Factory, _time, Logger());

    [Fact]
    public void AChange_IsKept_WithWhenKeyToolSummaryOutcomeAndRevisions()
    {
        Log().Record(Admin, "change_zone", ["World event 'zone': damageMass from 4 to 6.", "Second line."], applied: true, null, "rev-1", "rev-2");

        var page = Log().Page(0, 10);

        Assert.True(page.Stored);
        Assert.Equal(1, page.Total);
        var entry = Assert.Single(page.Items);
        Assert.Equal(_time.GetUtcNow(), entry.At);
        Assert.Equal("admin", entry.KeyLevel);
        Assert.Equal("admin-1", entry.KeyLabel);
        Assert.Equal("change_zone", entry.Tool);
        Assert.Equal("World event 'zone': damageMass from 4 to 6.\nSecond line.", entry.Summary);
        Assert.Equal("applied", entry.Outcome);
        Assert.Null(entry.Reason);
        Assert.Equal(("rev-1", "rev-2"), (entry.RevisionBefore, entry.RevisionAfter));
    }

    [Fact]
    public void ARefusedChange_KeepsItsReasonInPlainWords()
    {
        Log().Record(Admin, "change_zone", ["x"], applied: false, "The change was refused: nope. Nothing was changed.", "rev-1", null);

        var entry = Assert.Single(Log().Page(0, 10).Items);

        Assert.Equal("refused", entry.Outcome);
        Assert.Equal("The change was refused: nope. Nothing was changed.", entry.Reason);
        Assert.Null(entry.RevisionAfter);
    }

    [Fact]
    public void ThePage_IsNewestFirst_Paged_AndATakeOverTheLimitIsCut()
    {
        for (var i = 1; i <= 5; i++) Log().Record(Admin, "change_zone", [$"change {i}"], true, null, null, null);

        Assert.Equal(["change 5", "change 4"], Log().Page(0, 2).Items.Select(entry => entry.Summary));
        Assert.Equal(["change 3", "change 2"], Log().Page(2, 2).Items.Select(entry => entry.Summary));
        Assert.Equal(5, Log().Page(0, 2).Total);
        Assert.Equal(McpChangeLog.MaxPage, Log().Page(0, 5000).Take);
        Assert.Equal(1, Log().Page(-3, 0).Take);
        Assert.Equal(0, Log().Page(-3, 0).Skip);
    }

    [Fact]
    public void OnlyTheNewest2000AreKept_TrimmedOnInsert()
    {
        var log = Log();
        for (var i = 1; i <= McpChangeLog.MaxRows + 5; i++) log.Record(Admin, "change_zone", [$"change {i}"], true, null, null, null);

        var page = log.Page(0, 100);
        using var context = _host.Factory.CreateDbContext();

        Assert.Equal(McpChangeLog.MaxRows, page.Total);
        Assert.Equal($"change {McpChangeLog.MaxRows + 5}", page.Items[0].Summary);
        Assert.Equal("change 6", context.McpChanges.OrderBy(row => row.Id).First().Summary);
    }

    [Fact]
    public void LongTexts_AreCut()
    {
        Log().Record(Admin, new string('t', 200), [new string('s', 5000)], applied: false, new string('r', 5000), new string('v', 200), null);

        var entry = Assert.Single(Log().Page(0, 1).Items);

        Assert.Equal(64, entry.Tool.Length);
        Assert.Equal(McpChangeLog.MaxSummary, entry.Summary.Length);
        Assert.Equal(McpChangeLog.MaxReason, entry.Reason!.Length);
        Assert.Equal(64, entry.RevisionBefore!.Length);
    }

    [Fact]
    public void ARowHoldsNoKey_OnlyTheLabelOfOne()
    {
        Log().Record(Admin, "change_zone", ["x"], true, null, null, null);
        using var context = _host.Factory.CreateDbContext();

        var columns = context.Model.FindEntityType(typeof(McpChangeRow))!.GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(["At", "Id", "KeyLabel", "KeyLevel", "Outcome", "Reason", "RevisionAfter", "RevisionBefore", "Summary", "Tool"], columns);
    }

    [Fact]
    public void WithoutTheTable_RecordingFailsQuietly_WithOneWarning_AndReadingSaysWhy()
    {
        using var empty = new EmptyDatabase();
        var log = Log(empty.Factory);

        log.Record(Admin, "change_zone", ["x"], true, null, null, null);
        log.Record(Admin, "change_zone", ["y"], true, null, null, null);
        var page = log.Page(0, 10);

        Assert.Single(_logs.Lines, line => line.Contains("was not recorded in its history"));
        Assert.False(page.Stored);
        Assert.Empty(page.Items);
        Assert.Contains("McpChanges migration", page.Note);
    }

    [Fact]
    public void WithoutADatabase_RecordingFailsQuietly_WithOneWarning_AndReadingSaysWhy()
    {
        var log = new McpChangeLog(null, _time, Logger());

        log.Record(Admin, "change_zone", ["x"], true, null, null, null);
        log.Record(Admin, "change_zone", ["y"], true, null, null, null);
        var page = log.Page(0, 10);

        Assert.Single(_logs.Lines, line => line.Contains("was not recorded in its history"));
        Assert.False(page.Stored);
        Assert.Contains("No database", page.Note);
    }

    [Fact]
    public void AfterTheTableAppears_RecordingWorksAgain_AndWarnsAgainIfItFailsAgain()
    {
        using var empty = new EmptyDatabase();
        var log = Log(empty.Factory);
        log.Record(Admin, "change_zone", ["x"], true, null, null, null);
        empty.CreateTable();

        log.Record(Admin, "change_zone", ["y"], true, null, null, null);

        Assert.Equal(1, log.Page(0, 10).Total);
        Assert.Single(_logs.Lines, line => line.Contains("was not recorded in its history"));
    }

    /// <summary>A database that has no tables, like one the McpChanges migration was not applied to.</summary>
    private sealed class EmptyDatabase : IDisposable
    {
        private readonly SqliteConnection _keeper;
        private readonly DbContextOptions<SnakeDbContext> _options;

        public EmptyDatabase()
        {
            var connectionString = $"Data Source=file:empty-{Guid.NewGuid():N}?mode=memory&cache=shared";
            _keeper = new SqliteConnection(connectionString);
            _keeper.Open();
            _options = new DbContextOptionsBuilder<SnakeDbContext>().UseSqlite(connectionString).Options;
        }

        public IDbContextFactory<SnakeDbContext> Factory => new OptionsFactory(_options);

        public void CreateTable()
        {
            using var context = new SnakeDbContext(_options);
            context.Database.EnsureCreated();
        }

        public void Dispose() => _keeper.Dispose();

        private sealed class OptionsFactory(DbContextOptions<SnakeDbContext> options) : IDbContextFactory<SnakeDbContext>
        {
            public SnakeDbContext CreateDbContext() => new(options);
        }
    }
}
