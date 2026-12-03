using Library.Commons.Game.Domain.Entities;

namespace Domain.Game.Rules;

/// <summary>
/// What whoever made a room picked for the world events, put over the options the administrator set for every room. A preset is a
/// way of changing the numbers of the administrator, never a set of numbers of its own: calm waits twice as long and strikes half as
/// hard, wild waits half as long and strikes harder, normal is the numbers as they are (switched on, even if the administrator left
/// the event off). The factors are the calm and wild ones of <see cref="WorldEventTuningOptions"/>. Every result is kept inside what
/// <see cref="WorldEventRules"/> accepts.
/// </summary>
public static class WorldEventPresets
{
    /// <summary>
    /// The options for a room with these choices. The administrator's own options, untouched, when the room changes nothing here.
    /// <paramref name="tuning"/> gives the presets' factors and the cap on strikes; the defaults when left out.
    /// </summary>
    public static WorldEventOptions Apply(WorldEventOptions admin, RoomGameplay gameplay, WorldEventTuningOptions? tuning = null)
    {
        ArgumentNullException.ThrowIfNull(admin);
        ArgumentNullException.ThrowIfNull(gameplay);
        tuning ??= WorldEventTuningOptions.Defaults;
        // A survival room has no world events in this first version: the swarm is the event (docs/SURVIVAL_MODE.md, section 1).
        if (gameplay.IsSurvival) return admin with { Enabled = false };
        var events =new[] { gameplay.Lightning, gameplay.Meteors, gameplay.Turret, gameplay.Zone, gameplay.Vault };
        if (events.All(preset => preset == FeaturePreset.Inherit)) return admin;

        var calm = Factors.Calm(tuning);
        var wild = Factors.Wild(tuning);
        return admin with
        {
            Enabled = admin.Enabled || events.Any(IsOn),
            Lightning = Choose(gameplay.Lightning, admin.Lightning, calm, wild, Lightning),
            Meteors = Choose(gameplay.Meteors, admin.Meteors, calm, wild, Meteors),
            Turret = Choose(gameplay.Turret, admin.Turret, calm, wild, Turret),
            Zone = Choose(gameplay.Zone, admin.Zone, calm, wild, Zone),
            Vault = Choose(gameplay.Vault, admin.Vault, calm, wild, Vault)
        };
    }

    private static bool IsOn(FeaturePreset preset) => preset is FeaturePreset.Calm or FeaturePreset.Normal or FeaturePreset.Wild;

    private static T Choose<T>(FeaturePreset preset, T admin, Factors calm, Factors wild, Func<T, Factors, T> scale) where T : class
        => preset switch
        {
            FeaturePreset.Off => Switched(admin, false),
            FeaturePreset.Normal => Switched(admin, true),
            FeaturePreset.Calm => Switched(scale(admin, calm), true),
            FeaturePreset.Wild => Switched(scale(admin, wild), true),
            _ => admin
        };

    private static T Switched<T>(T options, bool enabled) where T : class => options switch
    {
        LightningOptions lightning => (lightning with { Enabled = enabled } as T)!,
        MeteorOptions meteors => (meteors with { Enabled = enabled } as T)!,
        TurretOptions turret => (turret with { Enabled = enabled } as T)!,
        ZoneOptions zone => (zone with { Enabled = enabled } as T)!,
        VaultOptions vault => (vault with { Enabled = enabled } as T)!,
        _ => options
    };

    /// <summary>
    /// The factors of one preset (calm or wild), from <see cref="WorldEventTuningOptions"/>: what it multiplies each number by. Calm is under 1
    /// for how hard things are and over 1 for how long they wait; wild the other way round.
    /// </summary>
    private sealed record Factors(
        double Strikes, double Wait, double StrikeRadius, double Telegraph, double AimedShare, double HitPoints, double TurretFireInterval,
        double TurretArms, double TurretShotSpeed, double VaultPot, double ZoneShrink, double ZoneDamage, double ZoneFinalRadius, int MaxStrikes)
    {
        public static Factors Calm(WorldEventTuningOptions tuning) => new(
            tuning.CalmStrikes, tuning.CalmWait, tuning.CalmStrikeRadius, tuning.CalmTelegraph, tuning.CalmAimedShare, tuning.CalmHitPoints,
            tuning.CalmTurretFireInterval, tuning.CalmTurretArms, tuning.CalmTurretShotSpeed, tuning.CalmVaultPot, tuning.CalmZoneShrink,
            tuning.CalmZoneDamage, tuning.CalmZoneFinalRadius, tuning.MaxStrikesPerStorm);

        public static Factors Wild(WorldEventTuningOptions tuning) => new(
            tuning.WildStrikes, tuning.WildWait, tuning.WildStrikeRadius, tuning.WildTelegraph, tuning.WildAimedShare, tuning.WildHitPoints,
            tuning.WildTurretFireInterval, tuning.WildTurretArms, tuning.WildTurretShotSpeed, tuning.WildVaultPot, tuning.WildZoneShrink,
            tuning.WildZoneDamage, tuning.WildZoneFinalRadius, tuning.MaxStrikesPerStorm);
    }

