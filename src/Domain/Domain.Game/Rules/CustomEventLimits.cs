namespace Domain.Game.Rules;

/// <summary>
/// The limits every custom event is held to (docs/CUSTOM_EVENTS.md, section 2). A recipe outside them is refused on save; what is capped at run
/// time (strikes alive, food) is dropped past the cap, never shown.
/// </summary>
public static class CustomEventLimits
{
    public const int MinIdLength = 2;
    public const int MaxIdLength = 40;
    public const int MaxNameLength = 40;
    public const int MaxTextLength = 140;
    public const int MaxIconLength = 64;

    /// <summary>How many custom events a config may hold.</summary>
    public const int MaxEvents = 50;

    public const int MinDurationSeconds = 5;
    public const int MaxDurationSeconds = 600;

    /// <summary>The shortest wait between two of the same event.</summary>
    public const int MinIntervalSeconds = 60;
    public const int MaxIntervalSeconds = 86_400;
    public const int MaxWarningSeconds = 60;
    public const int MaxMinPlayers = 100;

    public const int MaxEffects = 6;

    /// <summary>The circle of an event: big enough to see, never bigger than the biggest room's smaller side allows (checked per room too).</summary>
    public const int MinAreaRadius = 50;
    public const int MaxAreaRadius = 2000;

    /// <summary>A strike of a recipe reaches at most this far (the built-ins accept 1000).</summary>
    public const int MinStrikeRadius = 10;
    public const int MaxStrikeRadius = 300;
    public const int MinStrikeWarningMilliseconds = 500;
    public const int MaxStrikeWarningMilliseconds = 10_000;

    /// <summary>Strikes one recipe marks over its whole run, all its strike blocks together.</summary>
    public const int MaxStrikesPerEvent = 40;

    /// <summary>Food a second, all its food blocks together.</summary>
    public const double MaxFoodPerSecond = 15;
    public const double MinFoodPerSecond = 0.5;

    /// <summary>Foods one event drops at most, whatever its rate and duration.</summary>
    public const int MaxFoodPerEvent = 300;
    public const int MaxFoodValue = 10;

    /// <summary>The food of a room never goes above this share of its normal food count because of an event.</summary>
    public const double MaxRoomFoodShare = 1.5;

    public const double MaxTintAlpha = 0.6;

    /// <summary>Custom events running in a room at once.</summary>
    public const int MaxRunningPerRoom = 2;

    /// <summary>Seconds after any custom event ends before another may begin in the room.</summary>
    public const int QuietGapSeconds = 30;

    /// <summary>Mass an event may create from nothing (a pot, hold pay, reward mass: the blocks of later steps), per event and per room in an hour.</summary>
    public const long MaxMintedMassPerEvent = 500;
    public const long MaxMintedMassPerRoomHour = 5000;

    /// <summary>An event that takes longer than this in a tick, <see cref="SlowTicksToFail"/> ticks in a row, is ended.</summary>
    public static readonly TimeSpan TickBudget = TimeSpan.FromMilliseconds(1);
    public const int SlowTicksToFail = 30;

    /// <summary>Failures in a row after which a recipe is switched off on the server until the config revision changes.</summary>
    public const int FailuresToSwitchOff = 3;

    /// <summary>How often the area effect is given to the snakes inside, and how long each giving lasts: leaving ends it soon after.</summary>
    public static readonly TimeSpan AreaRefresh = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan AreaEffectLife = TimeSpan.FromMilliseconds(600);

    /// <summary>A stall never pours more than this many seconds of food at once.</summary>
    public const double MaxFoodCatchUpSeconds = 1;
}
