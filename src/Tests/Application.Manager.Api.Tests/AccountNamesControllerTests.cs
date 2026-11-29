using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Tests;

public sealed class AccountNamesControllerTests
{
    private readonly FileAccountStore _store = new(null);

    private string[] InUse(IReadOnlyList<string>? names)
    {
        var result = Assert.IsType<JsonResult>(new AccountNamesController(_store).InUse(new AccountNamesRequest { Names = names }));
        return JsonDocument.Parse(JsonSerializer.Serialize(result.Value)).RootElement.GetProperty("inUse").EnumerateArray().Select(name => name.GetString()!).ToArray();
    }

    private void Add(string username, int tag, string? displayName = null)
        => _store.TryAdd(new Account(Guid.NewGuid(), username, tag, Account.NoPhrase, DateTimeOffset.UnixEpoch, []) { DisplayName = displayName });

    [Fact]
    public void InUse_AnswersTheNamesAnAccountHas()
    {
        Add("Mari", 1);
        Add("someone", 2, "luca_07");

        Assert.Equal(new[] { "Mari", "luca_07" }, InUse(["Mari", "Kaito", "luca_07"]).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void InUse_WithoutNames_AnswersNone()
    {
        Add("Mari", 1);

        Assert.Empty(InUse(null));
        Assert.Empty(InUse(["", "  "]));
    }

    [Fact]
    public void InUse_LooksAtNoMoreNamesThanTheLimit()
    {
        Add("Mari", 1);
        var names = Enumerable.Range(0, AccountNamesController.MaxNames).Select(i => "n" + i).Append("Mari").ToArray();

        Assert.Empty(InUse(names));
    }
}
