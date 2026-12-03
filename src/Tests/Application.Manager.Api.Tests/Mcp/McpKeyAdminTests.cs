using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Tests.Persistence;
using Library.Commons.Api.Entities.Configurations;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// The MCP keys made on the admin page (docs/MCP.md): made once and shown once, kept as a hash, limited, revoked at once here and within <see cref="McpKeys.MaxAge"/>
/// on another instance, expired by the clock, and nothing of it breaks the keys of the settings when the table or the database is not there.
/// </summary>
public sealed class McpKeyAdminTests : IDisposable
{
    // Test values only: made up for these tests, never a real key.
    private const string SettingsAdminKey = "settings-admin-key-for-tests-0123456789abcdef";
    private const string SiteAdminKey = "site-admin-key-for-tests-0123456789abcdefghij";

    private readonly PersistenceTestHost _database = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly LogCapture _logs = new();

    public void Dispose() => _database.Dispose();

    private sealed record Instance(McpKeys Keys, McpKeyAdmin Admin, McpChangeLog History, McpKeyStore Store);

    private static McpKeyRing Ring(bool withSettingsKey = true)
        => McpKeyRing.Load(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [McpKeyRing.AdminKeysKey + ":0"] = withSettingsKey ? SettingsAdminKey : null,
            ["AuthConfiguration:AdminApiKeys:0"] = SiteAdminKey,
        }).Build()).Ring;

    /// <summary>One manager instance over the database (several share it, as the replicas do).</summary>
    private Instance Start(IDbContextFactory<SnakeDbContext>? factory = null, bool noDatabase = false, bool withSettingsKey = true, Func<McpLevel, McpNewKey>? generate = null)
    {
        var loggers = new LoggerFactory([_logs]);
        var store = new McpKeyStore(noDatabase ? null : factory ?? _database.Factory, loggers.CreateLogger<McpKeyStore>());
        var keys = new McpKeys(Ring(withSettingsKey), store, _time);
        var history = new McpChangeLog(noDatabase ? null : factory ?? _database.Factory, _time, loggers.CreateLogger<McpChangeLog>());
        var admin = new McpKeyAdmin(store, keys, history, Options.Create(new AuthConfiguration { AdminApiKeys = [SiteAdminKey] }), _time, loggers.CreateLogger<McpKeyAdmin>(), generate);
        return new Instance(keys, admin, history, store);
    }

    private static string Made(McpKeyResult result)
    {
        Assert.Equal(McpKeyOutcome.Done, result.Outcome);
        return result.Key!;
    }

    // Made, and working at once

    [Fact]
    public void AMadeKey_WorksAtOnce_WithItsLevelAndLabel_AndTheSettingsKeyStillWorks()
    {
        var one = Start();

        var key = Made(one.Admin.Create("Claude laptop", "admin", "never"));

        var access = one.Keys.Match(key);
        Assert.Equal(McpLevel.Admin, access?.Level);
        Assert.Equal("Claude laptop", access?.KeyId);
        Assert.Equal(McpLevel.Admin, one.Keys.Match(SettingsAdminKey)?.Level);
        Assert.Null(one.Keys.Match(key + "x"));
        Assert.Null(one.Keys.Match(key[..^1]));
        Assert.Null(one.Keys.Match(SiteAdminKey));
    }

    [Fact]
    public void TheKeyIsGivenOnce_AndOnlyItsHashAndPrefixAreKept()
    {
        var one = Start();

        var result = one.Admin.Create("Reader", "read", "30d", byOwner: true);
        var key = Made(result);

        using var context = _database.Factory.CreateDbContext();
        var row = Assert.Single(context.McpKeys);
        Assert.Equal(McpKeyFormat.HashOf(key), row.Hash);
        Assert.Equal(key[..row.Prefix.Length], row.Prefix);
        Assert.Equal("snk_read_".Length + 6, row.Prefix.Length);
        var everything = JsonSerializer.Serialize(row) + JsonSerializer.Serialize(one.Admin.List()) + JsonSerializer.Serialize(result.Listing);
        Assert.DoesNotContain(key, everything);
        Assert.Equal(("read", "owner", _time.GetUtcNow()), (row.Level, row.CreatedBy, row.CreatedAt));
        Assert.Equal(_time.GetUtcNow().AddDays(30), row.ExpiresAt);
        Assert.Null(row.RevokedAt);
    }

    [Fact]
    public void TheTableHoldsNoKeyColumn_OnlyTheHashAndThePrefix()
    {
        using var context = _database.Factory.CreateDbContext();

        var columns = context.Model.FindEntityType(typeof(McpKeyRow))!.GetProperties().Select(property => property.GetColumnName()).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(["created_at", "created_by", "expires_at", "hash", "id", "label", "last_used_at", "level", "prefix", "revoked_at", "speaks_for_owner"], columns);
        Assert.Equal("mcp_keys", context.Model.FindEntityType(typeof(McpKeyRow))!.GetTableName());
    }

    // Revoked and expired

    [Fact]
    public void ARevokedKey_StopsAtOnceOnTheInstanceThatRevokedIt()
    {
        var one = Start();
        var key = Made(one.Admin.Create("Temp", "admin", "never"));
        Assert.NotNull(one.Keys.Match(key));

        var revoked = one.Admin.Revoke(Guid.Parse(one.Admin.List().Keys.Single(listing => listing.Label == "Temp").Id!));

        Assert.Equal(McpKeyOutcome.Done, revoked.Outcome);
        Assert.Null(one.Keys.Match(key));
        Assert.Equal("revoked", one.Admin.List().Keys.Single(listing => listing.Label == "Temp").State);
    }

    [Fact]
    public void ARevokedKey_StopsOnAnotherInstance_WithinTheMaxAge()
    {
        var one = Start();
        var other = Start();
        var key = Made(one.Admin.Create("Shared", "read", "never"));
        Assert.NotNull(other.Keys.Match(key)); // the other instance reads it now and keeps it for MaxAge

        one.Admin.Revoke(Guid.Parse(one.Admin.List().Keys.Single(listing => listing.Label == "Shared").Id!));

        _time.Advance(McpKeys.MaxAge - TimeSpan.FromMilliseconds(1));
        Assert.NotNull(other.Keys.Match(key)); // the worst case: still in its memory
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(other.Keys.Match(key));
        Assert.Equal(TimeSpan.FromSeconds(5), McpKeys.MaxAge);
    }

    [Fact]
    public void AKeyMadeOnAnotherInstance_WorksHereWithinTheMaxAge()
    {
        var one = Start(withSettingsKey: false);
        var other = Start(withSettingsKey: false);
        Assert.False(other.Keys.IsOn);

        var key = Made(one.Admin.Create("New", "read", "never"));

        Assert.True(one.Keys.IsOn);
        _time.Advance(McpKeys.MaxAge);
        Assert.True(other.Keys.IsOn);
        Assert.NotNull(other.Keys.Match(key));
    }

    [Fact]
    public void AnExpiredKey_StopsAtItsExpiry_WithoutWaitingForARead()
    {
        var one = Start();
        var key = Made(one.Admin.Create("Month", "admin", "30d"));
        Assert.NotNull(one.Keys.Match(key));

        _time.Advance(TimeSpan.FromDays(30) - TimeSpan.FromSeconds(1));
        Assert.NotNull(one.Keys.Match(key));
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Null(one.Keys.Match(key));
        Assert.Equal("expired", one.Admin.List().Keys.Single(listing => listing.Label == "Month").State);
    }

    [Theory]
    [InlineData("never", null)]
    [InlineData("30d", 30)]
    [InlineData("90d", 90)]
    [InlineData("1y", 365)]
    public void TheExpiry_IsOneOfAShortList(string expiry, int? days)
    {
        var one = Start();

        var result = one.Admin.Create("K " + expiry, "read", expiry);

        Assert.Equal(McpKeyOutcome.Done, result.Outcome);
        Assert.Equal(days is { } d ? _time.GetUtcNow().AddDays(d) : (DateTimeOffset?)null, result.Listing!.ExpiresAt);
    }

    [Theory]
    [InlineData("7d")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("forever")]
    public void AnyOtherExpiry_IsRefused(string? expiry)
        => Assert.Equal(McpKeyOutcome.InvalidExpiry, Start().Admin.Create("Label", "read", expiry).Outcome);

    [Theory]
    [InlineData("owner")]
    [InlineData("write")]
    [InlineData("")]
    [InlineData(null)]
    public void AnyOtherLevel_IsRefused(string? level)
        => Assert.Equal(McpKeyOutcome.InvalidLevel, Start().Admin.Create("Label", level, "never").Outcome);

    [Fact]
    public void RevokingTwice_SaysItIsAlreadyRevoked_AndAnUnknownIdIsNotFound()
    {
        var one = Start();
        Made(one.Admin.Create("Once", "read", "never"));
        var id = Guid.Parse(one.Admin.List().Keys.Single(listing => listing.Label == "Once").Id!);
        one.Admin.Revoke(id);

        Assert.Equal(McpKeyOutcome.AlreadyRevoked, one.Admin.Revoke(id).Outcome);
        Assert.Equal(McpKeyOutcome.NotFound, one.Admin.Revoke(Guid.NewGuid()).Outcome);
    }

    // Last used

    [Fact]
    public void LastUsed_IsWrittenAtMostOnceAMinute()
    {
        var one = Start();
        var key = Made(one.Admin.Create("Busy", "read", "never"));
        DateTimeOffset? LastUsed()
        {
            using var context = _database.Factory.CreateDbContext();
            return context.McpKeys.AsNoTracking().Single().LastUsedAt;
        }

        one.Keys.Match(key);
        var first = _time.GetUtcNow();
        Assert.Equal(first, LastUsed());
        _time.Advance(TimeSpan.FromSeconds(59));
        one.Keys.Match(key);
        Assert.Equal(first, LastUsed());
        _time.Advance(TimeSpan.FromSeconds(1));
        one.Keys.Match(key);
        Assert.Equal(_time.GetUtcNow(), LastUsed());
    }

    // Limits and labels

    [Fact]
    public void AtMost20KeysWork_TheNextIsRefused_UntilOneIsRevoked()
    {
        var one = Start();
        for (var i = 1; i <= McpKeyAdmin.MaxActive; i++) Made(one.Admin.Create($"Key {i}", "read", "never"));

        Assert.Equal(McpKeyOutcome.TooManyKeys, one.Admin.Create("One more", "read", "never").Outcome);

        one.Admin.Revoke(Guid.Parse(one.Admin.List().Keys.First(listing => listing.Label == "Key 1").Id!));
        Assert.Equal(McpKeyOutcome.Done, one.Admin.Create("One more", "read", "never").Outcome);
        Assert.Equal(20, McpKeyAdmin.MaxActive);
    }

    [Fact]
    public void AnExpiredKey_DoesNotCountTowardsTheLimit()
    {
        var one = Start();
        for (var i = 1; i <= McpKeyAdmin.MaxActive; i++) Made(one.Admin.Create($"Key {i}", "read", "30d"));
        _time.Advance(TimeSpan.FromDays(31));

        Assert.Equal(McpKeyOutcome.Done, one.Admin.Create("After", "read", "never").Outcome);
    }

    [Fact]
    public void TheLabel_IsUniqueAmongWorkingKeys_WhateverTheCase_AndFreeAgainOnceRevoked()
    {
        var one = Start();
        Made(one.Admin.Create("Laptop", "read", "never"));

        Assert.Equal(McpKeyOutcome.LabelTaken, one.Admin.Create("laptop", "admin", "never").Outcome);

        one.Admin.Revoke(Guid.Parse(one.Admin.List().Keys.Single(listing => listing.Label == "Laptop").Id!));
        Assert.Equal(McpKeyOutcome.Done, one.Admin.Create("Laptop", "admin", "never").Outcome);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("tab\there")]
    [InlineData("new\nline")]
    [InlineData("zero​width")]
    [InlineData("123456789012345678901234567890123")]
    [InlineData("admin-1")]
    [InlineData("READ-2")]
    [InlineData("owner")]
    public void ALabelThatIsNotPlainShortText_OrLooksLikeAnotherKey_IsRefused(string? label)
        => Assert.Equal(McpKeyOutcome.InvalidLabel, Start().Admin.Create(label, "read", "never").Outcome);

    [Fact]
    public void ALabel_IsTrimmed_AndItsSpacesMadeOne()
    {
        var result = Start().Admin.Create("  Claude   on the  laptop ", "read", "never");

        Assert.Equal("Claude on the laptop", result.Listing!.Label);
        Assert.Equal("João's Claude (casa) #2", McpKeyAdmin.CleanLabel("João's Claude (casa) #2"));
    }

    [Fact]
    public void AKeyEqualToASettingsKeyOrTheSiteAdminKey_IsRefused_AndNothingIsKept()
    {
        foreach (var clash in new[] { SettingsAdminKey, SiteAdminKey })
        {
            var one = Start(generate: _ => new McpNewKey(clash, McpKeyFormat.HashOf(clash), clash[..10]));

            Assert.Equal(McpKeyOutcome.Clash, one.Admin.Create("Clash", "admin", "never").Outcome);
        }
        using var context = _database.Factory.CreateDbContext();
        Assert.Empty(context.McpKeys);
    }

    // The history

    [Fact]
    public void MakingAndRevoking_AreInTheHistory_WithWhoTheLabelTheLevelAndThePrefix_NeverTheKeyOrItsHash()
    {
        var one = Start();
        var key = Made(one.Admin.Create("Claude laptop", "admin", "never", byOwner: true));
        var id = Guid.Parse(one.Admin.List().Keys.Single(listing => listing.Label == "Claude laptop").Id!);
        one.Admin.Revoke(id);

        var page = one.History.Page(0, 10);

        Assert.Equal(2, page.Total);
        var revoked = page.Items[0];
        var made = page.Items[1];
        Assert.Equal(("owner", "owner", McpKeyAdmin.CreateTool, "applied"), (made.KeyLevel, made.KeyLabel, made.Tool, made.Outcome));
        Assert.Equal(McpKeyAdmin.RevokeTool, revoked.Tool);
        Assert.Contains("admin key 'Claude laptop'", made.Summary);
        Assert.Contains(key[..16], made.Summary);
        var text = JsonSerializer.Serialize(page);
        var hash = McpKeyFormat.HashOf(key);
        Assert.DoesNotContain(key, text);
        Assert.DoesNotContain(key[..17], text); // nothing past the list prefix
        Assert.DoesNotContain(hash, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(key))), text);
        Assert.DoesNotContain(_logs.Lines, line => line.Contains(key) || line.Contains(hash, StringComparison.OrdinalIgnoreCase));
    }

    // The list

    [Fact]
    public void TheList_HasTheSettingsKeys_AsFromTheSettings_NotRevocable_AndTheStoredOnes()
    {
        var one = Start();
        Made(one.Admin.Create("Stored", "read", "90d", byOwner: true));

        var list = one.Admin.List();

        Assert.True(list.Available);
        Assert.Null(list.Note);
        var settings = list.Keys.Single(listing => listing.Source == "settings");
        Assert.Equal(("admin-1", "admin", "active"), (settings.Label, settings.Level, settings.State));
        Assert.Null(settings.Id);
        Assert.Null(settings.Prefix);
        Assert.Null(settings.CreatedAt);
        var stored = list.Keys.Single(listing => listing.Source == "page");
        Assert.Equal(("Stored", "read", "active", "owner"), (stored.Label, stored.Level, stored.State, stored.CreatedBy));
        Assert.NotNull(stored.Id);
        Assert.StartsWith("snk_read_", stored.Prefix);
    }

    // Without the table, or without a database

    [Fact]
    public void WithoutTheTable_TheSettingsKeysWorkAsBefore_NothingCanBeMade_AndTheListSaysWhy()
    {
        using var empty = new EmptyDatabase();
        var one = Start(factory: empty.Factory);

        Assert.True(one.Keys.IsOn);
        Assert.Equal(McpLevel.Admin, one.Keys.Match(SettingsAdminKey)?.Level);
        Assert.Null(one.Keys.Match("snk_admin_anything-0123456789abcdefghijklmnopqrstuv"));
        var made = one.Admin.Create("Too soon", "admin", "never");
        Assert.Equal(McpKeyOutcome.Unavailable, made.Outcome);
        Assert.Contains("McpKeys migration", made.Reason);
        var list = one.Admin.List();
        Assert.False(list.Available);
        Assert.Contains("McpKeys migration", list.Note);
        Assert.Equal(["admin-1"], list.Keys.Select(listing => listing.Label));
        Assert.Equal(McpKeyStoreState.NoTable, one.Keys.StoreState);
    }

    [Fact]
    public void WithoutTheTableAndWithoutASettingsKey_TheServerIsOff()
    {
        using var empty = new EmptyDatabase();

        Assert.False(Start(factory: empty.Factory, withSettingsKey: false).Keys.IsOn);
    }

    [Fact]
    public void WithoutTheTable_TheLogSaysItOnce_NotOnEveryRequest()
    {
        using var empty = new EmptyDatabase();
        var one = Start(factory: empty.Factory);

        for (var i = 0; i < 5; i++)
        {
            one.Keys.Match(SettingsAdminKey);
            _time.Advance(McpKeys.RetryAfterFailure);
        }

        Assert.Single(_logs.Lines, line => line.Contains("cannot be read"));
    }

    [Fact]
    public void WhenTheTableAppears_KeysCanBeMade()
    {
        using var empty = new EmptyDatabase();
        var one = Start(factory: empty.Factory);
        Assert.Equal(McpKeyOutcome.Unavailable, one.Admin.Create("Early", "read", "never").Outcome);

        empty.CreateTables();
        _time.Advance(McpKeys.RetryAfterFailure);

        var key = Made(one.Admin.Create("Early", "read", "never"));
        Assert.NotNull(one.Keys.Match(key));
    }

    [Fact]
    public void WithoutADatabase_TheSettingsKeysWorkAsBefore_AndNothingCanBeMade()
    {
        var one = Start(noDatabase: true);

        Assert.Equal(McpLevel.Admin, one.Keys.Match(SettingsAdminKey)?.Level);
        var made = one.Admin.Create("No db", "admin", "never");
        Assert.Equal(McpKeyOutcome.Unavailable, made.Outcome);
        Assert.Contains("No database", made.Reason);
        Assert.Contains("No database", one.Admin.List().Note);
        Assert.Equal(McpKeyStoreState.NoDatabase, one.Keys.StoreState);
    }

    // Confirm tokens

    [Fact]
    public void TwoStoredKeysWithTheSameLabelOverTime_HaveDifferentIdentities_SoAConfirmTokenIsBoundToOne()
    {
        var one = Start();
        var first = Made(one.Admin.Create("Same", "admin", "never"));
        var firstIdentity = one.Keys.Match(first)!.Identity;
        one.Admin.Revoke(Guid.Parse(one.Admin.List().Keys.Single(listing => listing.Label == "Same").Id!));
        var second = Made(one.Admin.Create("Same", "admin", "never"));

        var secondAccess = one.Keys.Match(second)!;

        Assert.Equal("Same", secondAccess.KeyId);
        Assert.NotEqual(firstIdentity, secondAccess.Identity);
        Assert.Equal("admin-1", one.Keys.Match(SettingsAdminKey)!.Identity);
    }

    /// <summary>A database without tables, like one the McpKeys migration was not applied to.</summary>
    private sealed class EmptyDatabase : IDisposable
    {
        private readonly SqliteConnection _keeper;
        private readonly DbContextOptions<SnakeDbContext> _options;

        public EmptyDatabase()
        {
            var connectionString = $"Data Source=file:empty-keys-{Guid.NewGuid():N}?mode=memory&cache=shared";
            _keeper = new SqliteConnection(connectionString);
            _keeper.Open();
            _options = new DbContextOptionsBuilder<SnakeDbContext>().UseSqlite(connectionString).Options;
        }

        public IDbContextFactory<SnakeDbContext> Factory => new OptionsFactory(_options);

        public void CreateTables()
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
