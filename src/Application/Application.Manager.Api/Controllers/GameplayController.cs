using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Rules;
using Library.Commons.Api.Attributes.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Controllers;

/// <summary>The gameplay config as game servers fetch it.</summary>
[Route("gameplay")]
[ApiController]
public class GameplayController(IGameplayConfigStore store, GameplayRevisions? revisions = null) : Controller
{
    /// <summary>The longest a game server's request for a new revision is held.</summary>
    public const int MaxWaitSeconds = 30;

    /// <summary>
    /// The config in force as the game servers play by it: with the owner-only groups they need (bots, botBrain), without the ones only the manager
    /// reads (bot careers) (docs/GAME_SETTINGS.md). The game servers' API key only: no admin page, MCP key or browser reads this.
    /// </summary>
    [HttpGet]
    [ApiKeyAuth]
    public IActionResult Get() => Json(GameplaySections.ForGameServers(store.Current));

    /// <summary>
    /// <c>{ revision }</c> as soon as the revision in force is not <paramref name="after"/>, or after <paramref name="wait"/> seconds (at most
    /// <see cref="MaxWaitSeconds"/>) the one in force: a game server holds this request open and fetches <c>GET /gameplay</c> when the revision it is told is
    /// not the one it runs, so a change reaches it in well under a second (docs/research/CONFIG_ENGINE.md 2.2). Its poll of <c>GET /gameplay</c> stays as the fallback.
    /// </summary>
    [HttpGet("revision")]
    [ApiKeyAuth]
    public async Task<IActionResult> Revision([FromQuery] string? after = null, [FromQuery] int wait = 25, CancellationToken cancellationToken = default)
    {
        var held = TimeSpan.FromSeconds(Math.Clamp(wait, 0, MaxWaitSeconds));
        var waiter = revisions ?? new GameplayRevisions(store);
        try
        {
            return Ok(new { revision = await waiter.WaitAsync(after, held, cancellationToken) });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The game server went away.
            return new EmptyResult();
        }
    }

    /// <summary>What the perks are and do, so the site can show a snake's perks as icons with tooltips. Nothing secret.</summary>
    [HttpGet("perks")]
    [AllowAnonymous]
    public IActionResult Perks()
    {
        var current = store.Current;
        // Only what a player may see: no scripts and no room names.
        var perks = current.Config.Perks.Enabled
            ? current.Config.Perks.Perks.OrderBy(perk => perk.FoodsRequired)
                .Select(perk => new { id = perk.Id, name = perk.Name, foodsRequired = perk.FoodsRequired, effects = perk.AllEffects(), tiers = perk.TiersInOrder().Skip(1).ToList(), icon = perk.Icon, description = perk.Description, cooldownSeconds = perk.CooldownSeconds, durationSeconds = perk.DurationSeconds })
                .ToList()
            : [];
        return Json(new { revision = current.Revision, perks });
    }

