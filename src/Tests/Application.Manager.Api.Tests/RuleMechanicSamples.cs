using Domain.Game.Rules;

namespace Application.Manager.Api.Tests;

/// <summary>Rule mechanics for the manager's tests: the example of docs/RULE_MECHANICS.md and a Tick rule with two effects.</summary>
internal static class RuleMechanicSamples
{
    /// <summary>A kill of a snake at least twice the mass gives 3 s of speed (the example of the design).</summary>
    public static RuleMechanicDefinition GiantSlayer(RuleMechanicStatus status = RuleMechanicStatus.Trial) => new()
    {
        Id = "giant-slayer", Status = status, NameEn = "Giant slayer", NamePt = "Mata-gigante", Description = "Speed for a big kill",
        Trigger = RuleTrigger.Kill, When = "otherMass >= 2 * mass", CooldownSeconds = 10,
        Effects = [new RuleMechanicEffect { Effect = RuleEffectKind.PowerUp, Target = RuleTarget.Self, Kind = "BoostSpeed", Seconds = "3", Amount = "2" }],
    };

    /// <summary>Every 30 s outside the zone costs 2 mass and drops 3 foods.</summary>
    public static RuleMechanicDefinition ZoneTax(RuleMechanicStatus status = RuleMechanicStatus.Off) => new()
    {
        Id = "zone-tax", Status = status, Trigger = RuleTrigger.Tick, EverySeconds = 30, When = "inZone == 0",
        Effects =
        [
            new RuleMechanicEffect { Effect = RuleEffectKind.TakeMass, Amount = "2" },
            new RuleMechanicEffect { Effect = RuleEffectKind.DropFood, Count = "3", Value = "1" },
        ],
    };
}
