using System.Text.Json;
using System.Text.Json.Serialization;

namespace Application.Manager.Api.Accounts;

/// <summary>The sound part of the preferences.</summary>
public sealed class ControlSoundPreferences
{
    public bool Muted { get; set; }

    /// <summary>0 (silent) to 1 (full).</summary>
    public double Volume { get; set; } = 0.5;
}

/// <summary>The HUD part of the preferences.</summary>
public sealed class ControlHudPreferences
{
    /// <summary>Whether the details panel (controls, mouse aim, face control) is open in the game.</summary>
    public bool Details { get; set; }

    /// <summary>Whether the minimap is shown.</summary>
    public bool Minimap { get; set; } = true;
}

/// <summary>
/// How a player prefers to play (docs/ACCOUNTS.md, "Control preferences"): one small document for an account, so the way follows the player to another
/// device. Only what is the player's choice: nothing of the device (camera ids, calibration) is in it, and nobody but the owner is ever told it.
/// </summary>
public sealed class ControlPreferencesDocument
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>When the player last changed it, in milliseconds since 1970 (UTC), by the clock of the device. The newer one wins a conflict.</summary>
    public long UpdatedAt { get; set; }

    /// <summary>How the player steers: one of <see cref="ControlPreferenceRules.Steerings"/>.</summary>
    public string Steering { get; set; } = ControlPreferenceRules.Keyboard;

    /// <summary>The mode of face control, <c>head</c> or <c>eyes</c>, kept even while another way is chosen.</summary>
    public string FaceMode { get; set; } = ControlPreferenceRules.Head;

    public ControlSoundPreferences Sound { get; set; } = new();

    public ControlHudPreferences Hud { get; set; } = new();
}

public static class ControlPreferenceErrors
{
    /// <summary>The document is not one this manager understands (wrong shape, an unknown way, a number out of range).</summary>
    public const string Invalid = "invalidPreferences";

    /// <summary>The document is bigger than <see cref="ControlPreferenceRules.MaxBytes"/>.</summary>
    public const string TooLarge = "preferencesTooLarge";

    /// <summary>The preferences cannot be kept right now (for example the database has no table for them yet). The site works without them.</summary>
    public const string Unavailable = "preferencesUnavailable";
}

/// <summary>What a preferences document may hold, and how one that came in is checked and cleaned.</summary>
public static class ControlPreferenceRules
{
    public const string Keyboard = "keyboard";
    public const string Mouse = "mouse";
    public const string Head = "head";
    public const string Eyes = "eyes";

    /// <summary>The ways to steer, in the order they are told. Keyboard, controller and touch always work next to any of them.</summary>
    public static readonly IReadOnlyList<string> Steerings = [Keyboard, Mouse, Head, Eyes];

    /// <summary>The most a document may weigh as it arrives. A real one is about 150 bytes.</summary>
    public const int MaxBytes = 2048;

    /// <summary>A device clock this far ahead of the manager's is taken to be wrong, so a clock set to the year 3000 cannot win every conflict.</summary>
    public static readonly TimeSpan MaxClockAhead = TimeSpan.FromMinutes(10);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    /// <summary>
    /// The document as it will be kept, or null when it is not valid. Unknown fields are dropped; a missing part takes its default; a wrong type, an unknown way
    /// to steer, a volume out of 0 to 1, a version other than 1 or a time before 1970 is refused. A time in the future is cut back to <paramref name="now"/>.
    /// </summary>
    public static ControlPreferencesDocument? Check(JsonElement raw, DateTimeOffset now)
    {
        if (raw.ValueKind != JsonValueKind.Object) return null;
        if (!Integer(raw, "version", out var version) || version != ControlPreferencesDocument.CurrentVersion) return null;
        if (!Integer(raw, "updatedAt", out var updatedAt) || updatedAt < 0) return null;
        if (!Text(raw, "steering", Steerings, out var steering, required: true)) return null;
        if (!Text(raw, "faceMode", [Head, Eyes], out var faceMode, required: false)) return null;
        var document = new ControlPreferencesDocument
        {
            Version = ControlPreferencesDocument.CurrentVersion,
            UpdatedAt = Math.Min(updatedAt, now.Add(MaxClockAhead).ToUnixTimeMilliseconds()),
            Steering = steering!,
            // Steering with the face says which mode: the two cannot disagree.
            FaceMode = steering is Head or Eyes ? steering : faceMode ?? Head,
        };
        if (raw.TryGetProperty("sound", out var sound))
        {
            if (sound.ValueKind != JsonValueKind.Object) return null;
            if (!Flag(sound, "muted", out var muted) || !Number(sound, "volume", 0, 1, out var volume)) return null;
            document.Sound = new ControlSoundPreferences { Muted = muted ?? false, Volume = volume ?? 0.5 };
        }
        if (raw.TryGetProperty("hud", out var hud))
        {
            if (hud.ValueKind != JsonValueKind.Object) return null;
            if (!Flag(hud, "details", out var details) || !Flag(hud, "minimap", out var minimap)) return null;
            document.Hud = new ControlHudPreferences { Details = details ?? false, Minimap = minimap ?? true };
        }
        return document;
    }