    // The bounds below are the ranges WorldEventRules accepts, so a scaled number is always one it takes.

    private static int Scaled(double value, double factor, int min, int max) => (int)Math.Clamp(Math.Round(value * factor), min, max);

    private static double Share(double value, double factor) => Math.Clamp(value * factor, 0, 1);

    private static LightningOptions Lightning(LightningOptions admin, Factors factors)
    {
        IStormSettings settings = admin;
        return admin with
        {
            MinIntervalSeconds = Scaled(admin.MinIntervalSeconds, factors.Wait, 1, 100000),
            MaxIntervalSeconds = Scaled(admin.MaxIntervalSeconds, factors.Wait, 1, 100000),
            Radius = Scaled(admin.Radius, factors.StrikeRadius, 1, 1000),
            TelegraphMilliseconds = Scaled(admin.TelegraphMilliseconds, factors.Telegraph, 100, 10000),
            MinStrikes = Scaled(settings.MinCount, factors.Strikes, 1, factors.MaxStrikes),
            MaxStrikes = Scaled(settings.MaxCount, factors.Strikes, 1, factors.MaxStrikes),
            StormSeconds = settings.DurationSeconds,
            AimedShare = Share(admin.AimedShare, factors.AimedShare)
        };
    }

    private static MeteorOptions Meteors(MeteorOptions admin, Factors factors) => admin with
    {
        MinIntervalSeconds = Scaled(admin.MinIntervalSeconds, factors.Wait, 1, 100000),
        MaxIntervalSeconds = Scaled(admin.MaxIntervalSeconds, factors.Wait, 1, 100000),
        Radius = Scaled(admin.Radius, factors.StrikeRadius, 1, 1000),
        TelegraphMilliseconds = Scaled(admin.TelegraphMilliseconds, factors.Telegraph, 100, 10000),
        MinMeteors = Scaled(admin.MinMeteors, factors.Strikes, 1, factors.MaxStrikes),
        MaxMeteors = Scaled(admin.MaxMeteors, factors.Strikes, 1, factors.MaxStrikes),
        AimedShare = Share(admin.AimedShare, factors.AimedShare)
    };

    private static TurretOptions Turret(TurretOptions admin, Factors factors) => admin with
    {
        MinIntervalSeconds = Scaled(admin.MinIntervalSeconds, factors.Wait, 1, 100000),
        MaxIntervalSeconds = Scaled(admin.MaxIntervalSeconds, factors.Wait, 1, 100000),
        HitPoints = Scaled(admin.HitPoints, factors.HitPoints, 1, 10000),
        FireIntervalMilliseconds = Scaled(admin.FireIntervalMilliseconds, factors.TurretFireInterval, 100, 10000),
        Arms = Scaled(admin.Arms, factors.TurretArms, 1, 16),
        ShotSpeed = Math.Clamp(admin.ShotSpeed * factors.TurretShotSpeed, 0.1, 3)
    };

    /// <summary>A calm vault comes half as often and opens sooner for the same pot; a wild one comes twice as often, takes more shots and holds more.</summary>
    private static VaultOptions Vault(VaultOptions admin, Factors factors) => admin with
    {
        MinIntervalSeconds = Scaled(admin.MinIntervalSeconds, factors.Wait, 1, 100000),
        MaxIntervalSeconds = Scaled(admin.MaxIntervalSeconds, factors.Wait, 1, 100000),
        HitPoints = Scaled(admin.HitPoints, factors.HitPoints, 1, 10000),
        PotMass = Math.Clamp((long)Math.Round(admin.PotMass * factors.VaultPot), 0, 10000)
    };

    private static ZoneOptions Zone(ZoneOptions admin, Factors factors) => admin with
    {
        MinIntervalSeconds = Scaled(admin.MinIntervalSeconds, factors.Wait, 1, 100000),
        MaxIntervalSeconds = Scaled(admin.MaxIntervalSeconds, factors.Wait, 1, 100000),
        ShrinkSeconds = Scaled(admin.ShrinkSeconds, factors.ZoneShrink, 5, 3600),
        DamageMass = Scaled(admin.DamageMass, factors.ZoneDamage, 1, 1000),
        FinalRadius = Scaled(admin.FinalRadius, factors.ZoneFinalRadius, 30, 2000)
    };
}
