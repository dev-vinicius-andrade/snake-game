using System.Text.Json;
using Application.Manager.Api.Accounts;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The one tool about roles (docs/MCP.md, <c>roles</c>): what each role may do and how many hold it. No names, and no tool changes a role.</summary>
public sealed class McpRolesTests
{
    private static JsonElement Json(CallToolResult result)
    {
        Assert.True(result.IsError is not true, McpTestHost.TextOf(result));
        return JsonDocument.Parse(McpTestHost.TextOf(result)).RootElement.Clone();
    }

    [Theory]
    [InlineData(McpTestHost.ReadKey)]
    [InlineData(McpTestHost.AdminKey)]
    public async Task Roles_CountsAdminsAndOwners_AnOwnerBeingAnAdminToo_WithoutNames(string key)
    {
        await using var host = await McpTestHost.StartAsync();
        var accounts = host.Services.GetRequiredService<AccountService>();
        var store = host.Services.GetRequiredService<IRoleStore>();
        var owner = accounts.Register("Zorbla", 9291, null, "203.0.113.7").Value!.Account;
        var admin = accounts.Register("Secretname", 1234, null, "203.0.113.8").Value!.Account;
        Assert.True(store.Grant(owner.Id, Roles.Owner));
        Assert.True(store.Grant(admin.Id, Roles.Admin));
        await using var client = await host.ClientAsync(key);

        var result = await client.CallToolAsync("roles", new Dictionary<string, object?>());

        var listed = Json(result).GetProperty("roles").EnumerateArray().ToDictionary(role => role.GetProperty("name").GetString()!);
        Assert.Equal(["user", "admin", "owner"], listed.Keys);
        Assert.Equal(2, listed["admin"].GetProperty("accounts").GetInt32());
        Assert.Equal(1, listed["owner"].GetProperty("accounts").GetInt32());
        var text = McpTestHost.TextOf(result);
        Assert.DoesNotContain("Secretname", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Zorbla", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NoTool_GivesOrTakesARole()
    {
        await using var host = await McpTestHost.StartAsync();
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        var tools = (await client.ListToolsAsync()).Select(tool => tool.Name).ToList();

        Assert.Equal(["roles"], tools.Where(name => name.Contains("role", StringComparison.OrdinalIgnoreCase)));
    }
}
