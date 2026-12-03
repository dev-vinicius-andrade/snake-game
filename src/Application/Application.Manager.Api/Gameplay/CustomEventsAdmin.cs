using Application.Manager.Api.Rooms;
using Domain.Game.Rules;

namespace Application.Manager.Api.Gameplay;

/// <summary>What an administrator's action on custom events came to.</summary>
public enum CustomEventOutcome
{
    Done,
    NotFound,
    /// <summary>The recipe would not be accepted: see <see cref="CustomEventResult.Problems"/>.</summary>
    Invalid,
    /// <summary>Putting an event Live, or changing a Live one, is for the owner (a request with the admin key).</summary>
    OwnerOnly,
    /// <summary>Start now: the event cannot start in that room just now.</summary>
    NotNow,
    ServerUnreachable
}

/// <summary>The outcome, the recipe as it now stands (when there is one), and the reasons a recipe was refused, in plain words.</summary>
public sealed record CustomEventResult(CustomEventOutcome Outcome, CustomEventDefinition? Event = null, IReadOnlyList<string>? Problems = null)
{
    public IReadOnlyList<string> Reasons => Problems ?? [];
}

/// <summary>A recipe as the admin list shows it: the recipe, and what it costs.</summary>
public sealed record CustomEventListing(CustomEventDefinition Event, CustomEventCost Cost);

/// <summary>Who is asking: any administrator, or the owner, who alone may put an event Live (docs/CUSTOM_EVENTS.md, Decided).</summary>
public sealed record CustomEventActor(bool IsOwner);

/// <summary>
/// Everything an administrator can do with custom events (docs/CUSTOM_EVENTS.md): list, read, create or edit, set the status, delete, check
/// and start one now in a room. The admin page's endpoints go through it, and so must any other tool (an MCP tool) later, so the rules hold
/// in one place: every save is checked as the whole gameplay config is, and only the owner puts an event Live or changes a Live one.
/// </summary>
public sealed class CustomEventsAdmin(IGameplayConfigStore store, RoomAdminService? rooms = null)
{
    private readonly object _lock = new();

    public IReadOnlyList<CustomEventListing> List()
        => store.Current.Config.CustomEvents.Select(definition => new CustomEventListing(definition, CustomEventRules.CostOf(definition))).ToList();

    public CustomEventDefinition? Get(string id) => Find(store.Current.Config.CustomEvents, id);

    /// <summary>The reasons the recipe would be refused if saved now, in plain words; none when it would be accepted. Nothing is saved.</summary>
    public IReadOnlyList<string> Check(CustomEventDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var others = store.Current.Config.CustomEvents.Where(other => !SameId(other.Id, definition.Id)).Append(definition).ToList();
        return CustomEventRules.Problems(definition).Concat(CustomEventRules.Problems(others).Where(problem => problem.StartsWith("There may be"))).Distinct().ToList();
    }