    public static string Write(ControlPreferencesDocument document) => JsonSerializer.Serialize(document, Json);

    /// <summary>What was kept, read back; null when the text is not a document (which only a hand-edited row can be).</summary>
    public static ControlPreferencesDocument? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            using var parsed = JsonDocument.Parse(text);
            // What was kept already passed the check against the clock when it came in: no cut for the future now.
            return Check(parsed.RootElement, new DateTimeOffset(9000, 1, 1, 0, 0, 0, TimeSpan.Zero));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool Integer(JsonElement parent, string name, out long value)
    {
        value = 0;
        return parent.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.Number && found.TryGetInt64(out value);
    }

    private static bool Text(JsonElement parent, string name, IReadOnlyList<string> allowed, out string? value, bool required)
    {
        value = null;
        if (!parent.TryGetProperty(name, out var found)) return !required;
        if (found.ValueKind != JsonValueKind.String) return false;
        value = allowed.FirstOrDefault(option => option == found.GetString());
        return value is not null;
    }

    /// <summary>True when the field is absent (value stays null) or a boolean; false for anything else.</summary>
    private static bool Flag(JsonElement parent, string name, out bool? value)
    {
        value = null;
        if (!parent.TryGetProperty(name, out var found)) return true;
        if (found.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        value = found.GetBoolean();
        return true;
    }

    private static bool Number(JsonElement parent, string name, double min, double max, out double? value)
    {
        value = null;
        if (!parent.TryGetProperty(name, out var found)) return true;
        if (found.ValueKind != JsonValueKind.Number || !found.TryGetDouble(out var number) || double.IsNaN(number) || number < min || number > max) return false;
        value = number;
        return true;
    }
}

/// <summary>Where the preferences of accounts are kept: the database, or memory when there is none.</summary>
public interface IControlPreferenceStore
{
    /// <summary>What the account saved, or null.</summary>
    ControlPreferencesDocument? Get(Guid accountId);

    /// <summary>
    /// Keeps <paramref name="document"/> unless what is kept is newer (<see cref="ControlPreferencesDocument.UpdatedAt"/>): the newer one wins, and a tie
    /// takes the new one. Answers what is kept now. Throws when it cannot be saved, and then nothing changed.
    /// </summary>
    ControlPreferencesDocument Save(Guid accountId, ControlPreferencesDocument document);

    /// <summary>How each account steers, for the summary. Not for anyone to read one by one.</summary>
    IReadOnlyList<(Guid AccountId, string Steering)> Steerings();
}

/// <summary>Preferences in memory, gone at restart: what a manager without a database has.</summary>
public sealed class MemoryControlPreferenceStore : IControlPreferenceStore
{
    private readonly Dictionary<Guid, ControlPreferencesDocument> _kept = [];
    private readonly object _lock = new();

    public ControlPreferencesDocument? Get(Guid accountId)
    {
        lock (_lock) return _kept.TryGetValue(accountId, out var found) ? Copy(found) : null;
    }

    public ControlPreferencesDocument Save(Guid accountId, ControlPreferencesDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        lock (_lock)
        {
            if (_kept.TryGetValue(accountId, out var kept) && kept.UpdatedAt > document.UpdatedAt) return Copy(kept);
            _kept[accountId] = Copy(document);
            return Copy(document);
        }
    }

