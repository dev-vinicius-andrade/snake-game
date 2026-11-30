using Application.Manager.Api.Accounts;
using Application.Manager.Api.Rooms;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public sealed class CosmeticRequest
{
    /// <summary><c>skin</c>, <c>glow</c> or <c>background</c>. Of a cosmetic that exists it cannot change.</summary>
    public string? Kind { get; set; }

    public int Price { get; set; }

    /// <summary><c>#rrggbb</c> colours, 1 to 8; a background has two, the floor and its dots.</summary>
    public List<string>? Colors { get; set; }

    /// <summary>Segments of the body each colour of a skin covers.</summary>
    public int Step { get; set; } = 1;

    /// <summary>Off: it is not in the shop. Who owns it keeps it.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The name by language (<c>en</c>, <c>pt</c>). A language left out shows the name the site has, if any.</summary>
    public Dictionary<string, string>? Names { get; set; }

    /// <summary>How it is drawn, when its kind has more than one way; null or empty for the plain one.</summary>
    public string? Style { get; set; }

    /// <summary>The id of the achievement that gives it; null or empty for one that is sold.</summary>
    public string? UnlockedBy { get; set; }
}

/// <summary>The cosmetics of the game, changed from the admin page (docs/COSMETICS.md). For administrators only.</summary>
[Route("admin/cosmetics")]
[ApiController]
[AdminAuth]
[Produces("application/json")]
public sealed class AdminCosmeticsController(ICosmeticCatalog catalog) : Controller
{
    /// <summary>Every cosmetic (the switched off ones too), the kinds there are, and whether they can be changed at all.</summary>
    [HttpGet]
    public IActionResult List() => Ok(new
    {
        cosmetics = catalog.All().Select(item => new
        {
            id = item.Id,
            kind = item.Kind,
            price = item.Price,
            colors = item.Colors,
            step = item.Step,
            enabled = item.Enabled,
            names = item.Names ?? new Dictionary<string, string>(),
            style = item.Style,
            unlockedBy = item.UnlockedBy,
        }),
        kinds = CosmeticKinds.All,
        styles = CosmeticStyles.All,
        writable = catalog.IsWritable,
    });

    /// <summary>Adds the cosmetic, or changes the one with this id.</summary>
    [HttpPut("{id}")]
    public IActionResult Put(string id, [FromBody] CosmeticRequest request)
    {
        var known = catalog.All().FirstOrDefault(existing => existing.Id == id);
        var item = new CosmeticItem(id, request.Kind ?? known?.Kind ?? "", request.Price, request.Colors ?? [], request.Step, request.Enabled,
            request.Names?.Where(name => !string.IsNullOrWhiteSpace(name.Value)).ToDictionary(name => name.Key, name => name.Value.Trim()),
            string.IsNullOrWhiteSpace(request.Style) ? null : request.Style.Trim(),
            string.IsNullOrWhiteSpace(request.UnlockedBy) ? null : request.UnlockedBy.Trim());
        if (CosmeticRules.Validate(item) is { } invalid)
            return StatusCode(StatusCodes.Status400BadRequest, new { error = invalid });
        if (known is not null && known.Kind != item.Kind)
            return StatusCode(StatusCodes.Status400BadRequest, new { error = CosmeticErrors.InvalidKind });
        return catalog.Save(item) switch
        {
            CosmeticChange.ReadOnly => StatusCode(StatusCodes.Status409Conflict, new { error = CosmeticErrors.ReadOnly }),
            _ => Ok(new { id = item.Id }),
        };
    }

    /// <summary>Removes it. One that somebody owns cannot be removed (switch it off instead).</summary>
    [HttpDelete("{id}")]
    public IActionResult Delete(string id) => catalog.Delete(id) switch
    {
        CosmeticChange.Deleted => NoContent(),
        CosmeticChange.NotFound => StatusCode(StatusCodes.Status404NotFound, new { error = CosmeticErrors.NotFound }),
        CosmeticChange.InUse => StatusCode(StatusCodes.Status409Conflict, new { error = CosmeticErrors.InUse }),
        _ => StatusCode(StatusCodes.Status409Conflict, new { error = CosmeticErrors.ReadOnly }),
    };
}
