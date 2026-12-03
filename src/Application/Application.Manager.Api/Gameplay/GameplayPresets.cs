using System.Text.Json;

namespace Application.Manager.Api.Gameplay;

/// <summary>
/// A named snapshot of the game settings (docs/GAME_SETTINGS.md, presets): every value its maker could see, by key, as JSON values (numbers, true / false, a
/// formula's text). <see cref="CreatedBy"/> is who saved it as the change log names people (<c>owner</c>, <c>admin</c>, an MCP key's label), never an account.
/// </summary>
public sealed record GameplayPreset(string Name, IReadOnlyDictionary<string, JsonElement> Values, string CreatedBy, DateTimeOffset CreatedAt);

/// <summary>How saving a preset ended.</summary>
public enum PresetSaveStatus
{
    Saved,

    /// <summary>A preset of that name (any case) is there and replacing it was not asked for. Nothing was saved.</summary>
    Exists,

    /// <summary>There are <see cref="GameplayPresetRules.MaxPresets"/> already. Nothing was saved.</summary>
    Full,

    /// <summary>Presets are not kept here (<see cref="IGameplayPresetStore.Unavailable"/> says why). Nothing was saved.</summary>
    NotKept,

    /// <summary>The name cannot be a preset's (<see cref="GameplayPresetRules.Check"/>). Nothing was saved.</summary>
    Invalid,

    /// <summary>The preset to replace holds values only the owner sees, and the caller is not the owner: only the owner replaces it. Nothing was saved.</summary>
    OwnerOnly,
}

/// <summary>How deleting a preset ended.</summary>
public enum PresetDeleteResult
{
    Deleted,

    /// <summary>There is no preset of that name.</summary>
    NotFound,

    /// <summary>The preset holds values only the owner sees, and the caller is not the owner: only the owner deletes it. Nothing was deleted.</summary>
    OwnerOnly,
}

/// <summary>
/// Where the presets are kept: the table <c>gameplay_presets</c> with a database, else memory. Names are unique without regard to case. A database that lacks
/// the table (the migration <c>GameplayPresets</c> not applied yet) lists none and refuses to save, with <see cref="Unavailable"/> saying why; nothing else breaks.
/// </summary>
public interface IGameplayPresetStore
{
    /// <summary>Null when presets are kept; else why not, in plain words.</summary>
    string? Unavailable { get; }

    /// <summary>Every preset, by name.</summary>
    IReadOnlyList<GameplayPreset> List();

    /// <summary>The preset of that name, any case; null when there is none.</summary>
    GameplayPreset? Get(string name);

    /// <summary>Saves <paramref name="preset"/>; one of the same name (any case) is replaced only when <paramref name="replace"/>.</summary>
    PresetSaveStatus Save(GameplayPreset preset, bool replace);

    /// <summary>Deletes the preset of that name, any case; false when there was none.</summary>
    bool Delete(string name);
}

/// <summary>What a preset name may be, and how many presets there may be.</summary>
public static class GameplayPresetRules
{
    public const int MaxName = 64;
    public const int MaxPresets = 100;

    /// <summary>The name trimmed when it may be one (1 to <see cref="MaxName"/> letters, digits, spaces, <c>- _ .</c>); else null and why.</summary>
    public static (string? Name, string? Error) Check(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) return (null, "Give the preset a name.");
        if (trimmed.Length > MaxName) return (null, $"A preset's name is at most {MaxName} characters.");
        if (!trimmed.All(character => char.IsLetterOrDigit(character) || character is ' ' or '-' or '_' or '.'))
            return (null, "A preset's name has letters, digits, spaces, - _ and . only.");
        return (trimmed, null);
    }
}

/// <summary>The presets in memory, for a manager without a database: kept until it stops.</summary>
public sealed class InMemoryGameplayPresetStore : IGameplayPresetStore
{
    private readonly object _lock = new();
    private readonly Dictionary<string, GameplayPreset> _presets = new(StringComparer.OrdinalIgnoreCase);

    public string? Unavailable => null;

    public IReadOnlyList<GameplayPreset> List()
    {
        lock (_lock) return _presets.Values.OrderBy(preset => preset.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public GameplayPreset? Get(string name)
    {
        lock (_lock) return _presets.GetValueOrDefault(name.Trim());
    }

    public PresetSaveStatus Save(GameplayPreset preset, bool replace)
    {
        ArgumentNullException.ThrowIfNull(preset);
        lock (_lock)
        {
            var exists = _presets.ContainsKey(preset.Name);
            if (exists && !replace) return PresetSaveStatus.Exists;
            if (!exists && _presets.Count >= GameplayPresetRules.MaxPresets) return PresetSaveStatus.Full;
            _presets.Remove(preset.Name);
            _presets[preset.Name] = preset;
            return PresetSaveStatus.Saved;
        }
    }

    public bool Delete(string name)
    {
        lock (_lock) return _presets.Remove(name.Trim());
    }
}
