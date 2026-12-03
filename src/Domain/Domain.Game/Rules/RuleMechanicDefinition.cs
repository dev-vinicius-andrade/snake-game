using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Library.Commons.Game.Domain.Interfaces.Entities;

namespace Domain.Game.Rules;

/// <summary>Whether a rule mechanic runs: never (a draft), only in rooms an administrator switched it on in (<c>rule:&lt;id&gt;</c>), or in every room.</summary>
public enum RuleMechanicStatus
{
    Off = 0,
    Trial = 1,
    Live = 2
}

/// <summary>The game moment a rule mechanic answers (docs/RULE_MECHANICS.md): each one a moment the game already has.</summary>
public enum RuleTrigger
{
    /// <summary>The snake eats food.</summary>
    Eat = 0,
    /// <summary>A shot of the snake hits a snake.</summary>
    Hit = 1,
    /// <summary>The snake is hit: by a shot, a strike, a mine or the zone.</summary>
    Hurt = 2,
    /// <summary>The snake kills a snake.</summary>
    Kill = 3,
    /// <summary>The snake is born.</summary>
    Spawn = 4,
    /// <summary>Every <see cref="RuleMechanicDefinition.EverySeconds"/> of a living snake.</summary>
    Tick = 5,
    /// <summary>A boost spends mass.</summary>
    Boost = 6,
    /// <summary>The head enters the area of a running world event or custom event.</summary>
    EnterEvent = 7,
    /// <summary>The snake takes a perk or a reward.</summary>
    PickPerk = 8,
    /// <summary>The first spawn after a life whose report raised the account's level.</summary>
    LevelUp = 9
}

/// <summary>Who an effect acts on: the snake of the moment, or the other snake of the moment when it has one.</summary>
public enum RuleTarget
{
    Self = 0,
    Other = 1
}

/// <summary>What an effect does (a fixed catalog; each through the path the game already has).</summary>
public enum RuleEffectKind
{
    /// <summary>Mass made from nothing, through the counted path of minted mass (<see cref="EventMassLedger"/>).</summary>
    GiveMass = 0,
    /// <summary>Mass taken through the mass damage path; it falls as food.</summary>
    TakeMass = 1,
    /// <summary>A power-up of <see cref="Library.Commons.Game.Domain.Entities.PerkReward.PowerUpKinds"/> for some seconds.</summary>
    PowerUp = 2,
    /// <summary>Food that falls around the head.</summary>
    DropFood = 3,
    /// <summary>A strike marked at the head that falls after its warning.</summary>
    Strike = 4,
    /// <summary>Coins counted in the life's report; the manager pays them.</summary>
    GiveCoins = 5,
    /// <summary>Experience counted in the life's report; the manager pays it.</summary>
    GiveXp = 6
}

/// <summary>
/// One effect of a rule mechanic: what it does, to whom, and its fields. The numbers are expressions (docs/research/CONFIG_ENGINE.md, 3b) over the
/// inputs of the rule's trigger; the fields an effect does not read are ignored. Every result is kept inside the effect's caps
/// (<see cref="RuleMechanicLimits"/>).
/// </summary>
public sealed record RuleMechanicEffect
{
    public RuleEffectKind Effect { get; init; }

    public RuleTarget Target { get; init; } = RuleTarget.Self;

    /// <summary>GiveMass, TakeMass, GiveCoins, GiveXp: how much; PowerUp: how strong (not read for a switch).</summary>
    [JsonConverter(typeof(RuleExpressionJsonConverter))]
    public string? Amount { get; init; }

    /// <summary>TakeMass: whether a take that finds no mass kills, as a hit does. Off: it never leaves less than one mass.</summary>
    public bool CanKill { get; init; }

    /// <summary>PowerUp: the effect, one of <see cref="Library.Commons.Game.Domain.Entities.PerkReward.PowerUpKinds"/>.</summary>
    public string? Kind { get; init; }

    /// <summary>PowerUp: how long it lasts.</summary>
    [JsonConverter(typeof(RuleExpressionJsonConverter))]
    public string? Seconds { get; init; }

    /// <summary>DropFood: how many foods fall.</summary>
    [JsonConverter(typeof(RuleExpressionJsonConverter))]
    public string? Count { get; init; }

    /// <summary>DropFood: the mass each food is worth; left out, 1.</summary>
    [JsonConverter(typeof(RuleExpressionJsonConverter))]
    public string? Value { get; init; }