    /// <summary>
    /// What a room can switch on or off: the perks, prizes, rewards and world events the administrator made, by id and name, and whether each is
    /// on in a room that changes nothing. This is what the room page lists; a host can only choose among these. No scripts, no room names.
    /// <c>bots</c> tells that a host may ask for bots in a private room, of which difficulties (docs/BOTS.md); a site that is not told offers none.
    /// <c>skills</c> tells how much a host may let skills count in a private room (docs/PROGRESSION.md); a site that is not told offers no choice.
    /// </summary>
    [HttpGet("toggles")]
    [AllowAnonymous]
    public IActionResult Toggles()
    {
        var current = store.Current;
        var config = current.Config;
        var events = config.WorldEvents;
        var perks = config.Perks.Perks.Select(perk => new { id = perk.Id, name = perk.Name, icon = perk.Icon, onByDefault = perk.Enabled && !perk.HasScript });
        var prizes = config.Prize.Definitions().Select(prize => new { id = prize.Id, name = prize.Name, color = prize.Color, onByDefault = prize.Enabled });
        var rewards = config.Rewards.Select(reward => new { id = reward.Id, name = reward.Name, onByDefault = true });
        var kinds = new (string Id, bool On, bool Intensity)[]
        {
            ("lightning", events.Lightning.Enabled, true), ("meteors", events.Meteors.Enabled, true), ("turret", events.Turret.Enabled, true), ("zone", events.Zone.Enabled, true),
            ("fruit_shower", events.FruitShower.Enabled, false), ("bounty", events.Bounty.Enabled, false), ("mine_field", events.Mines.Enabled, false),
            ("sugar_rush", events.SugarRush.Enabled, false), ("maze", events.Maze.Enabled, false), ("vault", events.Vault.Enabled, true),
        };
        // Custom events (docs/CUSTOM_EVENTS.md): only the Live ones are offered; Off and Trial ones are never named here.
        var custom = config.CustomEvents.Where(definition => definition.Status == CustomEventStatus.Live)
            .Select(definition => new { id = definition.Id, onByDefault = true, intensity = false, custom = true, name = definition.NameEn, namePt = definition.NamePt, icon = definition.Icon, colour = definition.Colour });
        return Json(new
        {
            revision = current.Revision,
            perksEnabled = config.Perks.Enabled,
            prizesEnabled = config.Prize.Enabled,
            worldEventsEnabled = events.Enabled,
            perks, prizes, rewards,
            events = kinds.Select(kind => (object)new { id = kind.Id, onByDefault = kind.On, intensity = kind.Intensity }).Concat(custom),
            bots = new { difficulties = BotDifficulties.Names, defaultDifficulty = "normal", max = Library.Commons.Game.Domain.Entities.RoomGameplay.MaxBots },
            skills = new { caps = SkillCaps, defaultCap = 1 },
        });
    }

    /// <summary>How much a host may let the skills of accounts count in a private room (docs/PROGRESSION.md): not at all, half, in full.</summary>
    private static readonly double[] SkillCaps = [0, 0.5, 1];

    private new JsonResult Json(object value) => new(value, GameplayConfig.Json);
}

/// <summary>The administrator's view of the gameplay config: read it and change it.</summary>
[Route("admin/gameplay")]
[ApiController]
[AdminAuth]
public class AdminGameplayController(IGameplayConfigStore store, CustomEventsAdmin? customEvents = null) : Controller
{
    /// <summary>
    /// The current config, the defaults to go back to, and the effects a perk can have. The owner-only groups are there for the owner only.
    /// <c>storedSections</c> names the sections a <see cref="Put"/> never changes (<see cref="GameplaySections.Stored"/>), so the page leaves them out of it.
    /// </summary>
    [HttpGet]
    public IActionResult Get() => Json(new
    {
        current = Shown(store.Current),
        defaults = IsOwner ? (object)GameplayConfig.Defaults : GameplaySections.WithoutOwnerOnly(GameplayConfig.Defaults),
        effects = Enum.GetNames<PerkEffect>(),
        // An owner-only group is named to the owner only, as it is shown: nothing anyone else is handed tells it exists.
        storedSections = GameplaySections.Stored.Where(section => IsOwner || !GameplaySections.OwnerOnly.Contains(section)).Select(section => section.Name),
    });

    /// <summary>Whether the caller is the owner (the site admin key, or an account with the owner role); a controller called outside a request is.</summary>
    private bool IsOwner => HttpContext is null || AdminAuth.IsOwner(HttpContext);

    /// <summary>The document as this caller may see it: whole for the owner, without the owner-only groups for anyone else.</summary>
    private object Shown(GameplayDocument document) => IsOwner ? document : GameplaySections.WithoutOwnerOnly(document);

    /// <summary>Whether a script would be accepted: the editor asks while the administrator writes. Nothing is saved.</summary>
    [HttpPost("check-script")]
    public async Task<IActionResult> CheckScript(CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(Request.Body);
        var script = await reader.ReadToEndAsync(cancellationToken);
        return Json(PerkScriptChecker.Check(script));
    }

