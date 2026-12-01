using System.Globalization;
using System.Net.Http.Headers;
using Application.Manager.Api.Accounts;

namespace Application.Manager.Api.Mcp;

/// <summary>
/// Slows down guessing of MCP keys: failures are counted per address with the same backoff as sign-in (<see cref="AttemptThrottle"/>). The address is the
/// one of the connection; behind the site's proxy every caller has the proxy's, so a flood of wrong keys slows everyone down, the owner too, for a while.
/// </summary>
public sealed class McpFailureThrottle(TimeProvider time)
{
    private readonly AttemptThrottle _throttle = new(time, new ThrottleOptions
    {
        FreeAttempts = 10,
        BaseDelay = TimeSpan.FromSeconds(2),
        MaxDelay = TimeSpan.FromMinutes(15),
    });

    public TimeSpan? RetryAfter(string address) => _throttle.RetryAfter(Key(address));

    public void Failed(string address) => _throttle.Failed(Key(address));

    private static string Key(string address) => "mcp:" + address;
}

/// <summary>Where a request to the MCP server keeps who is calling, for the tools and the filters to read.</summary>
public static class McpCaller
{
    public const string ItemKey = "snake.mcpAccess";

    /// <summary>The access of the request being served, or null outside an MCP request.</summary>
    public static McpAccess? Of(IServiceProvider? services)
        => services?.GetService<IHttpContextAccessor>()?.HttpContext?.Items[ItemKey] as McpAccess;
}

/// <summary>
/// Lets a request to <c>/mcp</c> through only with an MCP key as a bearer token (docs/MCP.md). While no key works at all (none in the settings, none made on
/// the admin page that is not revoked or expired) the path answers a bare 404, as if it did not exist. A wrong or missing key gets a bare 401, with nothing about
/// why; too many from one address get a 429 for a while, and while it lasts no key is even looked at.
/// </summary>
public sealed class McpAuthMiddleware(RequestDelegate next, McpKeys keys, McpFailureThrottle throttle)
{
    public async Task InvokeAsync(HttpContext http)
    {
        if (!keys.IsOn)
        {
            http.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        var address = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (throttle.RetryAfter(address) is { } wait)
        {
            http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return;
        }
        var access = keys.Match(BearerOf(http));
        if (access is null)
        {
            throttle.Failed(address);
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            http.Response.Headers.WWWAuthenticate = "Bearer";
            return;
        }
        http.Items[McpCaller.ItemKey] = access;
        await next(http);
    }

    private static string? BearerOf(HttpContext http)
        => AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization.ToString(), out var value)
           && string.Equals(value.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            ? value.Parameter
            : null;
}
