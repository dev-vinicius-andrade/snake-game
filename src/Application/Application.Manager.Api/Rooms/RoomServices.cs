using System.Security.Cryptography;
using System.Text;
using Application.Manager.Api.Gameplay;
using Library.Commons.Game.Domain.Entities;
using Library.Commons.Game.Domain.Entities.Eventbus.Payloads;

namespace Application.Manager.Api.Rooms;

/// <summary>Short invite codes that are easy to read out loud: no 0, O, 1, I or L.</summary>
public sealed class InviteCodeGenerator(Random? random = null)
{
    public const int Length = 6;
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int Attempts = 50;
    private readonly Random _random = random ?? Random.Shared;

    public string Generate(Func<string, bool> isTaken)
    {
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var code = string.Create(Length, _random, (span, rng) =>
            {
                for (var i = 0; i < span.Length; i++) span[i] = Alphabet[rng.Next(Alphabet.Length)];
            });
            if (!isTaken(code)) return code;
        }
        throw new InvalidOperationException("No free invite code was found.");
    }
}

public static class AdminKeyValidator
{
    /// <summary>True when the key is one of the configured keys. Nothing configured means nobody is an admin.</summary>
    public static bool IsValid(IReadOnlyCollection<string>? configuredKeys, string? provided)
    {
        if (string.IsNullOrEmpty(provided) || configuredKeys is null) return false;
        var bytes = Encoding.UTF8.GetBytes(provided);
        return configuredKeys.Where(key => !string.IsNullOrEmpty(key)).Any(key => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), bytes));
    }
}

public interface IRoomCreatePublisher
{
    void Publish(RoomCreatePayload payload);
}

public sealed record RoomCreationResult(bool Success, string? Code = null, string? Error = null);

/// <summary>
/// Validates what a host asked for, picks an invite code and asks the game servers to make the room. A host (no sign-in) may switch <b>on</b> only what
/// <c>GET /gameplay/toggles</c> offers: of the events, the built-in ones and the Live custom events, and no rule mechanic; any other <c>event:</c> or
/// <c>rule:</c> toggle set to on is dropped, so a Trial one runs only where an administrator switched it on (docs/CUSTOM_EVENTS.md, Off / Trial / Live).
/// Switching one off is always kept. Without <paramref name="config"/> no custom event is switched on.
/// </summary>
public sealed class RoomCreationService(RoomRegistry registry, InviteCodeGenerator codes, IRoomCreatePublisher publisher, IGameplayConfigStore? config = null)
{
    public const int MaxNameLength = 32;
    public const int MaxPlayersLimit = 64;

    /// <summary>The most single things (perks, prizes, rewards, events) one host can switch in a room; the rest of the choices are dropped.</summary>
    public const int MaxToggles = 64;
    private const int MinPlayersWhenSet = 2;

    public RoomCreationResult Request(string? requesterId, string? name, int maxPlayers, IReadOnlyDictionary<string, string>? gameplay = null)
    {
        if (string.IsNullOrWhiteSpace(requesterId)) return new RoomCreationResult(false, Error: "missingConnection");
        var code = codes.Generate(registry.IsCodeTaken);
        try
        {
            publisher.Publish(new RoomCreatePayload { RequesterId = requesterId, Name = CleanName(name), Code = code, MaxPlayers = LimitPlayers(maxPlayers), Gameplay = OfferedOnly(RoomGameplay.FromMap(Capped(gameplay))) });
        }
        catch (Exception)
        {
            return new RoomCreationResult(false, Error: "unavailable");
        }
        return new RoomCreationResult(true, code);
    }

    /// <summary>The host's choices without a toggle that switches on what a host is not offered (a rule mechanic, a Trial, Off or unknown event).</summary>
    private RoomGameplay OfferedOnly(RoomGameplay chosen)
    {
        var refused = chosen.Toggles.Where(pair => pair.Value && !MayHostSwitchOn(pair.Key)).Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        return refused.Count == 0 ? chosen : chosen with { Toggles = chosen.Toggles.Where(pair => !refused.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value) };
    }

    /// <summary>Whether a host may switch on the toggle <c>kind:id</c> (<see cref="RoomGameplay.ToggleKey"/>, the kind already in its known spelling).</summary>
    private bool MayHostSwitchOn(string key)
    {
        var split = key.IndexOf(':');
        var kind = key[..split];
        var id = key[(split + 1)..];
        if (kind == Domain.Game.Rules.RuleMechanicRules.ToggleKind) return false;
        if (kind != "event") return true;
        if (Mcp.GameplayParts.EventIds.Contains(id, StringComparer.Ordinal)) return true;
        return config?.Current.Config.CustomEvents.Any(definition => definition.Status == Domain.Game.Rules.CustomEventStatus.Live && string.Equals(definition.Id, id, StringComparison.Ordinal)) == true;
    }

    private static IReadOnlyDictionary<string, string>? Capped(IReadOnlyDictionary<string, string>? gameplay)
    {
        if (gameplay is null) return null;
        var toggles = gameplay.Where(pair => pair.Key.Contains(':')).ToList();
        return toggles.Count <= MaxToggles ? gameplay : gameplay.Except(toggles.Skip(MaxToggles)).ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    private static string? CleanName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        return trimmed.Length > MaxNameLength ? trimmed[..MaxNameLength] : trimmed;
    }