    /// <summary>Strike: how far it reaches.</summary>
    [JsonConverter(typeof(RuleExpressionJsonConverter))]
    public string? Radius { get; init; }

    /// <summary>Strike: how long it is marked before it falls; left out, 1500.</summary>
    [JsonConverter(typeof(RuleExpressionJsonConverter))]
    public string? WarningMilliseconds { get; init; }

    /// <summary>Strike: whether it hits a head inside it (as lightning does). Off, the default: only body segments, and it never kills.</summary>
    public bool HeadsToo { get; init; }
}

/// <summary>
/// A mechanic an administrator added with no deploy (docs/RULE_MECHANICS.md, docs/research/CONFIG_ENGINE.md 3c): one trigger, one condition and 1 to
/// 4 effects, with a chance and a pace. Checked by <see cref="RuleMechanicRules"/>; run by the rule runner of the game loop.
/// </summary>
public sealed record RuleMechanicDefinition
{
    /// <summary>The version of a rule never saved: the first.</summary>
    public const int CurrentVersion = 1;

    /// <summary><c>[a-z0-9-]</c>, 2 to 40. A room switches it as <c>rule:&lt;id&gt;</c>.</summary>
    public string Id { get; init; } = "";

    public RuleMechanicStatus Status { get; init; } = RuleMechanicStatus.Off;

    /// <summary>
    /// Counts the saves of the rule, from 1: the manager raises it on every change and refuses a save sent with another than the stored one (an editor
    /// that read the rule before someone else changed it). The game reads nothing from it.
    /// </summary>
    public int Version { get; init; } = CurrentVersion;

    /// <summary>A name for the administrators, in English; left out, the id. Plain text.</summary>
    public string? NameEn { get; init; }

    public string? NamePt { get; init; }

    /// <summary>What the rule is for, for the administrators. Plain text.</summary>
    public string? Description { get; init; }

    public RuleTrigger Trigger { get; init; }

    /// <summary>The condition: an expression over the trigger's inputs; not 0 fires. Empty or left out: always.</summary>
    [JsonConverter(typeof(RuleExpressionJsonConverter))]
    public string? When { get; init; }

    /// <summary>The chance (0 to 1) that a moment whose condition holds fires the rule.</summary>
    public double Chance { get; init; } = 1;

    /// <summary>Seconds after firing before the rule fires again for the same snake (0 to 3600).</summary>
    public double CooldownSeconds { get; init; }

    /// <summary>The most times the rule fires for one snake in one life (1 to 1000).</summary>
    public int MostPerLife { get; init; } = RuleMechanicLimits.MaxPerLife;

    /// <summary>For the <see cref="RuleTrigger.Tick"/> trigger only: how often it comes, in seconds of a living snake (1 to 600).</summary>
    public double? EverySeconds { get; init; }

    public List<RuleMechanicEffect> Effects { get; init; } = [];

    /// <summary>Not "off": it may run somewhere.</summary>
    [JsonIgnore]
    public bool Enabled => Status != RuleMechanicStatus.Off;

    /// <summary>
    /// Whether it runs in the room: a Live one unless the room switched it off, a Trial one only where it was switched on (<c>rule:&lt;id&gt;</c>).
    /// Off: nowhere.
    /// </summary>
    public bool AppliesTo(IRoom? room)
        => Enabled && RoomNames.Allows(RuleMechanicRules.ToggleKind, Id, [], [], room, offUntilNamed: Status == RuleMechanicStatus.Trial);

    /// <summary>The name in a language (<c>en</c>, <c>pt</c>); English, then the id, when there is none in it.</summary>
    public string NameIn(string language)
        => language == "pt" && !string.IsNullOrWhiteSpace(NamePt) ? NamePt! : string.IsNullOrWhiteSpace(NameEn) ? Id : NameEn!;
}

/// <summary>
/// Reads an expression field as text, and a plain JSON number as the same number written out (<c>3</c> reads as <c>"3"</c>), so a client may send
/// either. Writes it as text.
/// </summary>
public sealed class RuleExpressionJsonConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.Null => null,
        JsonTokenType.String => reader.GetString(),
        JsonTokenType.Number => reader.GetDouble().ToString("R", CultureInfo.InvariantCulture),
        JsonTokenType.True => "1",
        JsonTokenType.False => "0",
        _ => throw new JsonException("An expression is text or a number.")
    };

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is null) writer.WriteNullValue();
        else writer.WriteStringValue(value);
    }
}
