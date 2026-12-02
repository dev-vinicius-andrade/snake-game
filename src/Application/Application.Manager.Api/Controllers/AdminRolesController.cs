using Application.Manager.Api.Accounts;
using Application.Manager.Api.Rooms;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>Who has which role (docs/ROLES.md). For administrators only.</summary>
[Route("admin/roles")]
[ApiController]
[AdminAuth]
[Produces("application/json")]
public sealed class AdminRolesController(AccountService accounts, IRoleStore roles) : Controller
{
    /// <summary>The roles there are, the administrators and the owners, and whether this request is the owner's.</summary>
    [HttpGet]
    public IActionResult List() => Ok(new
    {
        roles = Roles.All,
        admins = Holders(Roles.Admin),
        owners = Holders(Roles.Owner),
        isOwner = AdminAuth.IsOwner(HttpContext),
    });

    private IEnumerable<object> Holders(string role) => roles.AccountsWith(role)
        .Select(accounts.Find)
        .OfType<Account>()
        .OrderBy(account => account.PublicName, StringComparer.OrdinalIgnoreCase)
        .Select(account => new { displayName = account.PublicName, handle = account.Display });

    /// <summary>
    /// Gives the role to the account with this name and tag (as the player signs in: <c>Name#09291</c>). The owner role is given by an owner
    /// only (the site admin key, or an account that is one): 403 <c>ownerOnly</c> otherwise.
    /// </summary>
    [HttpPut("{role}/{username}/{tag:int}")]
    public IActionResult Grant(string role, string username, int tag)
    {
        if (Roles.Normalize(role) is not { } name || !Roles.All.Contains(name)) return Refusal(StatusCodes.Status400BadRequest, "unknownRole");
        if (name == Roles.Owner && !AdminAuth.IsOwner(HttpContext)) return Refusal(StatusCodes.Status403Forbidden, "ownerOnly");
        var account = accounts.FindByHandle(username, tag);
        if (account is null) return Refusal(StatusCodes.Status404NotFound, "unknownAccount");
        return roles.Grant(account.Id, name) ? NoContent() : Refusal(StatusCodes.Status404NotFound, "unknownAccount");
    }

    /// <summary>
    /// Takes the role away. Nobody takes the admin or the owner role from themself, so the game is never left without one by accident, and the
    /// owner role is taken away by an owner only.
    /// </summary>
    [HttpDelete("{role}/{username}/{tag:int}")]
    public IActionResult Revoke(string role, string username, int tag)
    {
        if (Roles.Normalize(role) is not { } name || !Roles.All.Contains(name)) return Refusal(StatusCodes.Status400BadRequest, "unknownRole");
        var account = accounts.FindByHandle(username, tag);
        if (account is null) return Refusal(StatusCodes.Status404NotFound, "unknownAccount");
        if (name == Roles.Owner && !AdminAuth.IsOwner(HttpContext)) return Refusal(StatusCodes.Status403Forbidden, "ownerOnly");
        if (name is Roles.Admin or Roles.Owner && HttpContext.Items[AdminAuth.AccountItem] is Guid caller && caller == account.Id)
            return Refusal(StatusCodes.Status409Conflict, "cannotRevokeSelf");
        return roles.Revoke(account.Id, name) ? NoContent() : Refusal(StatusCodes.Status404NotFound, "roleNotHeld");
    }

    private ObjectResult Refusal(int status, string error) => StatusCode(status, new { error });
}
