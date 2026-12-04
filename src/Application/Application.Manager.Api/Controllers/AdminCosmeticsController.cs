using Domain.Game.Accounts;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Rooms;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

public sealed class CosmeticRequest
{
    /// <summary>One of <see cref="CosmeticKinds.All"/>. Of a cosmetic that exists it cannot change.</summary>
    public string? Kind { get; set; }

    public int Price { get; set; }

    /// <summary><c>#rrggbb</c> colours, 1 to 8; a background has two, the floor and its dots; a sound has none.</summary>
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
public sealed class AdminCosmeticsController(ICosmeticCatalog catalog, AccountSettings? settings = null, TimeProvider? time = null) : Controller
{
    /// <summary>The cosmetic drop settings in force now (the group <c>cosmeticDrops</c> of the gameplay config).</summary>
    private CosmeticDropOptions Drops => (settings ?? AccountSettings.Defaults).CosmeticDrops;

    private static object Listed(CosmeticItem item) => new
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
        until = item.AvailableUntil,
        unique = item.Unique,
    };

    /// <summary>The most days of samples in one answer.</summary>
    public const int MaxSampleDays = 14;

    /// <summary>
    /// What would be made for today and the days after it, without making it: to judge how made cosmetics look before switching them
    /// on, and to see what is coming.
    /// </summary>
    [HttpGet("samples")]
    public IActionResult Samples([FromQuery] int days = 7) => Ok(SamplesOf(time ?? TimeProvider.System, Drops, days));

    /// <summary>
    /// The answer of <see cref="Samples"/>: what would be made on each of <paramref name="days"/> days (1 to <see cref="MaxSampleDays"/>) from today (UTC), made
    /// nowhere. The MCP tool <c>cosmetic_drop_samples</c> answers with this too, so the page and the tool cannot differ.
    /// </summary>
    public static object SamplesOf(TimeProvider time, CosmeticDropOptions drops, int days)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(drops);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        return new
        {
            days = Enumerable.Range(0, Math.Clamp(days, 1, MaxSampleDays)).Select(ahead => today.AddDays(ahead)).Select(day => new
            {
                day = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                cosmetics = CosmeticGenerator.ForDay(day, drops).Select(Listed),
            }).ToList(),
        };
    }

    /// <summary>Every cosmetic (the switched off ones too), the kinds there are, and whether they can be changed at all.</summary>
    [HttpGet]
    public IActionResult List()
    {
        var drops = Drops;
        return Ok(new
        {
            cosmetics = catalog.All().Select(Listed),
            kinds = CosmeticKinds.All,
            styles = CosmeticStyles.All,
            drops = new { enabled = drops.Enabled, perDay = drops.PerDay, hours = drops.Hours, unique = drops.Unique },
            writable = catalog.IsWritable,
        });
    }

    /// <summary>Adds the cosmetic, or changes the one with this id.</summary>
    [HttpPut("{id}")]
    public IActionResult Put(string id, [FromBody] CosmeticRequest request)
    {
        var item = CosmeticAdmin.ToItem(catalog, id, request.Kind, request.Price, request.Colors, request.Step, request.Enabled, request.Names, request.Style, request.UnlockedBy);
        if (CosmeticAdmin.Check(catalog, item) is { } invalid)
            return StatusCode(StatusCodes.Status400BadRequest, new { error = invalid });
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