    public IReadOnlyList<(Guid AccountId, string Steering)> Steerings()
    {
        lock (_lock) return _kept.Select(pair => (pair.Key, pair.Value.Steering)).ToList();
    }

    private static ControlPreferencesDocument Copy(ControlPreferencesDocument document)
        => ControlPreferenceRules.Read(ControlPreferenceRules.Write(document)) ?? document;
}

/// <summary>What the summary tells: how many accounts steer each way, or null where there are fewer than <see cref="ControlPreferenceService.SmallGroup"/>.</summary>
public sealed record SteeringSummary(IReadOnlyDictionary<string, int?> Counts);

/// <summary>
/// The control preferences of accounts: read mine, save mine, and one aggregate for the owner. A store that cannot answer (a database without the table)
/// never throws out of here: reading finds nothing, saving says <see cref="ControlPreferenceErrors.Unavailable"/>, and the site goes on with the device's own.
/// </summary>
public sealed class ControlPreferenceService
{
    /// <summary>A group smaller than this is not counted in the summary, so nobody is singled out by it.</summary>
    public const int SmallGroup = 5;

    private readonly IControlPreferenceStore _store;
    private readonly IAccountStore _accounts;
    private readonly TimeProvider _time;
    private readonly ILogger<ControlPreferenceService>? _logger;

    public ControlPreferenceService(IControlPreferenceStore store, IAccountStore accounts, TimeProvider? time = null, ILogger<ControlPreferenceService>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(accounts);
        _store = store;
        _accounts = accounts;
        _time = time ?? TimeProvider.System;
        _logger = logger;
    }

    /// <summary>What the account saved; null when nothing, and also when the store cannot answer.</summary>
    public ControlPreferencesDocument? Read(Guid accountId)
    {
        try
        {
            return _store.Get(accountId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(exception, "Control preferences could not be read; the site goes on without them");
            return null;
        }
    }

    /// <summary>
    /// Checks and keeps the document. Answers what is kept: the new document, or the one already there when it is newer. Fails with one of
    /// <see cref="ControlPreferenceErrors"/>.
    /// </summary>
    public AccountResult<ControlPreferencesDocument> Save(Guid accountId, JsonElement raw)
    {
        if (raw.ValueKind != JsonValueKind.Object || raw.GetRawText().Length > ControlPreferenceRules.MaxBytes)
            return AccountResult<ControlPreferencesDocument>.Failure(raw.ValueKind == JsonValueKind.Object ? ControlPreferenceErrors.TooLarge : ControlPreferenceErrors.Invalid);
        if (ControlPreferenceRules.Check(raw, _time.GetUtcNow()) is not { } document)
            return AccountResult<ControlPreferencesDocument>.Failure(ControlPreferenceErrors.Invalid);
        try
        {
            return AccountResult<ControlPreferencesDocument>.Success(_store.Save(accountId, document));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(exception, "Control preferences could not be saved; the site goes on without them");
            return AccountResult<ControlPreferencesDocument>.Failure(ControlPreferenceErrors.Unavailable);
        }
    }

    /// <summary>
    /// How many accounts steer each way. Only counts: no name, and a group of fewer than <see cref="SmallGroup"/> (but more than none) is null. There is no
    /// total, which would give away the sum of the groups left out. Accounts of bot snakes never count, and have no preferences anyway. Null when the store cannot answer.
    /// </summary>
    public SteeringSummary? Summary()
    {
        IReadOnlyList<(Guid AccountId, string Steering)> all;
        try
        {
            all = _store.Steerings();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger?.LogWarning(exception, "Control preferences could not be counted");
            return null;
        }
        var people = all.Where(entry => _accounts.Find(entry.AccountId) is { IsBot: false }).ToList();
        var counts = new Dictionary<string, int?>();
        foreach (var way in ControlPreferenceRules.Steerings)
        {
            var count = people.Count(entry => entry.Steering == way);
            counts[way] = count is 0 or >= SmallGroup ? count : null;
        }
        return new SteeringSummary(counts);
    }
}
