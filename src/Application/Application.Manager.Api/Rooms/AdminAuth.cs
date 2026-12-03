using Application.Manager.Api.Accounts;
using Library.Commons.Api.Entities.Configurations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace Application.Manager.Api.Rooms;

/// <summary>
/// Lets a request through to the admin api when it comes from an administrator: a player who is signed in (<c>Authorization: Bearer</c>, the
/// device token) and has the <see cref="Roles.Admin"/> role, or a request with one of the configured admin keys in <see cref="HeaderName"/>.
/// The key is the way in before anyone has the role (and for scripts); the role is looked at on every request, so taking it away works at once.
/// A key that is sent and is wrong is refused whatever else comes with it.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AdminAuth : Attribute, IAuthorizationFilter
{
    public const string HeaderName = "X-Admin-Key";

    /// <summary>Where the filter leaves the id of the admin account (a <see cref="Guid"/>) when the request was let in by its role, not by a key.</summary>
    public const string AccountItem = "snake.adminAccountId";

    /// <summary>Set (to true) beside <see cref="AccountItem"/> when that account has the <see cref="Roles.Owner"/> role.</summary>
    public const string OwnerItem = "snake.adminIsOwner";

    /// <summary>
    /// The request is the owner's: it came with the site admin key, or from an account with the <see cref="Roles.Owner"/> role. Only the owner
    /// puts a custom event Live, makes or revokes MCP keys, and says who is an owner (docs/ROLES.md).
    /// </summary>
    public static bool IsOwner(HttpContext http) => !http.Items.ContainsKey(AccountItem) || http.Items.ContainsKey(OwnerItem);

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var key = http.Request.Headers[HeaderName].ToString();
        if (!string.IsNullOrEmpty(key))
        {
            var options = http.RequestServices.GetRequiredService<IOptions<AuthConfiguration>>();
            if (!AdminKeyValidator.IsValid(options.Value.AdminApiKeys, key))
                context.Result = new UnauthorizedObjectResult("Invalid admin key");
            return;
        }
        context.Result = CheckRole(http);
    }

    /// <summary>
    /// Whether a connection that is not a controller request (the manager's hub) comes from an administrator: <paramref name="key"/> (else the
    /// <see cref="HeaderName"/> header) is a configured admin key, or the bearer token (the <c>Authorization</c> header, else the <c>access_token</c> query
    /// SignalR uses on a WebSocket) is an account with the admin role. A key that is sent and is wrong lets nobody in.
    /// </summary>
    public static bool Allows(HttpContext http, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        if (string.IsNullOrEmpty(key)) key = http.Request.Headers[HeaderName].ToString();
        if (!string.IsNullOrEmpty(key))
            return http.RequestServices.GetService<IOptions<AuthConfiguration>>() is { } options && AdminKeyValidator.IsValid(options.Value.AdminApiKeys, key);
        var token = BearerToken(http);
        if (string.IsNullOrEmpty(token)) token = http.Request.Query["access_token"].ToString();
        var account = http.RequestServices.GetService<AccountService>()?.Authenticate(token);
        var roles = http.RequestServices.GetService<IRoleStore>();
        return account is not null && roles is not null && Roles.IsAdmin(roles.RolesOf(account.Id));
    }

    private static IActionResult? CheckRole(HttpContext http)
    {
        var accounts = http.RequestServices.GetService<AccountService>();
        var roles = http.RequestServices.GetService<IRoleStore>();
        var account = accounts?.Authenticate(BearerToken(http));
        if (account is null || roles is null)
            return new UnauthorizedObjectResult("An admin key or an admin sign in is needed");
        var held = roles.RolesOf(account.Id);
        if (!Roles.IsAdmin(held))
            return new ObjectResult("Not an admin") { StatusCode = StatusCodes.Status403Forbidden };
        http.Items[AccountItem] = account.Id;
        if (Roles.IsOwner(held)) http.Items[OwnerItem] = true;
        return null;
    }

    private static string? BearerToken(HttpContext http)
        => System.Net.Http.Headers.AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization.ToString(), out var value)
           && string.Equals(value.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            ? value.Parameter
            : null;
}
