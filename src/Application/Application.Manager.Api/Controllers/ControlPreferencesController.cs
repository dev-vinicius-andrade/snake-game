using System.Net.Http.Headers;
using System.Text.Json;
using Application.Manager.Api.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>
/// How a signed-in player prefers to play (docs/ACCOUNTS.md, "Control preferences"): read mine, save mine (bearer device token, as every account
/// endpoint). Nobody is ever told the preferences of another account, and no endpoint lists who has any. Without the table (a database before its
/// migration) reading finds nothing and saving answers 503: the site goes on with the preferences of the device.
/// </summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
public sealed class ControlPreferencesController(ControlPreferenceService preferences, AccountService accounts) : Controller
{
    private const string BearerScheme = "Bearer";

    /// <summary>The document of the account, or 204 when it saved none (or they cannot be read now).</summary>
    [HttpGet("accounts/me/preferences")]
    [ProducesResponseType(typeof(ControlPreferencesDocument), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status401Unauthorized)]
    public IActionResult Mine()
    {
        if (Account() is not { } account) return Refusal(AccountErrors.InvalidToken);
        return preferences.Read(account.Id) is { } document ? Ok(document) : NoContent();
    }

    /// <summary>
    /// Saves the document and answers what is kept: the new one, or the one already there when it is newer (the client then takes that one).
    /// Unknown fields are dropped.
    /// </summary>
    [HttpPut("accounts/me/preferences")]
    [RequestSizeLimit(ControlPreferenceRules.MaxBytes * 4)]
    [ProducesResponseType(typeof(ControlPreferencesDocument), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status503ServiceUnavailable)]
    public IActionResult Save([FromBody] JsonElement body)
    {
        if (Account() is not { } account) return Refusal(AccountErrors.InvalidToken);
        var result = preferences.Save(account.Id, body);
        return result.Succeeded ? Ok(result.Value) : Refusal(result.Error);
    }

    private ObjectResult Refusal(string error) => StatusCode(error switch
    {
        AccountErrors.InvalidToken => StatusCodes.Status401Unauthorized,
        ControlPreferenceErrors.TooLarge => StatusCodes.Status413PayloadTooLarge,
        ControlPreferenceErrors.Unavailable => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status400BadRequest,
    }, new AccountErrorResponse { Error = error });

    private Account? Account()
    {
        var header = Request.Headers.Authorization.ToString();
        var token = AuthenticationHeaderValue.TryParse(header, out var value) && string.Equals(value.Scheme, BearerScheme, StringComparison.OrdinalIgnoreCase)
            ? value.Parameter
            : null;
        return accounts.Authenticate(token);
    }
}
