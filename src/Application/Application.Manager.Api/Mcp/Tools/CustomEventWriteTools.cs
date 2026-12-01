using System.ComponentModel;
using System.Text.Json;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Rules;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// Makes, changes, tries and deletes custom events (docs/CUSTOM_EVENTS.md). Everything goes through <see cref="CustomEventsAdmin"/>, the one service behind the admin page,
/// as an administrator that is not the owner (<see cref="McpCustomEventWrites.Actor"/>): an MCP key never puts an event Live nor changes a Live one. Every tool but the
/// check takes two calls; see <see cref="McpCustomEventWrites"/>.
/// </summary>
[McpServerToolType]
[McpWriteTools]
public sealed class CustomEventWriteTools(McpCustomEventWrites writes, CustomEventsAdmin events, RoomRegistry registry, IHttpContextAccessor http)
{
    private const string OwnerOnlyNote = "Putting an event Live, or changing one that is Live, is for the owner alone: the MCP admin key is not the owner, so it is refused.";

    private McpAccess? Caller => McpCaller.Of(http.HttpContext?.RequestServices);

    [McpServerTool(Name = "check_custom_event", Destructive = false, Idempotent = true, ReadOnly = true, OpenWorld = false)]
    [Description("Checks a custom event recipe with the game's own rules and changes nothing, so unlike the write tools it takes one call, not two calls. Answers whether it would be accepted "
                 + "(valid), every reason it would be refused in plain words (problems), and what it costs (objects alive at once, snapshot bytes, danger). Read custom_event_options first for "
                 + "what a recipe is made of. A field a recipe does not have is refused, not ignored. " + McpDescriptions.Data)]
    public CallToolResult CheckCustomEvent([Description(RecipeParameter)] Dictionary<string, JsonElement> recipe)
    {
        if (Caller is not { IsAdmin: true }) return McpResults.Error(McpResults.NeedsAdmin);
        var (read, error) = CustomEventParts.Parse(recipe);
        if (read is null) return McpResults.Error(error! + " Nothing was changed.");
        var problems = events.Check(read);
        return McpResults.Ok(new
        {
            valid = problems.Count == 0,
            problems,
            cost = CustomEventRules.CostOf(read),
            note = read.Status == CustomEventStatus.Live ? OwnerOnlyNote : null,
        });
    }

    [McpServerTool(Name = "save_custom_event", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Makes a custom event, or replaces the one with the same id (the whole recipe is sent, as custom_event gives it). Check it with check_custom_event first. "
                 + "An event made here is Off or Trial: " + OwnerOnlyNote + " The summary of the first call says what the event is (its name, where, how long, each effect) or, for a change, "
                 + "each changed field from old to new. " + McpDescriptions.TwoCalls + " The recipe holds names and texts: " + McpDescriptions.Data)]
    public async Task<CallToolResult> SaveCustomEvent(
        [Description(RecipeParameter)] Dictionary<string, JsonElement> recipe,
        [Description(McpDescriptions.Confirm)] string? confirm = null,
        CancellationToken cancellationToken = default)
    {
        var (read, error) = CustomEventParts.Parse(recipe);
        if (read is null) return McpResults.Error(error! + " Nothing was changed.");
        return await writes.RunAsync(Caller, "save_custom_event", new { recipe = CustomEventParts.Canonical(read) }, confirm, admin =>
        {
            var current = admin.Get(read.Id);
            var next = admin.List().Select(listing => listing.Event).Where(other => !string.Equals(other.Id, read.Id, StringComparison.OrdinalIgnoreCase)).Append(read).ToList();
            if (!admin.MaySave(next, McpCustomEventWrites.Actor)) return CustomEventPlan.Refused(McpCustomEventWrites.OwnerOnlyMessage);
            var problems = admin.Check(read);
            if (problems.Count > 0) return CustomEventPlan.Refused($"The event was refused: {string.Join(" ", problems)}");
            var lines = current is null ? CustomEventParts.DescribeNew(read) : CustomEventParts.Differences(current, read);
            return new CustomEventPlan(lines, (service, _) => Task.FromResult(service.Save(read, McpCustomEventWrites.Actor)));
        }, cancellationToken);
    }

