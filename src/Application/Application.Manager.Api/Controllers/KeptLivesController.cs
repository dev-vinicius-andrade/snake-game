using System.Net.Http.Headers;
using Application.Manager.Api.Accounts;
using Domain.Game.Keeping;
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
/// Lives in keeping. Putting one in, taking one and peeking are for game servers only (the api key they already use toward the manager): no browser ever puts
/// one in or reads one, so a client cannot make up or edit a life. A take is a POST: it ends the life, once. A browser may only see the summary of its own waiting
/// life and end it ("Start fresh").
/// </summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
[RequestSizeLimit(32 * 1024)]
public sealed class KeptLivesController(KeptLifeService kept, AccountService? accounts = null) : Controller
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

    /// <summary>For a game server, before a step away: whether the owner already has a life waiting (it would be replaced).</summary>
    [HttpPost("kept-lives/peek")]
    [ApiKeyAuth]
    public IActionResult Peek([FromBody] TakeKeptLifeRequest request) => Ok(new { waiting = kept.Waiting(request.Owner) is not null });

    /// <summary>
    /// The life waiting for the player asking (docs/GAME_DESIGN.md, 5d): the account of the bearer device token, else the device of the key in
    /// <c>X-Keep-Key</c>. Only what the lobby shows: mass, perks, until when, and the private room it belongs to. 204 when none.
    /// </summary>
    [HttpGet("kept-lives/mine")]
    [ProducesResponseType(typeof(WaitingLifeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult Mine()
        => kept.Waiting(Owner()) is { } waiting
            ? Ok(new WaitingLifeResponse { Score = waiting.Score, Perks = waiting.Perks, Kind = waiting.Kind, KeptUntil = waiting.KeptUntil, Room = waiting.Room })
            : NoContent();

    /// <summary>"Start fresh": ends the asking player's waiting life for good. 204 either way.</summary>
    [HttpDelete("kept-lives/mine")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult StartFresh()
    {
        kept.Discard(Owner());
        return NoContent();
    }

    public const string KeepKeyHeader = "X-Keep-Key";

    private string? Owner()
    {
        var header = Request.Headers.Authorization.ToString();
        if (accounts is not null && AuthenticationHeaderValue.TryParse(header, out var value) && string.Equals(value.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            && accounts.Authenticate(value.Parameter) is { } account)
            return KeptLifeRules.OwnerOf(account.Id, null);
        return KeptLifeRules.OwnerOf(null, KeptLifeRules.HashKey(Request.Headers[KeepKeyHeader].ToString()));
    }
}

public sealed class WaitingLifeResponse
{
    public long Score { get; set; }
    public int Perks { get; set; }
    public string Kind { get; set; } = "";
    public DateTimeOffset KeptUntil { get; set; }

    /// <summary>The private room the life can only come back into; left out for a life of an open room.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Room { get; set; }
}
