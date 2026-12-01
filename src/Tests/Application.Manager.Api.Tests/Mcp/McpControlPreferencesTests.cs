using System.Text.Json;
using Application.Manager.Api.Accounts;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// The one tool about control preferences (docs/MCP.md, <c>control_preferences_summary</c>): counts of accounts by the way they steer, groups of fewer than five
/// not told, no total, no bots, no names, and no tool at all that reads or changes one player's.
/// </summary>
public sealed class McpControlPreferencesTests
{
    private static void People(McpTestHost host, string steering, int count, bool bot = false)
    {
        var accounts = host.Services.GetRequiredService<IAccountStore>();
        var preferences = host.Services.GetRequiredService<IControlPreferenceStore>();
        for (var index = 0; index < count; index++)
        {
            var now = host.Time.GetUtcNow();
            var account = new Account(Guid.NewGuid(), $"{(bot ? "bot" : "person")}_{steering}_{index}", index + 1, Account.NoPhrase, now, [], null, IsBot: bot, BotRetiredAt: bot ? now : null);
            Assert.True(accounts.TryAdd(account));
            preferences.Save(account.Id, new ControlPreferencesDocument { UpdatedAt = 1, Steering = steering });
        }
    }

    private static async Task<JsonElement> SummaryAsync(McpTestHost host, string key = McpTestHost.ReadKey)
    {
        await using var client = await host.ClientAsync(key);
        var result = await client.CallToolAsync("control_preferences_summary", new Dictionary<string, object?>());
        Assert.True(result.IsError is not true, McpTestHost.TextOf(result));
        return JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement.Clone();
    }

    [Fact]
    public async Task TheSummary_TellsACountOrFewerThanFive_AndNoTotal()
    {
        await using var host = await McpTestHost.StartAsync();
        People(host, "keyboard", 11);
        People(host, "mouse", 2);
        People(host, "eyes", 5);

        var steering = (await SummaryAsync(host)).GetProperty("steering");

        Assert.Equal(11, steering.GetProperty("keyboard").GetInt32());
        Assert.Equal("fewer than 5", steering.GetProperty("mouse").GetString());
        Assert.Equal(0, steering.GetProperty("head").GetInt32());
        Assert.Equal(5, steering.GetProperty("eyes").GetInt32());
        Assert.DoesNotContain("total", (await SummaryAsync(host)).GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TheSummary_IsTheSameWithAnyNumberOfBots_AndNamesNoOne()
    {
        await using var host = await McpTestHost.StartAsync();
        People(host, "keyboard", 7);
        var before = (await SummaryAsync(host)).GetRawText();

        People(host, "keyboard", 30, bot: true);
        People(host, "head", 4, bot: true);
        var after = (await SummaryAsync(host)).GetRawText();

        Assert.Equal(before, after);
        Assert.DoesNotContain("person_", after);
        Assert.DoesNotContain("bot_", after);
    }

    [Fact]
    public async Task AdminKeysSeeTheSameSummary_AndThereIsNoToolForOnePlayersPreferences()
    {
        await using var host = await McpTestHost.StartAsync();
        People(host, "head", 6);
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var tools = (await client.ListToolsAsync()).Select(tool => tool.Name).ToList();

        Assert.Equal(6, (await SummaryAsync(host, McpTestHost.AdminKey)).GetProperty("steering").GetProperty("head").GetInt32());
        Assert.Equal(["control_preferences_summary"], tools.Where(name => name.Contains("preference", StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(tools, name => name.Contains("steering", StringComparison.OrdinalIgnoreCase));
    }
}
