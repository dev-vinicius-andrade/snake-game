namespace Domain.Game.Rules;

/// <summary>
/// The limits every rule mechanic is held to (docs/RULE_MECHANICS.md, docs/research/CONFIG_ENGINE.md 3c). A rule outside them is refused on save; at run
/// time every number an expression gives is kept inside its effect's caps anyway, whoever wrote the rule.
/// </summary>
public static class RuleMechanicLimits
{
    public const int MinIdLength = 2;
    public const int MaxIdLength = 40;
    public const int MaxNameLength = 40;
    public const int MaxDescriptionLength = 300;

    /// <summary>How many rule mechanics a config may hold.</summary>
    public const int MaxRules = 30;

    public const int MinEffects = 1;
    public const int MaxEffects = 4;

    /// <summary>The most inputs the calculator (<see cref="RuleMechanicRules.Evaluate"/>) takes in one call, and the longest name of one: more is refused unread.</summary>
    public const int MaxEvaluateInputs = 64;
    public const int MaxInputNameLength = 64;

    public const double MaxCooldownSeconds = 3600;

    /// <summary>The most times one rule fires for one snake in one life.</summary>
    public const int MaxPerLife = 1000;

    /// <summary>How often a <see cref="RuleTrigger.Tick"/> rule may come, in seconds of a living snake.</summary>
    public const double MinEverySeconds = 1;
    public const double MaxEverySeconds = 600;

    /// <summary>Mass a <see cref="RuleEffectKind.GiveMass"/> gives at most a firing (and the ledger's caps of minted mass on top).</summary>
    public const double MaxGiveMass = 200;

    /// <summary>The share of a snake's mass a <see cref="RuleEffectKind.TakeMass"/> takes at most a firing.</summary>
    public const double MaxTakeShare = 0.6;

    /// <summary>The largest amount a <see cref="RuleEffectKind.TakeMass"/> may say; the share above holds at run time.</summary>
    public const double MaxTakeMass = 1_000_000;

    /// <summary>The least mass a take without <see cref="RuleMechanicEffect.CanKill"/> leaves a snake.</summary>
    public const long LeastMassLeft = 1;

    /// <summary>Foods a <see cref="RuleEffectKind.DropFood"/> drops at most a firing, and what each may be worth.</summary>
    public const double MaxDropFoodCount = 20;
    public const double MinFoodValue = 1;
    public const double MaxFoodValue = CustomEventLimits.MaxFoodValue;

    /// <summary>How far from the head dropped food lands, at most.</summary>
    public const double DropFoodSpread = 90;

    /// <summary>A drop never takes a room's food above this share of its normal food count.</summary>
    public const double MaxRoomFoodShare = CustomEventLimits.MaxRoomFoodShare;

    /// <summary>A strike of a rule: how far it reaches and how long it is marked, as the strikes of custom events.</summary>
    public const double MinStrikeRadius = CustomEventLimits.MinStrikeRadius;
    public const double MaxStrikeRadius = CustomEventLimits.MaxStrikeRadius;
    public const double MinStrikeWarningMilliseconds = CustomEventLimits.MinStrikeWarningMilliseconds;
    public const double MaxStrikeWarningMilliseconds = CustomEventLimits.MaxStrikeWarningMilliseconds;
    public const string DefaultStrikeWarningMilliseconds = "1500";

    /// <summary>Coins a <see cref="RuleEffectKind.GiveCoins"/> counts at most a firing, and all rules together in one life.</summary>
    public const double MaxCoinsPerFiring = 50;
    public const long MaxCoinsPerLife = 200;

    /// <summary>Coins all rules give one account in a UTC day at most: held by the manager when it pays.</summary>
    public const long MaxCoinsPerAccountDay = 1000;

    /// <summary>Experience a <see cref="RuleEffectKind.GiveXp"/> counts at most a firing, and all rules together in one life.</summary>
    public const double MaxXpPerFiring = 100;
    public const long MaxXpPerLife = 400;

    /// <summary>Experience all rules give one account in a UTC day at most: held by the manager when it pays.</summary>
    public const long MaxXpPerAccountDay = 2000;

    /// <summary>
    /// The work all the rules of a room may do in a frame: past it, <see cref="SlowTicksToFail"/> frames in a row, the busiest is ended in the room. Work is
    /// counted, not timed, so a server that is slow for a while (another process, a pause of the collector) ends no rule: a firing that got past its pace
    /// counts 1, each expression it evaluates 1, each effect it applies <see cref="EffectWork"/>, and each food a drop lets fall <see cref="EffectWork"/>.
    /// Measured, an expression costs some 20 ns, so the budget is some 0.4 ms of expressions a frame, fewer when effects go through the game.
    /// </summary>
    public const int WorkBudget = 20_000;

    /// <summary>The work of one effect applied (or one food dropped): it goes through the game's own paths, which cost more than an expression.</summary>
    public const int EffectWork = 10;

    public const int SlowTicksToFail = 30;

    /// <summary>Failures in a row after which a rule is switched off on the server until the config revision changes.</summary>
    public const int FailuresToSwitchOff = 3;

    /// <summary>Moments a room keeps waiting for the runner; past it they are dropped (a room whose loop does not run the rules).</summary>
    public const int MaxWaitingMoments = 4096;
}