    [McpServerTool(Name = "set_custom_event_status", Destructive = false, Idempotent = true, ReadOnly = false, OpenWorld = false)]
    [Description("Sets a custom event Off (a draft, runs nowhere), Trial (runs only in rooms where it is switched on) or takes it off Live. Setting Live is refused: " + OwnerOnlyNote + " "
                 + McpDescriptions.TwoCalls)]
    public async Task<CallToolResult> SetCustomEventStatus(
        [Description("The id of the event, as custom_events lists it.")] string id,
        [Description("off or trial. (live is the owner's.)")] string status,
        [Description(McpDescriptions.Confirm)] string? confirm = null,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<CustomEventStatus>(status?.Trim(), ignoreCase: true, out var wanted) || !Enum.IsDefined(wanted) || int.TryParse(status, out _))
            return McpResults.Error("The status is off, trial or live. Nothing was changed.");
        return await writes.RunAsync(Caller, "set_custom_event_status", new { id = (id ?? "").Trim().ToLowerInvariant(), status = wanted.ToString() }, confirm, admin =>
        {
            if (admin.Get(id ?? "") is not { } found) return CustomEventPlan.Refused(Missing(admin, id));
            if (found.Status == wanted) return CustomEventPlan.Nothing;
            var next = admin.List().Select(listing => listing.Event).Select(other => ReferenceEquals(other, found) ? found with { Status = wanted } : other).ToList();
            if (!admin.MaySave(next, McpCustomEventWrites.Actor)) return CustomEventPlan.Refused(McpCustomEventWrites.OwnerOnlyMessage);
            var lines = new List<string> { $"Event '{found.Id}': status from {found.Status} to {wanted}.", CustomEventParts.StatusMeaning(wanted) switch { var meaning => $"{char.ToUpperInvariant(meaning[0])}{meaning[1..]}." } };
            if (found.Status == CustomEventStatus.Live) lines.Add("It stops running at once in the rooms where it runs for everyone.");
            return new CustomEventPlan(lines, (service, _) => Task.FromResult(service.SetStatus(found.Id, wanted, McpCustomEventWrites.Actor)));
        }, cancellationToken);
    }

    [McpServerTool(Name = "delete_custom_event", Destructive = true, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Deletes a custom event for good: its recipe is gone and a game server ends it at once where it runs. It cannot be undone (the recipe would have to be saved again). "
                 + McpDescriptions.TwoCalls)]
    public async Task<CallToolResult> DeleteCustomEvent(
        [Description("The id of the event, as custom_events lists it.")] string id,
        [Description(McpDescriptions.Confirm)] string? confirm = null,
        CancellationToken cancellationToken = default)
        => await writes.RunAsync(Caller, "delete_custom_event", new { id = (id ?? "").Trim().ToLowerInvariant() }, confirm, admin =>
        {
            if (admin.Get(id ?? "") is not { } found) return CustomEventPlan.Refused(Missing(admin, id));
            var lines = new List<string> { $"Delete custom event '{found.NameEn}' (id {found.Id}), status {found.Status}, with its {found.Effects.Count} effect(s)." };
            if (found.Enabled) lines.Add("It ends at once where it runs. This cannot be undone: the recipe is gone.");
            else lines.Add("This cannot be undone: the recipe is gone.");
            return new CustomEventPlan(lines, (service, _) => Task.FromResult(service.Delete(found.Id)));
        }, cancellationToken);

    [McpServerTool(Name = "start_custom_event", Destructive = false, Idempotent = false, ReadOnly = false, OpenWorld = false)]
    [Description("Starts a custom event now in one room, to try it. The room is taken by the id the rooms tool gives (public and private rooms), or by the name of a public room; "
                 + "a private room is never taken by name or code. The event must be on in the room (a Trial one switched on there as event:<id>), somebody must be in it, and it must "
                 + "not be going already: the room's game server decides, and a refusal is told in plain words. " + McpDescriptions.TwoCalls)]
    public async Task<CallToolResult> StartCustomEvent(
        [Description("The id of the event, as custom_events lists it.")] string id,
        [Description("The room: its id from the rooms tool, or the name of a public room.")] string room,
        [Description(McpDescriptions.Confirm)] string? confirm = null,
        CancellationToken cancellationToken = default)
    {
        var target = Find(room);
        if (target is null)
            return McpResults.Error("No open room has that id or name. Read the rooms tool: a public room is taken by its name or its id, a private room by its id only. Nothing was started.");
        var roomId = target.Summary.Id;
        return await writes.RunAsync(Caller, "start_custom_event", new { id = (id ?? "").Trim().ToLowerInvariant(), room = roomId }, confirm, admin =>
        {
            if (admin.Get(id ?? "") is not { } found) return CustomEventPlan.Refused(Missing(admin, id));
            if (found.Status == CustomEventStatus.Off)
                return CustomEventPlan.Refused($"The event '{found.NameEn}' is Off, so it never runs. Set it to Trial with set_custom_event_status, switch it on in the room (event:{found.Id}), then start it.");
            var where = target.Summary.IsPrivate ? "a private room" : $"the public room '{target.Summary.Name}'";
            var snakes = Math.Max(0, target.Summary.Snakes ?? target.Summary.Players);
            var lines = new List<string>
            {
                $"Start the event '{found.NameEn}' (id {found.Id}, {found.Status}) now in {where}, where {snakes} {(snakes == 1 ? "snake is" : "snakes are")} playing.",
                found.Status == CustomEventStatus.Trial
                    ? $"It starts at the next frame, whatever number of players it asks for, but a Trial event runs there only if the room has it switched on (event:{found.Id})."
                    : "It starts at the next frame, whatever number of players it asks for, unless the room switched it off.",
            };
            return new CustomEventPlan(lines, (service, token) => service.StartNowAsync(found.Id, roomId, token));
        }, cancellationToken);
    }

    private const string RecipeParameter = "The whole recipe: field name to value, by the names custom_event_options lists (camel case; enums by name, for example block FoodRain). "
                                           + "Needs at least id, nameEn and effects. Left out, a field has its default; a status left out is Off.";

    private static string Missing(CustomEventsAdmin admin, string? id)
        => $"There is no custom event '{(id is { Length: > 64 } ? id[..64] + "..." : id)}'. They are: {string.Join(", ", admin.List().Select(listing => listing.Event.Id).DefaultIfEmpty("none made yet"))}.";

    /// <summary>The room by the id the rooms tool gives, or by the name of a public room (never by the name or the code of a private one).</summary>
    private RegisteredRoom? Find(string? room)
    {
        if (string.IsNullOrWhiteSpace(room)) return null;
        if (Guid.TryParse(room.Trim(), out var id)) return registry.Get(id);
        var named = registry.List().Where(candidate => !candidate.Summary.IsPrivate && string.Equals(candidate.Summary.Name, room.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return named.Count == 1 ? named[0] : null;
    }
}
