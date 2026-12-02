using Application.Manager.Api.Accounts;
using Library.Commons.Api.Attributes.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>A life a game server hands in (docs/GAME_DESIGN.md, 5c). The document is the game server's own writing; the manager checks it and stores it.</summary>
public sealed class KeptLifeRequest
{
    public string? Owner { get; set; }
    public string? Origin { get; set; }
    public string? Kind { get; set; }
    public string? Document { get; set; }
    public Guid? AccountId { get; set; }
    public KeptLifeReport? AbandonReport { get; set; }
}

public sealed class TakeKeptLifeRequest
{
    public string? Owner { get; set; }
    public string? Origin { get; set; }
}

public sealed class KeptLifeResponse
{
    public string Document { get; set; } = "";
}

/// <summary>
/// Lives in keeping, for game servers only (the api key they already use toward the manager): no browser ever puts one in or reads one, so a client
/// cannot make up or edit a life. A take is a POST: it ends the life, once.
/// </summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
[RequestSizeLimit(32 * 1024)]
public sealed class KeptLivesController(KeptLifeService kept) : Controller
{
    [HttpPost("kept-lives")]
    [ApiKeyAuth]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status503ServiceUnavailable)]
    public IActionResult Keep([FromBody] KeptLifeRequest request)
    {
        var error = kept.Keep(new KeptLifeDeposit(request.Owner, request.Origin, request.Kind, request.Document, request.AccountId, request.AbandonReport));
        return error switch
        {
            null => NoContent(),
            KeptLifeErrors.TooLarge => StatusCode(StatusCodes.Status413PayloadTooLarge, new AccountErrorResponse { Error = error }),
            KeptLifeErrors.Unavailable => StatusCode(StatusCodes.Status503ServiceUnavailable, new AccountErrorResponse { Error = error }),
            _ => BadRequest(new AccountErrorResponse { Error = error }),
        };
    }

    [HttpPost("kept-lives/take")]
    [ApiKeyAuth]
    [ProducesResponseType(typeof(KeptLifeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult Take([FromBody] TakeKeptLifeRequest request)
        => kept.Take(request.Owner, request.Origin) is { } document ? Ok(new KeptLifeResponse { Document = document }) : NoContent();
}
