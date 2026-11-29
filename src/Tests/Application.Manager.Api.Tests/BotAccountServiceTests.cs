using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Tests.Persistence;
using Library.Commons.Api.Attributes.Filters;
using Microsoft.Extensions.Time.Testing;
using System.Reflection;

namespace Application.Manager.Api.Tests;

/// <summary>What bot accounts must be on both account stores.</summary>
public abstract class BotAccountTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));

    protected abstract IAccountStore Store();

    private BotAccountService Service(Func<int, int>? random = null) => new(Store(), _time, random);

    [Fact]
    public void Ensure_MakesAnAccountPerName_MarkedAsBot_ThatNobodyCanSignInTo()
    {
        var accounts = Service().Ensure(["luca_07", "Mari"]).Accounts;

        Assert.Equal(2, accounts.Count);
        var luca = Store().Find(accounts["luca_07"])!;
        Assert.True(luca.IsBot);
        Assert.Equal(("luca_07", Account.NoPhrase), (luca.Username, luca.PhraseHash));
        Assert.Empty(luca.Devices);
        Assert.Empty(luca.Logins);
    }

    [Fact]
    public void Ensure_AskedAgain_GivesTheSameAccounts_WhateverTheCase()
    {
        var first = Service().Ensure(["luca_07", "Mari"]).Accounts;

        var again = Service().Ensure(["LUCA_07", "mari", "Kaito"]).Accounts;

        Assert.Equal(first["luca_07"], again["luca_07"]);
        Assert.Equal(first["Mari"], again["Mari"]);
        Assert.Equal(3, Store().Bots().Count);
    }

    [Fact]
    public void Ensure_ANameAPersonHas_GetsAnAccountOfItsOwnUnderAnotherTag()
    {
        var person = new Account(Guid.NewGuid(), "Mari", 5, Account.NoPhrase, _time.GetUtcNow(), []);
        Assert.True(Store().TryAdd(person));
        var tags = new Queue<int>([5, 9]);

        var accounts = Service(_ => tags.Dequeue()).Ensure(["Mari"]).Accounts;

        Assert.NotEqual(person.Id, accounts["Mari"]);
        Assert.Equal(9, Store().Find(accounts["Mari"])!.Tag);
        Assert.False(Store().Find(person.Id)!.IsBot);
    }

    [Fact]
    public void Ensure_LeavesOutNamesThatCannotHaveAnAccount()
        => Assert.Equal(new[] { "ok" }, Service().Ensure(["", "  ", new string('x', BotAccountService.MaxNameLength + 1), "ok"]).Accounts.Keys);

    [Fact]
    public void NamesInUse_WithoutBots_DoesNotCountTheNamesOfBotAccounts()
    {
        Service().Ensure(["luca_07"]);
        Assert.True(Store().TryAdd(new Account(Guid.NewGuid(), "Mari", 5, Account.NoPhrase, _time.GetUtcNow(), [])));

        Assert.Equal(new[] { "Mari" }, Store().NamesInUse(["luca_07", "Mari"], includeBots: false));
        Assert.Equal(2, Store().NamesInUse(["luca_07", "Mari"]).Count);
    }

    [Fact]
    public void Ensure_ABotThatStoppedPlaying_KeepsItsNameForGood_AndIsToldAsRetired()
    {
        var luca = Service().Ensure(["luca_07", "Mari"]).Accounts["luca_07"];
        Assert.True(Store().Update(Store().Find(luca)! with { BotRetiredAt = _time.GetUtcNow() }));

        var roster = Service().Ensure(["LUCA_07", "Mari"]);

        Assert.Equal(new[] { "Mari" }, roster.Accounts.Keys);
        Assert.Equal(new[] { "LUCA_07" }, roster.Retired);
        Assert.Equal(2, Store().Bots().Count);
        Assert.Equal(_time.GetUtcNow(), Store().Find(luca)!.BotRetiredAt);
    }

    [Fact]
    public void Bots_AreTheBotAccountsOnly()
    {
        Assert.True(Store().TryAdd(new Account(Guid.NewGuid(), "Mari", 5, Account.NoPhrase, _time.GetUtcNow(), [])));
        Service().Ensure(["luca_07"]);

        Assert.Equal("luca_07", Assert.Single(Store().Bots()).Username);
    }
}

public sealed class FileBotAccountTests : BotAccountTests
{
    private readonly FileAccountStore _store = new(null);

    protected override IAccountStore Store() => _store;
}

public sealed class EfBotAccountTests : BotAccountTests, IDisposable
{
    private readonly PersistenceTestHost _host = new();

    public void Dispose() => _host.Dispose();

    protected override IAccountStore Store() => _host.Accounts();
}

public sealed class BotAccountsControllerTests
{
    [Fact]
    public void Ensure_IsForGameServersOnly()
        => Assert.NotNull(typeof(BotAccountsController).GetMethod(nameof(BotAccountsController.Ensure))!.GetCustomAttribute<ApiKeyAuth>());

    [Fact]
    public void NamesInUse_ForTheGameServers_LeavesTheBotAccountsOut()
    {
        var store = new FileAccountStore(null);
        new BotAccountService(store, TimeProvider.System).Ensure(["luca_07"]);

        var result = Assert.IsType<Microsoft.AspNetCore.Mvc.JsonResult>(new AccountNamesController(store).InUse(new AccountNamesRequest { Names = ["luca_07"] }));

        Assert.DoesNotContain("luca_07", System.Text.Json.JsonSerializer.Serialize(result.Value, result.Value!.GetType()));
    }
}
