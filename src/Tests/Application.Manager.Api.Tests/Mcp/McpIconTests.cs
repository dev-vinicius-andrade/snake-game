using System.Text.Json;
using Application.Manager.Api.Mcp;
using Library.Commons.Game.Domain.Entities;
using ModelContextProtocol.Client;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// The icons the client ships (docs/MCP.md, the <c>icons</c> tool): what is listed, how it pages and filters, and above all that the list the manager embeds cannot drift
/// from the lists the client builds its icons from.
/// </summary>
public sealed class McpIconTests
{
    private static Dictionary<string, object?> Args(params (string Name, object? Value)[] values) => values.ToDictionary(value => value.Name, value => value.Value);

    private static JsonElement Json(ModelContextProtocol.Protocol.CallToolResult result) => JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement;

    private static string[] Names(JsonElement answer) => answer.GetProperty("icons").EnumerateArray().Select(icon => icon.GetString()!).ToArray();

    private static string UiGame()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SnakeGame.sln"))) directory = directory.Parent;
        Assert.True(directory is not null, "The solution folder (src) was not found above the test folder.");
        return Path.Combine(directory!.FullName, "Application", "Application.Ui", "src", "game");
    }

    private static string[] ListIn(string file, params string[] path)
    {
        var node = JsonDocument.Parse(File.ReadAllText(Path.Combine(UiGame(), file))).RootElement;
        foreach (var step in path) node = node.GetProperty(step);
        return node.EnumerateArray().Select(name => name.GetString()!).Order(StringComparer.Ordinal).ToArray();
    }

    // What the manager embeds is what the client builds from

    [Fact]
    public void TheEmbeddedList_IsTheListsTheClientBuildsItsIconsFrom_RunNpmRunIconsWhenThisFails()
    {
        Assert.Equal(ListIn("gameIconNames.json"), ShippedIcons.Names("game-icons"));
        Assert.Equal(ListIn("extraIconNames.json", "pixelarticons"), ShippedIcons.Names("pixelarticons"));
        Assert.Equal(ListIn("extraIconNames.json", "ph"), ShippedIcons.Names("ph"));
    }

    [Fact]
    public void TheEmbeddedList_HasTheThreeSets_EachWithNamesTheServerAccepts()
    {
        Assert.Equal(["game-icons", "pixelarticons", "ph"], ShippedIcons.Sets);
        foreach (var set in ShippedIcons.Sets)
        {
            Assert.NotEmpty(ShippedIcons.Names(set));
            Assert.Equal(ShippedIcons.Names(set).Count, ShippedIcons.Names(set).Distinct().Count());
            foreach (var name in ShippedIcons.Names(set)) Assert.True(IconNames.IsValid($"{set}:{name}"), $"{set}:{name}");
        }
    }

    [Fact]
    public void EveryIconOfTheBuiltInAchievements_IsAMaterialDesignNameOrOneTheClientShips()
    {
        foreach (var achievement in Achievements.Defaults) Assert.True(achievement.Icon.StartsWith(IconNames.MaterialPrefix) || ShippedIcons.Contains(achievement.Icon), $"{achievement.Id}: {achievement.Icon}");
    }

    [Fact]
    public void Contains_KnowsAShippedNameBySetAndPrefix()
    {
        Assert.True(ShippedIcons.Contains("pixelarticons:trophy"));
        Assert.True(ShippedIcons.Contains("ph:trophy-fill"));
        Assert.True(ShippedIcons.Contains("game-icons:trophy"));
        Assert.False(ShippedIcons.Contains("ph:trophy"));
        Assert.False(ShippedIcons.Contains("mdi-trophy"));
        Assert.False(ShippedIcons.Contains(null));
    }

    // The tool

    [Fact]
    public async Task Icons_ListsTheSetsWithTheirCountsAndAPageOfNamesWithTheirPrefix()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var answer = Json(await client.CallToolAsync("icons", Args()));

        var sets = answer.GetProperty("sets").EnumerateArray().ToList();
        Assert.Equal(["game-icons", "pixelarticons", "ph"], sets.Select(set => set.GetProperty("set").GetString()));
        Assert.Equal(["game-icons:", "pixelarticons:", "ph:"], sets.Select(set => set.GetProperty("prefix").GetString()));
        Assert.Equal(ShippedIcons.Sets.Select(set => ShippedIcons.Names(set).Count), sets.Select(set => set.GetProperty("count").GetInt32()));
        Assert.Equal(ShippedIcons.Sets.Sum(set => ShippedIcons.Names(set).Count), answer.GetProperty("matching").GetInt32());
        Assert.Equal(100, Names(answer).Length);
        Assert.All(Names(answer), name => Assert.True(ShippedIcons.Contains(name), name));
        Assert.Contains("mdi-", answer.GetProperty("rule").GetString());
    }

    [Fact]
    public async Task Icons_PagesInTheOrderOfTheSets_AndStopsAtTheEnd()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);
        var everything = ShippedIcons.Sets.SelectMany(set => ShippedIcons.Names(set).Select(name => $"{set}:{name}")).ToList();

        var first = Json(await client.CallToolAsync("icons", Args(("skip", 0), ("take", 5))));
        var next = Json(await client.CallToolAsync("icons", Args(("skip", 5), ("take", 5))));
        var last = Json(await client.CallToolAsync("icons", Args(("skip", everything.Count - 2), ("take", 200))));
        var past = Json(await client.CallToolAsync("icons", Args(("skip", everything.Count + 50))));

        Assert.Equal(everything.Take(5), Names(first));
        Assert.Equal(everything.Skip(5).Take(5), Names(next));
        Assert.Equal(everything.TakeLast(2), Names(last));
        Assert.Empty(Names(past));
        Assert.Equal(everything.Count, past.GetProperty("matching").GetInt32());
    }

    [Fact]
    public async Task Icons_TakeIsHeldToOneToTwoHundred_AndSkipToZeroOrMore()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        Assert.Single(Names(Json(await client.CallToolAsync("icons", Args(("take", 0))))));
        Assert.Equal(200, Names(Json(await client.CallToolAsync("icons", Args(("take", 5000))))).Length);
        Assert.Equal(Names(Json(await client.CallToolAsync("icons", Args()))), Names(Json(await client.CallToolAsync("icons", Args(("skip", -7))))));
    }

    [Fact]
    public async Task Icons_FilterKeepsTheNamesThatHoldTheTextWhateverItsCase_InEverySet()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var answer = Json(await client.CallToolAsync("icons", Args(("filter", "TROPHY"))));

        var names = Names(answer);
        Assert.Contains("game-icons:trophy", names);
        Assert.Contains("pixelarticons:trophy", names);
        Assert.Contains("ph:trophy-fill", names);
        Assert.All(names, name => Assert.Contains("trophy", name));
        Assert.Equal(names.Length, answer.GetProperty("matching").GetInt32());
    }

    [Fact]
    public async Task Icons_SetNarrowsTheListToOneSet_WithOrWithoutTheColon()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var plain = Json(await client.CallToolAsync("icons", Args(("set", "ph"), ("take", 200))));
        var colon = Json(await client.CallToolAsync("icons", Args(("set", "ph:"), ("take", 200))));

        Assert.Equal(ShippedIcons.Names("ph").Count, plain.GetProperty("matching").GetInt32());
        Assert.All(Names(plain), name => Assert.StartsWith("ph:", name));
        Assert.Equal(Names(plain), Names(colon));
        Assert.Equal(3, plain.GetProperty("sets").GetArrayLength());
    }

    [Fact]
    public async Task Icons_AnUnknownSet_IsAnErrorThatNamesTheOnesThatExist()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var result = await client.CallToolAsync("icons", Args(("set", "lucide")));

        Assert.True(result.IsError);
        Assert.Contains("game-icons", McpTestHost.TextOf(result));
        Assert.Contains("pixelarticons", McpTestHost.TextOf(result));
        Assert.Contains("ph", McpTestHost.TextOf(result));
    }

    [Fact]
    public async Task Icons_IsARead_SoTheReadKeyHasIt_AndCustomEventOptionsPointsToIt()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var tools = (await client.ListToolsAsync()).Select(tool => tool.Name).ToList();
        var options = Json(await client.CallToolAsync("custom_event_options", Args()));

        Assert.Contains("icons", tools);
        Assert.Contains("icons", options.GetProperty("icon").GetString());
        foreach (var prefix in new[] { "game-icons:", "pixelarticons:", "ph:", "mdi-" }) Assert.Contains(prefix, options.GetProperty("icon").GetString());
    }
}
