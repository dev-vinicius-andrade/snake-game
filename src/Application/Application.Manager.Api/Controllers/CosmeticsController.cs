using System.Net.Http.Headers;
using Application.Manager.Api.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public sealed class CosmeticResponse
{
    public string Id { get; set; } = null!;
    /// <summary><c>skin</c>, <c>glow</c>, <c>background</c>, <c>eyes</c>, <c>trail</c> or <c>burst</c>.</summary>
    public string Kind { get; set; } = null!;
    public int Price { get; set; }
    /// <summary><c>#rrggbb</c> colours: of a skin along the body, of a glow in time, of a background the floor and its dots.</summary>
    public IReadOnlyList<string> Colors { get; set; } = [];
    /// <summary>Segments of the body each colour of a skin covers.</summary>
    public int Step { get; set; }
    /// <summary>The names an administrator gave it, by language. Empty for a built-in one: the site has those.</summary>
    public IReadOnlyDictionary<string, string> Names { get; set; } = new Dictionary<string, string>();
    /// <summary>How it is drawn, when its kind has more than one way. Left out for the plain one.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Style { get; set; }
    /// <summary>The achievement that gives it: it cannot be bought. Left out for one that is sold.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? UnlockedBy { get; set; }
    /// <summary>Its price on any other day, when it is the offer of today (<c>price</c> is then the cheaper one). Left out otherwise.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Was { get; set; }
    /// <summary>When it leaves the shop, for one that is there for a while only. Left out for one that stays.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Until { get; set; }
    /// <summary>True for one that only one account can own. Left out otherwise.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? Unique { get; set; }
    /// <summary>True when its only copy is already somebody's. Left out otherwise.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? SoldOut { get; set; }

    public static implicit operator CosmeticResponse(CosmeticItem item) => new()
    {
        Style = item.Style,
        UnlockedBy = item.UnlockedBy,
        Until = item.AvailableUntil,
        Unique = item.Unique ? true : null,
        Id = item.Id,
        Kind = item.Kind,
        Price = item.Price,
        Colors = item.Colors,
        Step = item.Step,
        Names = item.Names ?? new Dictionary<string, string>(),
    };
}

public sealed class WalletResponse
{
    public long Coins { get; set; }
    /// <summary>The ids of the cosmetics bought.</summary>
    public List<string> Owned { get; set; } = [];
    /// <summary>The id of the cosmetic worn, by kind. A kind with none is left out.</summary>
    public Dictionary<string, string> Equipped { get; set; } = [];

    public static implicit operator WalletResponse(Wallet wallet) => new()
    {
        Coins = wallet.Coins,
        Owned = [.. wallet.Owned.Order(StringComparer.Ordinal)],
        Equipped = new Dictionary<string, string>(wallet.Equipped),
    };
}

public sealed class EquipRequest
{
    /// <summary>The cosmetic to wear; null or left out wears none of that kind.</summary>
    public string? Id { get; set; }
}

/// <summary>
/// Coins and cosmetics (docs/COSMETICS.md): anyone lists the shop; a signed-in player (bearer device token) reads its wallet, buys and
/// chooses what to wear.
/// </summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
public sealed class CosmeticsController(CosmeticsService cosmetics, AccountService accounts) : Controller
{
    private const string BearerScheme = "Bearer";

    [HttpGet("cosmetics")]
    [ProducesResponseType(typeof(List<CosmeticResponse>), StatusCodes.Status200OK)]
    public IActionResult Shop([FromQuery] string? ids = null)
    {
        // With ids: those cosmetics, in the shop or not, for a client to draw what a snake wears or to show what a player owns.
        if (!string.IsNullOrWhiteSpace(ids))
            return Ok(cosmetics.Find(ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Select(item => (CosmeticResponse)item).ToList());
        var offer = cosmetics.Offer();
        var soldOut = cosmetics.SoldOut();
        return Ok(cosmetics.Shop().Select(item =>
        {
            CosmeticResponse response = item;
            if (offer?.Id == item.Id) response.Was = offer.Was;
            if (soldOut.Contains(item.Id)) response.SoldOut = true;
            return response;
        }).ToList());
    }

    [HttpGet("accounts/me/wallet")]
    [ProducesResponseType(typeof(WalletResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status401Unauthorized)]
    public IActionResult Wallet()
        => Account() is { } account ? Ok((WalletResponse)cosmetics.WalletOf(account.Id)) : Refusal(AccountErrors.InvalidToken);

    [HttpPost("accounts/me/cosmetics/{id}/buy")]
    [ProducesResponseType(typeof(WalletResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status409Conflict)]
    public IActionResult Buy(string id)
        => Account() is { } account ? Answer(cosmetics.Buy(account.Id, id)) : Refusal(AccountErrors.InvalidToken);

    [HttpPut("accounts/me/equipped/{kind}")]
    [ProducesResponseType(typeof(WalletResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(AccountErrorResponse), StatusCodes.Status409Conflict)]
    public IActionResult Equip(string kind, [FromBody] EquipRequest? request)
        => Account() is { } account ? Answer(cosmetics.Equip(account.Id, kind, request?.Id)) : Refusal(AccountErrors.InvalidToken);

    private IActionResult Answer(AccountResult<Wallet> result) => result.Succeeded ? Ok((WalletResponse)result.Value) : Refusal(result.Error);

    private ObjectResult Refusal(string error) => StatusCode(error switch
    {
        AccountErrors.InvalidToken => StatusCodes.Status401Unauthorized,
        CosmeticErrors.NotFound => StatusCodes.Status404NotFound,
        CosmeticErrors.InvalidKind => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status409Conflict,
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
