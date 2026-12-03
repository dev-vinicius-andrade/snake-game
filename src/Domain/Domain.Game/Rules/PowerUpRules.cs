using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

/// <summary>
/// Power-ups: an effect a reward gives a snake for a while (docs/PERKS.md, Power-ups). Which of them are on at a moment, what giving one
/// more does, and what they add to the effects of the perks, combined the way perks of the same effect are.
/// </summary>
public static class PowerUpRules
{
    /// <summary>
    /// The power-ups after one more is given at <paramref name="now"/>. One of an effect that is already on starts over with the new
    /// amount and time instead of stacking; those that are over are dropped. An effect a power-up cannot have, or no time, gives nothing.
    /// </summary>
    public static IReadOnlyList<ActivePowerUp> Give(IEnumerable<ActivePowerUp> active, string effect, double amount, int seconds, DateTimeOffset now)
    {
        var kept = ActiveAt(active, now);
        if (PerkReward.PowerUpKindOf(effect) is not { } kind || seconds <= 0) return kept;
        return kept.Where(powerUp => powerUp.Effect != kind.Effect).Append(new ActivePowerUp(kind.Effect, amount, now.AddSeconds(seconds))).ToArray();
    }

    /// <summary>The power-ups that still have time left at <paramref name="now"/>.</summary>
    public static IReadOnlyList<ActivePowerUp> ActiveAt(IEnumerable<ActivePowerUp> powerUps, DateTimeOffset now)
        => powerUps.Where(powerUp => powerUp.EndsAt > now).ToArray();

    /// <summary>
    /// The effects of the perks with what the power-ups that are on at <paramref name="now"/> add. Strengths add up, shares take their part of
    /// what is left and never go past the floors of the perks (<paramref name="floors"/>, the defaults when left out), switches turn on.
    /// </summary>
    public static PerkEffects Apply(PerkEffects effects, IEnumerable<ActivePowerUp> powerUps, DateTimeOffset now, PerkTuningOptions? floors = null)
    {
        floors ??= PerkTuningOptions.Defaults;
        foreach (var powerUp in powerUps)
        {
            if (powerUp.EndsAt <= now) continue;
            var amount = powerUp.Amount;
            effects = powerUp.Effect switch
            {
                nameof(PerkEffect.ExtraShots) => effects with { ExtraShots = effects.ExtraShots + (int)Math.Round(amount) },
                nameof(PerkEffect.BoostSpeed) => effects with { BoostSpeedBonus = effects.BoostSpeedBonus + amount },
                nameof(PerkEffect.ShotSpeed) => effects with { ShotSpeedFactor = effects.ShotSpeedFactor + amount },
                nameof(PerkEffect.Regeneration) => effects with { RegenPerSecond = effects.RegenPerSecond + amount },
                nameof(PerkEffect.Magnet) => effects with { MagnetRadius = effects.MagnetRadius + amount },
                nameof(PerkEffect.FasterReload) => effects with { ReloadFactor = Math.Max(floors.MinReloadFactor, effects.ReloadFactor * (1 - amount)) },
                nameof(PerkEffect.Armor) => effects with { DamageFactor = Math.Max(floors.MinDamageFactor, effects.DamageFactor * (1 - amount)) },
                nameof(PerkEffect.Precision) => effects with { SpreadFactor = Math.Max(floors.MinSpreadFactor, effects.SpreadFactor * (1 - amount)) },
                nameof(PerkEffect.AutoFire) => effects with { AutoFire = true },
                nameof(PerkEffect.PiercingShot) => effects with { Piercing = true },
                PowerUpKind.Invulnerable => effects with { Invulnerable = true },
                _ => effects
            };
        }
        return effects;
    }

    /// <summary>
    /// The power-ups after one is given until <paramref name="until"/>, as the area of a custom event gives it again and again: one of the effect
    /// that lasts at least as long is left as it is (a reward's longer one is never cut short), else it is set to this amount and end. Those
    /// that are over are dropped. An effect a power-up cannot have gives nothing.
    /// </summary>
    public static IReadOnlyList<ActivePowerUp> Refresh(IEnumerable<ActivePowerUp> active, string effect, double amount, DateTimeOffset until, DateTimeOffset now)
    {
        var kept = ActiveAt(active, now);
        if (PerkReward.PowerUpKindOf(effect) is not { } kind || until <= now) return kept;
        if (kept.Any(powerUp => powerUp.Effect == kind.Effect && powerUp.EndsAt >= until)) return kept;
        return kept.Where(powerUp => powerUp.Effect != kind.Effect).Append(new ActivePowerUp(kind.Effect, amount, until)).ToArray();
    }
}