    private static int LimitPlayers(int requested) => requested <= 0 ? 0 : Math.Clamp(requested, MinPlayersWhenSet, MaxPlayersLimit);
}

public enum CloseResult { Closed, NotFound, Unreachable }

/// <summary>What a game server said to something the manager asked of one of its rooms.</summary>
public enum ServerCall { Done, NotFound, Refused, Unreachable }

public interface IGameServerClient
{
    Task<CloseResult> CloseRoomAsync(string baseUrl, Guid roomId, CancellationToken cancellationToken = default);

    Task<ServerCall> SetGameplayAsync(string baseUrl, Guid roomId, IReadOnlyDictionary<string, string> choices, CancellationToken cancellationToken = default);

    Task<ServerCall> TriggerEventAsync(string baseUrl, Guid roomId, string kind, CancellationToken cancellationToken = default);
}

public enum AdminRoomResult { Done, NotFound, ServerUnreachable, Refused }

public enum DeleteResult { Deleted, NotFound, ServerUnreachable }

/// <summary>What an administrator can do with rooms.</summary>
public sealed class RoomAdminService(RoomRegistry registry, IGameServerClient servers)
{
    public IReadOnlyList<RegisteredRoom> List() => registry.List();

    /// <summary>
    /// Changes what a room does with the gameplay. The game server is told first; what is kept is only what it understands. Choices that say
    /// nothing of bots keep the bots the host asked for (docs/BOTS.md), and choices that say nothing of skills keep how much the host let them count
    /// (docs/PROGRESSION.md): the admin page shows neither, and saving it must not undo them.
    /// </summary>
    public async Task<AdminRoomResult> SetGameplayAsync(Guid roomId, IReadOnlyDictionary<string, string> choices, CancellationToken cancellationToken = default)
    {
        var room = registry.Get(roomId);
        if (room is null) return AdminRoomResult.NotFound;
        var understood = RoomGameplay.FromMap(WithBotsKept(choices, room.Summary.Gameplay)).ToMap().ToDictionary(pair => pair.Key, pair => pair.Value);
        var result = Result(await servers.SetGameplayAsync(room.BaseUrl, roomId, understood, cancellationToken));
        if (result == AdminRoomResult.Done) registry.SetGameplay(roomId, understood);
        return result;
    }

    private static IReadOnlyDictionary<string, string> WithBotsKept(IReadOnlyDictionary<string, string> choices, IReadOnlyDictionary<string, string>? now)
    {
        bool Says(IReadOnlyDictionary<string, string> map, string key) => map.Keys.Any(name => string.Equals(name, key, StringComparison.OrdinalIgnoreCase));
        // What a room is played as is fixed when it is made (docs/SURVIVAL_MODE.md): the choices never change it.
        var kept = choices.Where(pair => !string.Equals(pair.Key, RoomGameplay.ModeKey, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        if (now is null) return kept;
        foreach (var (key, value) in now.Where(pair => string.Equals(pair.Key, RoomGameplay.ModeKey, StringComparison.OrdinalIgnoreCase))) kept[key] = value;
        if (!Says(choices, RoomGameplay.BotsKey) && Says(now, RoomGameplay.BotsKey))
            foreach (var (key, value) in now.Where(pair => pair.Key is RoomGameplay.BotsKey or RoomGameplay.BotDifficultyKey)) kept[key] = value;
        if (!Says(choices, RoomGameplay.SkillsKey) && Says(now, RoomGameplay.SkillsKey))
            foreach (var (key, value) in now.Where(pair => pair.Key is RoomGameplay.SkillsKey)) kept[key] = value;
        return kept;
    }

    /// <summary>Starts a world event (lightning, meteors, turret, zone) in a room now.</summary>
    public async Task<AdminRoomResult> TriggerAsync(Guid roomId, string kind, CancellationToken cancellationToken = default)
    {
        var room = registry.Get(roomId);
        return room is null ? AdminRoomResult.NotFound : Result(await servers.TriggerEventAsync(room.BaseUrl, roomId, kind, cancellationToken));
    }

    private static AdminRoomResult Result(ServerCall call) => call switch
    {
        ServerCall.Done => AdminRoomResult.Done,
        ServerCall.NotFound => AdminRoomResult.NotFound,
        ServerCall.Refused => AdminRoomResult.Refused,
        _ => AdminRoomResult.ServerUnreachable
    };

    public async Task<DeleteResult> DeleteAsync(Guid roomId, CancellationToken cancellationToken = default)
    {
        var room = registry.Get(roomId);
        if (room is null) return DeleteResult.NotFound;
        var result = await servers.CloseRoomAsync(room.BaseUrl, roomId, cancellationToken);
        if (result == CloseResult.Unreachable) return DeleteResult.ServerUnreachable;
        registry.Remove(roomId);
        return DeleteResult.Deleted;
    }
}