    /// <summary>Creates the recipe, or replaces the one with its id. Checked first; only the owner may save it Live or change a Live one.</summary>
    public CustomEventResult Save(CustomEventDefinition definition, CustomEventActor actor)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(actor);
        lock (_lock)
        {
            return Commit(current =>
            {
                var index = current.FindIndex(other => SameId(other.Id, definition.Id));
                var next = current.ToList();
                if (index >= 0) next[index] = definition;
                else next.Add(definition);
                return next;
            }, actor, definition.Id);
        }
    }

    /// <summary>Sets Off, Trial or Live. Taking one off Live is for any administrator; putting one Live is the owner's.</summary>
    public CustomEventResult SetStatus(string id, CustomEventStatus status, CustomEventActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        lock (_lock)
        {
            var found = Find(store.Current.Config.CustomEvents, id);
            if (found is null) return new CustomEventResult(CustomEventOutcome.NotFound);
            return Commit(current =>
            {
                var index = current.FindIndex(other => SameId(other.Id, id));
                // Deleted in between (not through this service, which holds the lock): nothing to set.
                if (index < 0) return null;
                var next = current.ToList();
                next[index] = next[index] with { Status = status };
                return next;
            }, actor, found.Id);
        }
    }

    /// <summary>Removes the recipe; a game server ends it at once where it runs.</summary>
    public CustomEventResult Delete(string id)
    {
        lock (_lock)
        {
            for (var attempt = 0; attempt < SaveAttempts; attempt++)
            {
                var document = store.Current;
                var current = document.Config.CustomEvents;
                if (Find(current, id) is null) return new CustomEventResult(CustomEventOutcome.NotFound);
                var next = current.Where(other => !SameId(other.Id, id)).ToList();
                if (store.UpdateIf(document.Revision, config => config with { CustomEvents = next }) is not null) return new CustomEventResult(CustomEventOutcome.Done);
            }
            return new CustomEventResult(CustomEventOutcome.Invalid, Problems: [Busy]);
        }
    }

    /// <summary>
    /// The most times a change is worked out again when another save (the Rules tab, a rule mechanic, the MCP server) lands between reading the config and
    /// saving it: each save is made on the revision it was worked out on, so nothing saved meanwhile is put back.
    /// </summary>
    private const int SaveAttempts = 5;

    private const string Busy = "The gameplay config kept changing while the custom events were being saved; nothing was saved.";

    /// <summary>
    /// Starts the event in the room now ("Start now"), for trying it: it must be on in the room (a Trial one switched on there with
    /// <c>event:&lt;id&gt;</c>), somebody in it, not going already. The room's game server decides.
    /// </summary>
    public async Task<CustomEventResult> StartNowAsync(string id, Guid roomId, CancellationToken cancellationToken = default)
    {
        if (Get(id) is null || rooms is null) return new CustomEventResult(CustomEventOutcome.NotFound);
        return await rooms.TriggerAsync(roomId, CustomEventRules.TriggerPrefix + id, cancellationToken) switch
        {
            AdminRoomResult.Done => new CustomEventResult(CustomEventOutcome.Done),
            AdminRoomResult.NotFound => new CustomEventResult(CustomEventOutcome.NotFound),
            AdminRoomResult.Refused => new CustomEventResult(CustomEventOutcome.NotNow),
            _ => new CustomEventResult(CustomEventOutcome.ServerUnreachable)
        };
    }

    /// <summary>
    /// Whether a whole gameplay config may be saved by this actor as far as custom events go: the Live ones it changes are the owner's. The
    /// gameplay save calls this so the rule holds there too.
    /// </summary>
    public bool MaySave(IReadOnlyList<CustomEventDefinition> next, CustomEventActor actor)
        => actor.IsOwner || CustomEventRules.LiveChanges(store.Current.Config.CustomEvents, next).Count == 0;

    /// <summary>
    /// Works <paramref name="change"/> out of the custom events in force (null: there is nothing to change any more) and saves it on the revision it was
    /// worked out on; again, from the new config, when another save landed in between.
    /// </summary>
    private CustomEventResult Commit(Func<List<CustomEventDefinition>, List<CustomEventDefinition>?> change, CustomEventActor actor, string id)
    {
        for (var attempt = 0; attempt < SaveAttempts; attempt++)
        {
            var document = store.Current;
            var current = document.Config.CustomEvents;
            var next = change(current);
            if (next is null) return new CustomEventResult(CustomEventOutcome.NotFound);
            if (!actor.IsOwner && CustomEventRules.LiveChanges(current, next).Count > 0) return new CustomEventResult(CustomEventOutcome.OwnerOnly);
            var problems = CustomEventRules.Problems(next);
            if (problems.Count > 0) return new CustomEventResult(CustomEventOutcome.Invalid, Problems: problems);
            try
            {
                var saved = store.UpdateIf(document.Revision, config => config with { CustomEvents = next });
                if (saved is not null) return new CustomEventResult(CustomEventOutcome.Done, Find(saved.Config.CustomEvents, id));
            }
            catch (ArgumentException exception)
            {
                return new CustomEventResult(CustomEventOutcome.Invalid, Problems: exception is CustomEventInvalidException invalid ? invalid.Problems : [exception.Message]);
            }
        }
        return new CustomEventResult(CustomEventOutcome.Invalid, Problems: [Busy]);
    }

    private static CustomEventDefinition? Find(IEnumerable<CustomEventDefinition> events, string id) => events.FirstOrDefault(other => SameId(other.Id, id));

    private static bool SameId(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
