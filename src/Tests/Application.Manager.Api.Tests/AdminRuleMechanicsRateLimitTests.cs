using System.Net;
using System.Net.Http.Json;
using Application.Manager.Api.Rooms;
using Application.Manager.Api.Tests.Mcp;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The rule mechanics check and evaluate endpoints are rate limited per admin key (Gap 3). A burst past the permit limit gets 429; different keys
/// have their own windows; the numbers come from <c>RateLimiting:RuleCheck</c>.
/// </summary>
public sealed class AdminRuleMechanicsRateLimitTests
{
    private static HttpRequestMessage CheckRequest(string? adminKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/admin/rule-mechanics/check");
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        request.Content = JsonContent.Create(new { trigger = "foodEaten", condition = "true" });
        return request;
    }

    private static HttpRequestMessage EvaluateRequest(string? adminKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/admin/rule-mechanics/evaluate");
        if (adminKey is not null) request.Headers.Add(AdminAuth.HeaderName, adminKey);
        request.Content = JsonContent.Create(new { trigger = "foodEaten", expression = "1+1", inputs = new { } });
        return request;
    }

    [Fact]
    public async Task Check_Returns429_WhenPerKeyLimitExceeded()
    {
        // Permit limit 3 so the test does not need dozens of calls.
        await using var host = await McpTestHost.StartAsync(new Dictionary<string, string?>
        {
            ["AuthConfiguration:AdminApiKeys:0"] = McpTestHost.SiteAdminKey,
            ["RateLimiting:RuleCheck:PermitLimit"] = "3",
            ["RateLimiting:RuleCheck:WindowSeconds"] = "60",
        });

        for (var i = 0; i < 3; i++)
        {
            var ok = await host.Http.SendAsync(CheckRequest(McpTestHost.SiteAdminKey));
            Assert.NotEqual(HttpStatusCode.TooManyRequests, ok.StatusCode);
        }

        var limited = await host.Http.SendAsync(CheckRequest(McpTestHost.SiteAdminKey));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Evaluate_Returns429_WhenPerKeyLimitExceeded()
    {
        await using var host = await McpTestHost.StartAsync(new Dictionary<string, string?>
        {
            ["AuthConfiguration:AdminApiKeys:0"] = McpTestHost.SiteAdminKey,
            ["RateLimiting:RuleCheck:PermitLimit"] = "2",
            ["RateLimiting:RuleCheck:WindowSeconds"] = "60",
        });

        for (var i = 0; i < 2; i++)
        {
            var ok = await host.Http.SendAsync(EvaluateRequest(McpTestHost.SiteAdminKey));
            Assert.NotEqual(HttpStatusCode.TooManyRequests, ok.StatusCode);
        }

        var limited = await host.Http.SendAsync(EvaluateRequest(McpTestHost.SiteAdminKey));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task DifferentKeys_HaveSeparateLimits()
    {
        const string otherKey = "other-admin-key-for-rate-limit-test-abc";
        await using var host = await McpTestHost.StartAsync(new Dictionary<string, string?>
        {
            ["AuthConfiguration:AdminApiKeys:0"] = McpTestHost.SiteAdminKey,
            ["AuthConfiguration:AdminApiKeys:1"] = otherKey,
            ["RateLimiting:RuleCheck:PermitLimit"] = "1",
            ["RateLimiting:RuleCheck:WindowSeconds"] = "60",
        });

        var first = await host.Http.SendAsync(CheckRequest(McpTestHost.SiteAdminKey));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, first.StatusCode);

        // The other key still has its own permit.
        var second = await host.Http.SendAsync(CheckRequest(otherKey));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, second.StatusCode);

        // But the first key is now limited.
        var limited = await host.Http.SendAsync(CheckRequest(McpTestHost.SiteAdminKey));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }
}