    /// <summary>The most times a save that names no revision is tried again when another save lands between reading the config and saving it.</summary>
    private const int SaveAttempts = 5;

    /// <summary>
    /// Saves the whole config (the Gameplay tab): 200 with the document saved; 400 <c>{ error }</c>; 403 for a Live custom event by anyone but the owner;
    /// 409 <c>{ error: "revisionChanged", revision }</c> when <paramref name="expectedRevision"/> (the query, or <c>expectedRevision</c> in the body) is not
    /// the revision in force. The settings groups and the rule mechanics (<see cref="GameplaySections.Stored"/>) are never changed here: the stored ones
    /// are kept, read where the save happens, so nothing saved meanwhile through their own services is put back.
    /// </summary>
    [HttpPut]
    public async Task<IActionResult> Put([FromQuery] string? expectedRevision = null, CancellationToken cancellationToken = default)
    {
        GameplayConfig? config;
        HashSet<string> sent;
        string? bodyRevision = null;
        try
        {
            using var body = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
            var isObject = body.RootElement.ValueKind == JsonValueKind.Object;
            config = isObject ? body.RootElement.Deserialize<GameplayConfig>(GameplayConfig.Json) : null;
            sent = isObject ? body.RootElement.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
            if (isObject)
            {
                var revision = body.RootElement.EnumerateObject()
                    .FirstOrDefault(property => string.Equals(property.Name, ExpectedRevisionField, StringComparison.OrdinalIgnoreCase));
                if (revision.Value.ValueKind == JsonValueKind.String) bodyRevision = revision.Value.GetString();
            }
        }
        catch (JsonException)
        {
            return BadRequest(new { error = "That is not a valid gameplay config." });
        }
        if (config is null) return BadRequest(new { error = "The gameplay config is missing." });
        var wanted = !string.IsNullOrWhiteSpace(expectedRevision) ? expectedRevision : string.IsNullOrWhiteSpace(bodyRevision) ? null : bodyRevision;
        var hasCustomEvents = sent.Contains("customEvents");
        if (hasCustomEvents && customEvents is not null && !customEvents.MaySave(config.CustomEvents, new CustomEventActor(AdminAuth.IsOwner(HttpContext))))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "ownerOnly", message = "Only the owner (with the admin key) can put an event Live or change a Live one." });
        var received = config;
        GameplayDocument? saved = null;
        try
        {
            // Without a revision the save is made on the one in force, and tried again if another save lands in between: what it keeps is read inside.
            for (var attempt = 0; saved is null && attempt < (wanted is null ? SaveAttempts : 1); attempt++)
                saved = store.UpdateIf(wanted ?? store.Current.Revision, stored => Merged(received, stored, hasCustomEvents));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        return saved is null
            ? Conflict(new { error = "revisionChanged", revision = store.Current.Revision })
            : Json(Shown(saved));
    }

    /// <summary>The body field a <see cref="Put"/> may name its revision in, as <c>PATCH /admin/gameplay/settings</c> does.</summary>
    public const string ExpectedRevisionField = "expectedRevision";

    /// <summary>
    /// What a whole-config save makes of the config in force, <paramref name="stored"/>: what was sent, but the custom events when it says nothing of them
    /// (the Gameplay tab, an older page: they are edited on the Events tab), and always the stored settings groups and rule mechanics. Those change through
    /// GameSettingsService (the Rules tab) and RuleMechanicsAdmin (the Mechanics tab), which validate, log and push every change; a page that loaded the whole
    /// config before a change made there would otherwise put the old values back.
    /// </summary>
    internal static GameplayConfig Merged(GameplayConfig sent, GameplayConfig stored, bool hasCustomEvents)
    {
        var merged = hasCustomEvents ? sent : sent with { CustomEvents = stored.CustomEvents };
        return GameplaySections.Keep(merged, stored, GameplaySections.Stored);
    }

    private new JsonResult Json(object value) => new(value, GameplayConfig.Json);
}
