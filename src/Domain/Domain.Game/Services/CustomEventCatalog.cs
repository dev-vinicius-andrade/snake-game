using System.Collections.Concurrent;
using Domain.Game.Rules;

namespace Domain.Game.Services;

/// <summary>
/// The custom events this game server runs (docs/CUSTOM_EVENTS.md): the recipes of the config revision in force, and those it switched off
/// because they failed <see cref="CustomEventLimits.FailuresToSwitchOff"/> times in a row (counted across the rooms of the server). A new
/// revision brings every recipe back.
/// </summary>
public sealed class CustomEventCatalog
{
    private volatile IReadOnlyList<CustomEventDefinition> _events = [];
    private readonly ConcurrentDictionary<string, int> _failures = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _switchedOff = new(StringComparer.OrdinalIgnoreCase);

    public CustomEventCatalog(IReadOnlyList<CustomEventDefinition>? events = null)
    {
        if (events is not null) Reconfigure(events);
    }

    /// <summary>The recipes in force, whatever their status.</summary>
    public IReadOnlyList<CustomEventDefinition> Events => _events;

    /// <summary>Takes the recipes of a new config revision; ones that do not hold up are refused whole and the old ones stay.</summary>
    public void Reconfigure(IReadOnlyList<CustomEventDefinition> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        CustomEventRules.EnsureValid(events);
        _events = events.ToArray();
        _failures.Clear();
        _switchedOff.Clear();
    }

    public CustomEventDefinition? Find(string id)
        => _events.FirstOrDefault(definition => string.Equals(definition.Id, id, StringComparison.OrdinalIgnoreCase));

    public bool IsSwitchedOff(string id) => _switchedOff.ContainsKey(id);

    /// <summary>The recipes switched off by this server and why, until the next revision.</summary>
    public IReadOnlyDictionary<string, string> SwitchedOff => _switchedOff;

    /// <summary>Counts a failure of the recipe. True when it is the one that switches it off.</summary>
    public bool Failed(string id, string reason)
    {
        var count = _failures.AddOrUpdate(id, 1, (_, before) => before + 1);
        if (count < CustomEventLimits.FailuresToSwitchOff) return false;
        return _switchedOff.TryAdd(id, reason);
    }

    /// <summary>The recipe ran to its end: its failures were not in a row.</summary>
    public void Succeeded(string id) => _failures.TryRemove(id, out _);
}
